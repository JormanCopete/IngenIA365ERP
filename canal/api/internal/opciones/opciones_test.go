package opciones

import (
	"context"
	"encoding/json"
	"io"
	"log/slog"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/contexto"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/erp"
)

func texto(s string) *string { return &s }

// Un ERP anterior no manda opciones (NULL) y nadie pierde nada; una entidad que apagó todo manda una lista vacía y no ofrece nada.
func TestSinListaSonLasDeSiempreYVaciaEsNinguna(t *testing.T) {
	crudo, err := Guardar(nil)
	if err != nil || crudo != nil {
		t.Fatalf("nil se guarda como NULL: %q %v", crudo, err)
	}
	lista, err := Leer(crudo)
	if err != nil || strings.Join(Codigos(lista), ",") != "products,pay,payments,documents,credit,vehicle-services" {
		t.Fatalf("sin lista: %v %v", Codigos(lista), err)
	}
	crudo, err = Guardar([]erp.Opcion{})
	if err != nil || string(crudo) != "[]" {
		t.Fatalf("vacía: %q %v", crudo, err)
	}
	if lista, err = Leer(crudo); err != nil || lista == nil || len(lista) != 0 {
		t.Fatalf("vacía leída: %v %v", lista, err)
	}
	if _, err := Leer([]byte(`{"no":"es lista"}`)); err == nil {
		t.Fatal("una lista dañada es un error, no «todo apagado»")
	}
}

func TestGuardarDejaAfueraLoQueNoSePuedeAbrirSinRiesgo(t *testing.T) {
	crudo, err := Guardar([]erp.Opcion{
		{Code: "pay", Kind: DelSistema, Name: "Pagar", URL: texto("https://x.co")},
		{Code: "c-1", Kind: Enlace, Name: "Bueno", URL: texto("https://www.ejemplo.com/a?b=c")},
		{Code: "c-2", Kind: Enlace, Name: "Sin https", URL: texto("http://ejemplo.com")},
		{Code: "c-3", Kind: Enlace, Name: "Guion", URL: texto("javascript:alert(1)")},
		{Code: "c-4", Kind: Enlace, Name: "Disfrazado", URL: texto("https://banco.com@otro.com")},
		{Code: "c-5", Kind: Enlace, Name: "Sin dirección"},
		{Code: "c-6", Kind: Pagina, Name: "Página", Content: texto("# Hola")},
		{Code: "c-7", Kind: Pagina, Name: "Vacía", Content: texto("")},
		{Code: "c-8", Kind: "Video", Name: "Tipo nuevo"},
	})
	if err != nil {
		t.Fatal(err)
	}
	lista, err := Leer(crudo)
	if err != nil || strings.Join(Codigos(lista), ",") != "pay,c-1,c-6" {
		t.Fatalf("quedaron %v (%v)", Codigos(lista), err)
	}
	if lista[0].URL != nil {
		t.Error("una del sistema no lleva dirección")
	}
	if sin := SinContenido(lista); sin[2].Content != nil || lista[2].Content == nil {
		t.Error("SinContenido quita el texto de la copia, no de la original")
	}
}

func TestUnaRutaSinOpcionesEnElContextoSeNiega(t *testing.T) {
	paso := false
	h := Con(func(w http.ResponseWriter, _ *http.Request) { paso = true; w.WriteHeader(http.StatusNoContent) }, Productos, Pagar)
	pedir := func(ctx context.Context) *httptest.ResponseRecorder {
		w := httptest.NewRecorder()
		h.ServeHTTP(w, httptest.NewRequestWithContext(ctx, http.MethodGet, "/", nil))
		return w
	}
	if w := pedir(context.Background()); w.Code != http.StatusForbidden || paso || !strings.Contains(w.Body.String(), "Canal.Opcion.NoDisponible") {
		t.Fatalf("sin opciones: %d %s", w.Code, w.Body.String())
	}
	if w := pedir(contexto.ConOpciones(context.Background(), []string{Documentos})); w.Code != http.StatusForbidden {
		t.Fatalf("con otra opción: %d", w.Code)
	}
	if w := pedir(contexto.ConOpciones(context.Background(), []string{Pagar})); w.Code != http.StatusNoContent || !paso {
		t.Fatalf("con una de las dos: %d", w.Code)
	}
}

