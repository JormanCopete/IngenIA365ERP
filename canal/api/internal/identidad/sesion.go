package identidad

import (
	"context"
	"errors"
	"net/http"
	"strings"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/contexto"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Reglas de la sesión (FR-027, T066).
const (
	InactividadPorDefecto = 5  // minutos
	InactividadMaxima     = 15 // lo más que puede subirla una cooperativa
	DuracionMaxima        = 8 * time.Hour
	// Cada cuánto se anota la actividad: escribir en cada petición no cambia nada con 5 minutos de margen.
	anotarActividadCada = 15 * time.Second

	CookieDeSesion      = "canal_sesion"
	CookieDeDispositivo = "canal_dispositivo"
	// La credencial de dispositivo de la PWA vive un año en su cookie; en la app, en el almacén seguro.
	vidaDeCookieDeDispositivo = 365 * 24 * time.Hour

	// CabeceraPlataforma la manda la app («android», «ios»); sin ella es el navegador.
	CabeceraPlataforma = "X-Canal-Plataforma"

	// Los dos niveles de una sesión (feature 039, FR-010, research R10): la completa abre todo; la personal, sólo lo propio de la persona.
	NivelCompleto = "full"
	NivelPersonal = "personal"
)

// Estados de una cuenta que puede tener sesión (accounts.status).
const (
	cuentaActiva        = "active"
	cuentaEnEliminacion = "deleting"
)

var (
	ErrPideClave     = sobre.Nuevo(http.StatusForbidden, "Canal.Sesion.PideClave", "Escribe tu clave para continuar.")
	ErrEnEliminacion = sobre.Nuevo(http.StatusForbidden, "Canal.Cuenta.EnEliminacion",
		"Pediste eliminar tu cuenta. Para volver a usarla, recupérala primero.")
)

// Plataforma desde donde llega la petición.
type Plataforma string

const (
	Navegador Plataforma = "browser"
	Android   Plataforma = "android"
	IOS       Plataforma = "ios"
)

// PlataformaDe lee la cabecera de la app; todo lo demás es navegador.
func PlataformaDe(r *http.Request) Plataforma {
	switch strings.ToLower(strings.TrimSpace(r.Header.Get(CabeceraPlataforma))) {
	case "android":
		return Android
	case "ios":
		return IOS
	}
	return Navegador
}

func (p Plataforma) esApp() bool { return p == Android || p == IOS }

// SesionActiva es la sesión de la petición.
type SesionActiva struct {
	ID              uuid.UUID
	CuentaID        uuid.UUID
	DispositivoID   *uuid.UUID
	Documento       Documento
	CooperativaID   *uuid.UUID
	Inactividad     time.Duration
	UltimaActividad time.Time
	Creada          time.Time
	Vence           time.Time
	// Nivel de hoy y hasta cuándo queda abierta la zona personal (nil = la sesión termina con la completa).
	Nivel         string
	VencePersonal *time.Time
	EstadoCuenta  string
}

// VenceSinActividad es el momento en que la sesión completa se corta si no hay otra petición. La personal no tiene ese reloj.
func (s SesionActiva) VenceSinActividad() time.Time {
	if s.Nivel == NivelPersonal {
		return *s.VencePersonal
	}
	limite := s.UltimaActividad.Add(s.Inactividad)
	if limite.After(s.Vence) {
		return s.Vence
	}
	return limite
}

type claveSesion struct{}

// SesionDe devuelve la sesión que puso el middleware.
func SesionDe(ctx context.Context) (SesionActiva, bool) {
	v, ok := ctx.Value(claveSesion{}).(SesionActiva)
	return v, ok
}

// RespuestaDeSesion es lo que recibe el cliente al abrir una sesión. Token y DeviceCredential sólo van a la app (en
// la PWA viajan en cookies HttpOnly que el JavaScript no ve).
type RespuestaDeSesion struct {
	Session          EstadoDeSesion `json:"session"`
	Token            string         `json:"token,omitempty"`
	DeviceCredential string         `json:"deviceCredential,omitempty"`
}

// EstadoDeSesion: los relojes de la sesión y su nivel. En el nivel personal los dos primeros son el mismo.
type EstadoDeSesion struct {
	InactivityMinutes int       `json:"inactivityMinutes"`
	IdleExpiresAt     time.Time `json:"idleExpiresAt"`
	ExpiresAt         time.Time `json:"expiresAt"`
	TenantSelected    bool      `json:"tenantSelected"`
	Level             string    `json:"level"`
	// PersonalExpiresAt: hasta cuándo queda abierta la zona personal en este equipo, si la persona lo pidió.
	PersonalExpiresAt *time.Time `json:"personalExpiresAt,omitempty"`
}

func estadoDe(s SesionActiva) EstadoDeSesion {
	e := EstadoDeSesion{
		InactivityMinutes: int(s.Inactividad / time.Minute),
		IdleExpiresAt:     s.VenceSinActividad(),
		ExpiresAt:         s.Vence,
		TenantSelected:    s.CooperativaID != nil,
		Level:             s.Nivel,
		PersonalExpiresAt: s.VencePersonal,
	}
	if s.Nivel == NivelPersonal {
		e.ExpiresAt = *s.VencePersonal
	}
	return e
}

// abrirSesion crea la sesión en la transacción y responde el token: cookie en la PWA, cuerpo en la app. La que traía la petición se cierra:
// así no queda una vieja viva por cada ingreso. La zona personal queda abierta si la persona ya lo había pedido en este equipo.
func (s *Servicio) abrirSesion(ctx context.Context, q *gen.Queries, w http.ResponseWriter, r *http.Request, cuenta gen.Account,
	dispositivo *uuid.UUID) (RespuestaDeSesion, error) {
	ahora := s.ahora()
	conservar := false
	if anterior := tokenDe(r); anterior != "" && len(anterior) <= 200 {
		previa, err := q.OpenSessionByToken(ctx, HashDeSecreto(anterior))
		if err != nil && !errors.Is(err, pgx.ErrNoRows) {
			return RespuestaDeSesion{}, err
		}
		if err == nil {
			conservar = previa.AccountID == cuenta.ID && previa.PersonalExpiresAt != nil && ahora.Before(*previa.PersonalExpiresAt)
			motivo := "logout"
			if previa.AccountID == cuenta.ID {
				motivo = "unlocked"
			}
			if _, err := q.EndSession(ctx, gen.EndSessionParams{ID: previa.ID, At: ahora, EndReason: &motivo}); err != nil {
				return RespuestaDeSesion{}, err
			}
		}
	}
	if dispositivo != nil && !conservar {
		d, err := q.GetDevice(ctx, *dispositivo)
		if err != nil {
			return RespuestaDeSesion{}, err
		}
		conservar = d.KeepPersonal && d.CredentialHash != nil
	}
	return s.nuevaSesion(ctx, q, w, r, cuenta, dispositivo, conservar)
}

func (s *Servicio) nuevaSesion(ctx context.Context, q *gen.Queries, w http.ResponseWriter, r *http.Request, cuenta gen.Account,
	dispositivo *uuid.UUID, conservarPersonal bool) (RespuestaDeSesion, error) {
	token, hash, err := NuevoSecreto()
	if err != nil {
		return RespuestaDeSesion{}, err
	}
	ahora := s.ahora()
	id := nuevoID()
	vence := ahora.Add(DuracionMaxima)
	var vencePersonal *time.Time
	if conservarPersonal && cuenta.Status == cuentaActiva {
		vencePersonal = s.vencePersonal(ahora)
	}
	ip, agente := contexto.IP(ctx), contexto.Agente(ctx)
	if err := q.InsertSession(ctx, gen.InsertSessionParams{
		ID: id, AccountID: cuenta.ID, DeviceID: dispositivo, TokenHash: hash, InactivityMinutes: InactividadPorDefecto,
		CreatedAt: ahora, ExpiresAt: vence, PersonalExpiresAt: vencePersonal, Ip: recortar(ip, 64), UserAgent: recortar(agente, 512),
	}); err != nil {
		return RespuestaDeSesion{}, err
	}
	activa := SesionActiva{ID: id, CuentaID: cuenta.ID, DispositivoID: dispositivo, Inactividad: InactividadPorDefecto * time.Minute,
		UltimaActividad: ahora, Creada: ahora, Vence: vence, Nivel: NivelCompleto, VencePersonal: vencePersonal, EstadoCuenta: cuenta.Status}
	resp := RespuestaDeSesion{Session: estadoDe(activa)}
	if PlataformaDe(r).esApp() {
		resp.Token = token
	} else {
		s.ponerCookieDeSesion(w, token, activa)
	}
	return resp, nil
}

// vencePersonal es cuánto queda abierta la zona personal desde el ingreso; nil si la plataforma apagó ese nivel.
func (s *Servicio) vencePersonal(desde time.Time) *time.Time {
	if s.o.DiasDeSesionPersonal <= 0 {
		return nil
	}
	return ptr(desde.AddDate(0, 0, s.o.DiasDeSesionPersonal))
}

// ponerCookieDeSesion: la cookie vive lo que la sesión puede vivir.
func (s *Servicio) ponerCookieDeSesion(w http.ResponseWriter, token string, activa SesionActiva) {
	vence := activa.Vence
	if activa.VencePersonal != nil && activa.VencePersonal.After(vence) {
		vence = *activa.VencePersonal
	}
	http.SetCookie(w, s.cookie(CookieDeSesion, token, "/api/", vence))
}

// entregarCredencialDeDispositivo: cookie larga en la PWA, cuerpo en la app.
func (s *Servicio) entregarCredencialDeDispositivo(w http.ResponseWriter, r *http.Request, resp *RespuestaDeSesion, credencial string) {
	if credencial == "" {
		return
	}
	if PlataformaDe(r).esApp() {
		resp.DeviceCredential = credencial
		return
	}
	http.SetCookie(w, s.cookie(CookieDeDispositivo, credencial, "/api/v1/auth/", s.ahora().Add(vidaDeCookieDeDispositivo)))
}

func (s *Servicio) cookie(nombre, valor, ruta string, vence time.Time) *http.Cookie {
	return &http.Cookie{
		Name: nombre, Value: valor, Path: ruta, Expires: vence, MaxAge: int(time.Until(vence).Seconds()),
		HttpOnly: true, Secure: s.o.CookiesSeguras, SameSite: http.SameSiteStrictMode,
	}
}

func (s *Servicio) borrarCookieDeSesion(w http.ResponseWriter) {
	http.SetCookie(w, &http.Cookie{Name: CookieDeSesion, Value: "", Path: "/api/", MaxAge: -1, HttpOnly: true,
		Secure: s.o.CookiesSeguras, SameSite: http.SameSiteStrictMode})
}

// tokenDe lee el token: Authorization Bearer (app) o la cookie (PWA).
func tokenDe(r *http.Request) string {
	if a := r.Header.Get("Authorization"); len(a) > 7 && strings.EqualFold(a[:7], "Bearer ") {
		return strings.TrimSpace(a[7:])
	}
	if c, err := r.Cookie(CookieDeSesion); err == nil {
		return c.Value
	}
	return ""
}

// credencialDeDispositivoDe lee la credencial: la que manda la app en el cuerpo, o la cookie de la PWA.
func credencialDeDispositivoDe(r *http.Request, delCuerpo string) string {
	if delCuerpo != "" {
		return delCuerpo
	}
	if c, err := r.Cookie(CookieDeDispositivo); err == nil {
		return c.Value
	}
	return ""
}

// autenticar valida el token y anota la actividad si anotar es true. Al vencer la completa, la sesión baja a personal si la persona la dejó
// abierta en este equipo, y no vuelve a subir: para lo demás hay que ingresar otra vez. Sin eso, termina con su motivo.
func (s *Servicio) autenticar(ctx context.Context, r *http.Request, anotar bool) (SesionActiva, *sobre.Error) {
	token := tokenDe(r)
	if token == "" || len(token) > 200 {
		return SesionActiva{}, ErrSesionRequerida
	}
	fila, err := s.q.SessionByToken(ctx, HashDeSecreto(token))
	if errors.Is(err, pgx.ErrNoRows) {
		return SesionActiva{}, ErrSesionRequerida
	}
	if err != nil {
		s.o.Logger.ErrorContext(ctx, "no se pudo leer la sesión", "error", err)
		return SesionActiva{}, sobre.ErrInesperado
	}
	activa := SesionActiva{
		ID: fila.ID, CuentaID: fila.AccountID, DispositivoID: fila.DeviceID,
		Documento:     documentoDe(fila.DocumentType, fila.DocumentNumber),
		CooperativaID: fila.TenantID, Inactividad: time.Duration(fila.InactivityMinutes) * time.Minute,
		UltimaActividad: fila.LastActivityAt, Creada: fila.CreatedAt, Vence: fila.ExpiresAt,
		Nivel: NivelCompleto, VencePersonal: fila.PersonalExpiresAt, EstadoCuenta: fila.AccountStatus,
	}
	if fila.EndedAt != nil {
		return SesionActiva{}, ErrSesionRequerida
	}
	ahora := s.ahora()
	if s.o.DiasDeSesionPersonal <= 0 || activa.EstadoCuenta != cuentaActiva {
		activa.VencePersonal = nil
	}
	motivo := ""
	switch {
	case activa.EstadoCuenta != cuentaActiva && activa.EstadoCuenta != cuentaEnEliminacion:
		motivo = "revoked"
	case fila.ReducedAt != nil:
		motivo = "expired"
	case !ahora.Before(activa.Vence):
		motivo = "expired"
	case !ahora.Before(activa.UltimaActividad.Add(activa.Inactividad)):
		motivo = "inactivity"
	}
	if motivo != "" && motivo != "revoked" && activa.VencePersonal != nil && ahora.Before(*activa.VencePersonal) {
		if fila.ReducedAt == nil {
			if _, err := s.q.ReduceSession(ctx, gen.ReduceSessionParams{ID: activa.ID, At: ahora}); err != nil {
				s.o.Logger.ErrorContext(ctx, "no se pudo bajar la sesión a personal", "error", err)
				return SesionActiva{}, sobre.ErrInesperado
			}
		}
		activa.Nivel, activa.CooperativaID = NivelPersonal, nil
		return activa, nil
	}
	if motivo != "" {
		if _, err := s.q.EndSession(ctx, gen.EndSessionParams{ID: activa.ID, At: ahora, EndReason: &motivo}); err != nil {
			s.o.Logger.WarnContext(ctx, "no se pudo terminar la sesión vencida", "error", err)
		}
		return SesionActiva{}, ErrSesionRequerida
	}
	if anotar && ahora.Sub(activa.UltimaActividad) >= anotarActividadCada {
		if err := s.q.TouchSession(ctx, gen.TouchSessionParams{ID: activa.ID, At: ahora}); err != nil {
			s.o.Logger.WarnContext(ctx, "no se pudo anotar la actividad de la sesión", "error", err)
		} else {
			activa.UltimaActividad = ahora
		}
	}
	return activa, nil
}

// exigencia de una ruta con sesión. Sin nada: sesión completa de una cuenta activa, que es lo que pide lo de la empresa y lo de seguridad.
type exigencia struct {
	sinAnotar     bool // no cuenta como actividad
	personal      bool // sirve también con la sesión reducida
	enEliminacion bool // sirve también mientras corre el plazo para arrepentirse de eliminar la cuenta
}

// ConSesion exige una sesión completa, anota la actividad y pone la cuenta en el contexto (actor «member»).
func (s *Servicio) ConSesion(siguiente http.Handler) http.Handler {
	return s.exigir(exigencia{}, siguiente)
}

// ParaUsarLoPersonal envuelve lo que es sólo de la persona (feature 039, FR-010): sirve con cualquiera de los dos niveles, y exige haber
// aceptado los textos vigentes de la plataforma y dicho que es mayor de edad.
func (s *Servicio) ParaUsarLoPersonal(siguiente http.Handler) http.Handler {
	return s.exigir(exigencia{personal: true}, http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		activa, _ := SesionDe(r.Context())
		pendiente, err := s.q.PlatformLegalPending(r.Context(), activa.CuentaID)
		if err != nil {
			s.fallo(w, r, "no se pudo saber si aceptó los textos de la plataforma", err)
			return
		}
		if pendiente {
			sobre.Escribir(w, ErrTextosPorAceptar)
			return
		}
		siguiente.ServeHTTP(w, r)
	}))
}

