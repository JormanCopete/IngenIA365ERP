package opciones

import (
	"context"
	"encoding/json"
	"errors"
	"log/slog"
	"net/http"
	"slices"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/contexto"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/erp"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Zonas de la plataforma (platform_options.zone).
const (
	ZonaPublica  = "public"
	ZonaPersonal = "personal"
)

// Errores de estas rutas.
var (
	ErrPaginaInexistente = sobre.Nuevo(http.StatusNotFound, "Canal.Pagina.NoExiste", "Esta página ya no está disponible.")
	ErrSinLogo           = sobre.Nuevo(http.StatusNotFound, "Canal.Logo.NoExiste", "Esta entidad no tiene logotipo.")
)

// Lector es lo que se lee de la base (lo cumple *gen.Queries).
type Lector interface {
	GetPlatformOptions(ctx context.Context, zone string) (json.RawMessage, error)
	PlatformReadiness(ctx context.Context) (gen.PlatformReadinessRow, error)
	GetTenantByID(ctx context.Context, id uuid.UUID) (gen.Tenant, error)
	GetTenantLogo(ctx context.Context, tenantPublicID uuid.UUID) (gen.GetTenantLogoRow, error)
}

// Registrador es el servidor donde se ponen las rutas.
type Registrador interface {
	Manejar(patron string, h http.Handler)
}

// Servicio atiende las zonas de la plataforma, las páginas informativas y los logotipos.
type Servicio struct {
	q      Lector
	logger *slog.Logger
}

// Nuevo crea el servicio.
func Nuevo(q Lector, logger *slog.Logger) *Servicio {
	if logger == nil {
		logger = slog.Default()
	}
	return &Servicio{q: q, logger: logger}
}

// Registrar pone las rutas. Las de la plataforma y el logotipo no piden sesión: se ven antes de ingresar.
func (s *Servicio) Registrar(m Registrador, acotada func(http.Handler) http.Handler) {
	m.Manejar("GET /api/v1/platform", http.HandlerFunc(s.plataforma))
	m.Manejar("GET /api/v1/platform/pages/{code}", http.HandlerFunc(s.paginaDeLaPlataforma))
	m.Manejar("GET /api/v1/brand/{tenant}/logo", http.HandlerFunc(s.logo))
	m.Manejar("GET /api/v1/pages/{code}", acotada(http.HandlerFunc(s.paginaDeLaEntidad)))
}

func (s *Servicio) zona(ctx context.Context, zona string) ([]erp.Opcion, error) {
	crudo, err := s.q.GetPlatformOptions(ctx, zona)
	if errors.Is(err, pgx.ErrNoRows) {
		return []erp.Opcion{}, nil // todavía no se ha sincronizado, o el ERP es anterior
	}
	if err != nil {
		return nil, err
	}
	return Leer(crudo)
}

// RespuestaDePlataforma es lo que la app muestra antes de ingresar y en la zona personal.
type RespuestaDePlataforma struct {
	Public   []erp.Opcion `json:"public"`
	Personal []erp.Opcion `json:"personal"`
	// RegistrationOpen: se puede crear una cuenta gratis.
	RegistrationOpen bool `json:"registrationOpen"`
}

// Finanzas dice si la plataforma ofrece «Mis finanzas» (feature 039, FR-018; research R17): encendida en la zona personal y con los dos textos
// legales publicados, porque sin ellos no hay a qué dar el consentimiento.
func (s *Servicio) Finanzas(ctx context.Context) (bool, error) {
	l, err := s.q.PlatformReadiness(ctx)
	if err != nil || !l.LegalReady {
		return false, err
	}
	personal, err := s.zona(ctx, ZonaPersonal)
	return slices.ContainsFunc(personal, esFinanzas), err
}

func esFinanzas(o erp.Opcion) bool { return o.Code == MisFinanzas }

func (s *Servicio) plataforma(w http.ResponseWriter, r *http.Request) {
	l, err := s.q.PlatformReadiness(r.Context())
	if err != nil {
		s.fallo(w, r, "no se pudo saber qué tiene lista la plataforma", err)
		return
	}
	publica, err := s.zona(r.Context(), ZonaPublica)
	if err != nil {
		s.fallo(w, r, "no se pudo leer la zona pública", err)
		return
	}
	personal, err := s.zona(r.Context(), ZonaPersonal)
	if err != nil {
		s.fallo(w, r, "no se pudo leer la zona personal", err)
		return
	}
	if !l.LegalReady {
		publica, personal = slices.DeleteFunc(publica, esFinanzas), slices.DeleteFunc(personal, esFinanzas)
	}
	sobre.JSON(w, http.StatusOK, RespuestaDePlataforma{Public: SinContenido(publica), Personal: SinContenido(personal),
		RegistrationOpen: l.LegalReady && l.PersonalReady})
}

func (s *Servicio) paginaDeLaPlataforma(w http.ResponseWriter, r *http.Request) {
	for _, zona := range []string{ZonaPublica, ZonaPersonal} {
		lista, err := s.zona(r.Context(), zona)
		if err != nil {
			s.fallo(w, r, "no se pudo leer la zona de la plataforma", err)
			return
		}
		if responderPagina(w, lista, r.PathValue("code")) {
			return
		}
	}
	sobre.Escribir(w, ErrPaginaInexistente)
}

func (s *Servicio) paginaDeLaEntidad(w http.ResponseWriter, r *http.Request) {
	if e := Exige(r.Context(), r.PathValue("code")); e != nil {
		sobre.Escribir(w, e)
		return
	}
	entidad, ok := contexto.CooperativaDe(r.Context())
	if !ok {
		s.fallo(w, r, "página de la entidad sin entidad en el contexto", errors.New("contexto incompleto"))
		return
	}
	fila, err := s.q.GetTenantByID(r.Context(), entidad.ID)
	if err != nil {
		s.fallo(w, r, "no se pudo leer la entidad", err)
		return
	}
	lista, err := Leer(fila.Options)
	if err != nil {
		s.fallo(w, r, "no se pudieron leer las opciones de la entidad", err)
		return
	}
	if !responderPagina(w, lista, r.PathValue("code")) {
		sobre.Escribir(w, ErrPaginaInexistente)
	}
}

func responderPagina(w http.ResponseWriter, lista []erp.Opcion, codigo string) bool {
	for _, o := range lista {
		if o.Code == codigo && o.Kind == Pagina && o.Content != nil {
			sobre.JSON(w, http.StatusOK, map[string]string{"code": o.Code, "name": o.Name, "content": *o.Content})
			return true
		}
	}
	return false
}

// RutaDelLogo es la dirección del logotipo que va en la marca de la entidad. La versión en la dirección hace que un cambio se vea ya,
// aunque el navegador guarde la imagen un día.
func RutaDelLogo(entidad, version uuid.UUID) string {
	return "/api/v1/brand/" + entidad.String() + "/logo?v=" + version.String()
}

func (s *Servicio) logo(w http.ResponseWriter, r *http.Request) {
	entidad, err := uuid.Parse(r.PathValue("tenant"))
	if err != nil {
		sobre.Escribir(w, ErrSinLogo)
		return
	}
	logo, err := s.q.GetTenantLogo(r.Context(), entidad)
	if errors.Is(err, pgx.ErrNoRows) {
		sobre.Escribir(w, ErrSinLogo)
		return
	}
	if err != nil {
		s.fallo(w, r, "no se pudo leer el logotipo", err)
		return
	}
	etiqueta := `"` + logo.Version.String() + `"`
	h := w.Header()
	h.Set("ETag", etiqueta)
	h.Set("Cache-Control", "public, max-age=86400")
	if r.Header.Get("If-None-Match") == etiqueta {
		w.WriteHeader(http.StatusNotModified)
		return
	}
	h.Set("Content-Type", logo.ContentType)
	w.WriteHeader(http.StatusOK)
	if _, err := w.Write(logo.Bytes); err != nil {
		s.logger.DebugContext(r.Context(), "el cliente cerró la conexión antes de recibir el logotipo", "error", err)
	}
}

func (s *Servicio) fallo(w http.ResponseWriter, r *http.Request, mensaje string, err error) {
	s.logger.ErrorContext(r.Context(), mensaje, "error", err)
	sobre.Escribir(w, sobre.ErrInesperado)
}