type mux struct{ *http.ServeMux }

func (m mux) Manejar(patron string, h http.Handler) { m.Handle(patron, h) }

type lectorFijo struct {
	zonas  map[string]json.RawMessage
	tenant gen.Tenant
	logo   *gen.GetTenantLogoRow
	lista  gen.PlatformReadinessRow
}

func (l lectorFijo) PlatformReadiness(context.Context) (gen.PlatformReadinessRow, error) {
	return l.lista, nil
}

func (l lectorFijo) GetPlatformOptions(_ context.Context, zona string) (json.RawMessage, error) {
	if z, ok := l.zonas[zona]; ok {
		return z, nil
	}
	return nil, pgx.ErrNoRows
}
func (l lectorFijo) GetTenantByID(context.Context, uuid.UUID) (gen.Tenant, error) {
	return l.tenant, nil
}
func (l lectorFijo) GetTenantLogo(_ context.Context, publica uuid.UUID) (gen.GetTenantLogoRow, error) {
	if l.logo == nil || publica != l.tenant.TenantPublicID {
		return gen.GetTenantLogoRow{}, pgx.ErrNoRows
	}
	return *l.logo, nil
}

func TestZonasPaginasYLogotipo(t *testing.T) {
	version := uuid.New()
	l := lectorFijo{
		zonas: map[string]json.RawMessage{ZonaPublica: json.RawMessage(`[{"code":"c-1","kind":"Page","name":"Ayuda","icon":"help","quick":false,"content":"Texto"}]`)},
		tenant: gen.Tenant{ID: uuid.New(), TenantPublicID: uuid.New(),
			Options: []byte(`[{"code":"c-9","kind":"Page","name":"Horarios","icon":"clock","quick":false,"content":"De 8 a 5"},{"code":"pay","kind":"System","name":"Pagar","icon":"card","quick":true}]`)},
		logo: &gen.GetTenantLogoRow{Version: version, ContentType: "image/png", Bytes: []byte("imagen")},
	}
	m := mux{http.NewServeMux()}
	Nuevo(l, slog.New(slog.NewTextHandler(io.Discard, nil))).Registrar(m, func(h http.Handler) http.Handler {
		return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
			ctx := contexto.ConCooperativa(r.Context(), contexto.Cooperativa{ID: l.tenant.ID, PublicID: l.tenant.TenantPublicID})
			h.ServeHTTP(w, r.WithContext(contexto.ConOpciones(ctx, []string{"c-9", "pay"})))
		})
	})
	pedir := func(ruta, etiqueta string) *httptest.ResponseRecorder {
		w := httptest.NewRecorder()
		r := httptest.NewRequest(http.MethodGet, ruta, nil)
		if etiqueta != "" {
			r.Header.Set("If-None-Match", etiqueta)
		}
		m.ServeHTTP(w, r)
		return w
	}

	// La zona personal todavía no se ha sincronizado: sale vacía, no un error.
	if w := pedir("/api/v1/platform", ""); w.Code != 200 || strings.TrimSpace(w.Body.String()) !=
		`{"public":[{"code":"c-1","kind":"Page","name":"Ayuda","icon":"help","quick":false}],"personal":[],"registrationOpen":false}` {
		t.Errorf("plataforma: %d %s", w.Code, w.Body.String())
	}
	if w := pedir("/api/v1/platform/pages/c-1", ""); w.Code != 200 || !strings.Contains(w.Body.String(), `"content":"Texto"`) {
		t.Errorf("página de la plataforma: %d %s", w.Code, w.Body.String())
	}
	if w := pedir("/api/v1/platform/pages/c-9", ""); w.Code != 404 {
		t.Errorf("la página de una entidad no se abre sin ingresar: %d", w.Code)
	}
	if w := pedir("/api/v1/pages/c-9", ""); w.Code != 200 || !strings.Contains(w.Body.String(), "De 8 a 5") {
		t.Errorf("página de la entidad: %d %s", w.Code, w.Body.String())
	}
	if w := pedir("/api/v1/pages/c-1", ""); w.Code != 403 {
		t.Errorf("una página que la entidad no ofrece: %d", w.Code)
	}
	if w := pedir("/api/v1/pages/pay", ""); w.Code != 404 {
		t.Errorf("una opción que no es página: %d", w.Code)
	}

	ruta := RutaDelLogo(l.tenant.TenantPublicID, version)
	w := pedir(ruta, "")
	if w.Code != 200 || w.Header().Get("Content-Type") != "image/png" || w.Body.String() != "imagen" || !strings.Contains(w.Header().Get("Cache-Control"), "max-age=86400") {
		t.Errorf("logotipo: %d %v", w.Code, w.Header())
	}
	if w := pedir(ruta, w.Header().Get("ETag")); w.Code != 304 || w.Body.Len() != 0 {
		t.Errorf("logotipo ya guardado: %d", w.Code)
	}
	for _, mala := range []string{"/api/v1/brand/" + uuid.NewString() + "/logo", "/api/v1/brand/no-es-uuid/logo"} {
		if w := pedir(mala, ""); w.Code != 404 {
			t.Errorf("%s: %d", mala, w.Code)
		}
	}
}