// ParaLlevarseLoPropio exige sólo la sesión: la persona saca lo suyo aunque no haya aceptado la versión nueva de los textos o esté eliminando
// su cuenta.
func (s *Servicio) ParaLlevarseLoPropio(siguiente http.Handler) http.Handler {
	return s.exigir(exigencia{personal: true, enEliminacion: true}, siguiente)
}

func (s *Servicio) exigir(x exigencia, siguiente http.Handler) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		activa, e := s.autenticar(r.Context(), r, !x.sinAnotar)
		if e != nil {
			if e == ErrSesionRequerida && !PlataformaDe(r).esApp() {
				s.borrarCookieDeSesion(w)
			}
			sobre.Escribir(w, e)
			return
		}
		if activa.Nivel == NivelPersonal && !x.personal {
			sobre.Escribir(w, ErrPideClave)
			return
		}
		if activa.EstadoCuenta == cuentaEnEliminacion && !x.enEliminacion {
			sobre.Escribir(w, ErrEnEliminacion)
			return
		}
		ctx := context.WithValue(r.Context(), claveSesion{}, activa)
		ctx = contexto.ConCuenta(ctx, activa.CuentaID)
		ctx = contexto.ConActor(ctx, contexto.ActorAsociado)
		siguiente.ServeHTTP(w, r.WithContext(ctx))
	})
}