// Sin los textos legales publicados no hay a qué dar el consentimiento: «Mis finanzas» no se ofrece ni se puede usar (feature 039, FR-018).
func TestMisFinanzasEsperaLosTextosLegales(t *testing.T) {
	const finanzas = `[{"code":"finances","kind":"System","name":"Mis finanzas","icon":"piggy","quick":true}]`
	for _, c := range []struct {
		nombre                  string
		personal                string
		lista                   gen.PlatformReadinessRow
		ofrecida, usable, nueva bool
	}{
		{"todo listo", finanzas, gen.PlatformReadinessRow{LegalReady: true, PersonalReady: true}, true, true, true},
		{"faltan los textos", finanzas, gen.PlatformReadinessRow{PersonalReady: true}, false, false, false},
		{"apagada", `[]`, gen.PlatformReadinessRow{LegalReady: true}, false, false, false},
	} {
		t.Run(c.nombre, func(t *testing.T) {
			l := lectorFijo{lista: c.lista, zonas: map[string]json.RawMessage{ZonaPublica: json.RawMessage(finanzas), ZonaPersonal: json.RawMessage(c.personal)}}
			s := Nuevo(l, slog.New(slog.NewTextHandler(io.Discard, nil)))
			if usable, err := s.Finanzas(context.Background()); err != nil || usable != c.usable {
				t.Errorf("usable = %v (%v), se esperaba %v", usable, err, c.usable)
			}
			m := mux{http.NewServeMux()}
			s.Registrar(m, func(h http.Handler) http.Handler { return h })
			w := httptest.NewRecorder()
			m.ServeHTTP(w, httptest.NewRequest(http.MethodGet, "/api/v1/platform", nil))
			var r RespuestaDePlataforma
			if err := json.Unmarshal(w.Body.Bytes(), &r); err != nil {
				t.Fatal(err)
			}
			if (len(r.Personal) == 1) != c.ofrecida || r.RegistrationOpen != c.nueva {
				t.Errorf("respuesta: %s", w.Body.String())
			}
			if !c.lista.LegalReady && len(r.Public) != 0 {
				t.Errorf("sin textos tampoco sale en la zona pública: %s", w.Body.String())
			}
		})
	}
}