func recortar(s string, maximo int) *string {
	s = strings.TrimSpace(s)
	if s == "" {
		return nil
	}
	if len(s) > maximo {
		s = s[:maximo]
	}
	return &s
}

// etiquetaDeDispositivo arma un nombre legible desde el agente: «Chrome en Windows».
func etiquetaDeDispositivo(p Plataforma, agente string) string {
	switch p {
	case Android:
		return "App en Android"
	case IOS:
		return "App en iPhone"
	}
	navegador := "Navegador"
	switch {
	case strings.Contains(agente, "Edg/"):
		navegador = "Edge"
	case strings.Contains(agente, "OPR/"):
		navegador = "Opera"
	case strings.Contains(agente, "Firefox/"):
		navegador = "Firefox"
	case strings.Contains(agente, "Chrome/"):
		navegador = "Chrome"
	case strings.Contains(agente, "Safari/"):
		navegador = "Safari"
	}
	sistema := ""
	switch {
	case strings.Contains(agente, "Android"):
		sistema = "Android"
	case strings.Contains(agente, "iPhone"), strings.Contains(agente, "iPad"):
		sistema = "iPhone o iPad"
	case strings.Contains(agente, "Windows"):
		sistema = "Windows"
	case strings.Contains(agente, "Mac OS"):
		sistema = "Mac"
	case strings.Contains(agente, "Linux"):
		sistema = "Linux"
	}
	if sistema == "" {
		return navegador
	}
	return navegador + " en " + sistema
}
