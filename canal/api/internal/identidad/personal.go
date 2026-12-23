package identidad

import (
	"context"
	"net/http"
	"time"

	"github.com/jackc/pgx/v5"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// La zona personal que queda abierta en un equipo (feature 039, FR-010; research R10). Se pide, no viene puesta: el equipo puede ser prestado.

var (
	ErrEquipoSinConfianza = sobre.Nuevo(http.StatusConflict, "Canal.Sesion.EquipoSinConfianza",
		"Para dejar tus finanzas abiertas aquí, ingresa de nuevo y marca que este equipo es tuyo.")
	ErrPersonalApagada = sobre.Nuevo(http.StatusConflict, "Canal.Sesion.PersonalApagada", "Por ahora no se puede dejar abierta la zona personal.")
	ErrClaveIncorrecta = sobre.Nuevo(http.StatusUnprocessableEntity, "Canal.Clave.Incorrecta", "La clave no es correcta.")
)

// estadoDeLoPersonal: si se puede dejar abierta en este equipo, si ya está pedido y por cuántos días.
type estadoDeLoPersonal struct {
	CanKeep bool `json:"canKeep"`
	Kept    bool `json:"kept"`
	Days    int  `json:"days"`
}

func (s *Servicio) estadoPersonal(ctx context.Context, activa SesionActiva) (estadoDeLoPersonal, error) {
	e := estadoDeLoPersonal{Kept: activa.VencePersonal != nil, Days: s.o.DiasDeSesionPersonal}
	if s.o.DiasDeSesionPersonal <= 0 || activa.EstadoCuenta != cuentaActiva || activa.DispositivoID == nil {
		return e, nil
	}
	d, err := s.q.GetDevice(ctx, *activa.DispositivoID)
	if err != nil {
		return e, err
	}
	e.CanKeep = deConfianza(d)
	return e, nil
}

// deConfianza: el equipo guarda una credencial, o entró con una llave de acceso.
func deConfianza(d gen.Device) bool {
	return d.RevokedAt == nil && (d.CredentialHash != nil || d.WebauthnID != nil)
}

// mantenerPersonal atiende PUT /api/v1/session/personal. Con una llave de acceso vale sólo para esta sesión: la llave puede estar en varios
// equipos, y abrir la zona personal en uno no la abre en los demás.
func (s *Servicio) mantenerPersonal(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	activa, _ := SesionDe(ctx)
	var cuerpo struct {
		Keep bool `json:"keep"`
	}
	if e := leer(w, r, &cuerpo); e != nil {
		sobre.Escribir(w, e)
		return
	}
	var vence *time.Time
	if cuerpo.Keep {
		if vence = s.vencePersonal(activa.Creada); vence == nil {
			sobre.Escribir(w, ErrPersonalApagada)
			return
		}
		estado, err := s.estadoPersonal(ctx, activa)
		if err != nil {
			s.fallo(w, r, "no se pudo leer el equipo de la sesión", err)
			return
		}
		if !estado.CanKeep {
			sobre.Escribir(w, ErrEquipoSinConfianza)
			return
		}
	}
	if err := s.enTransaccion(ctx, func(q *gen.Queries, tx pgx.Tx) error {
		if err := q.SetSessionPersonal(ctx, gen.SetSessionPersonalParams{ID: activa.ID, PersonalExpiresAt: vence}); err != nil {
			return err
		}
		if activa.DispositivoID != nil {
			if err := q.SetDeviceKeepPersonal(ctx, gen.SetDeviceKeepPersonalParams{ID: *activa.DispositivoID, AccountID: activa.CuentaID,
				KeepPersonal: cuerpo.Keep}); err != nil {
				return err
			}
		}
		return s.o.Auditoria.EnTransaccion(tx).Registrar(ctx, "Canal.Sesion.PersonalCambiada", activa.ID.String(), map[string]any{"abierta": cuerpo.Keep})
	}); err != nil {
		escribirError(w, s, r, err)
		return
	}
	activa.VencePersonal = vence
	if !PlataformaDe(r).esApp() {
		s.ponerCookieDeSesion(w, tokenDe(r), activa)
	}
	sobre.JSON(w, http.StatusOK, estadoDe(activa))
}

// desbloquear atiende POST /api/v1/session/unlock: con la clave, la sesión personal se cierra y nace una completa. El mismo freno del ingreso.
func (s *Servicio) desbloquear(w http.ResponseWriter, r *http.Request) {
	inicio := time.Now()
	ctx := r.Context()
	activa, _ := SesionDe(ctx)
	var cuerpo struct {
		Password string `json:"password"`
	}
	if e := leer(w, r, &cuerpo); e != nil {
		sobre.Escribir(w, e)
		return
	}
	defer s.igualar(ctx, inicio)
	cuenta, err := s.q.GetAccount(ctx, activa.CuentaID)
	if err != nil {
		s.fallo(w, r, "no se pudo leer la cuenta", err)
		return
	}
	if err := s.comprobarClave(ctx, llaveDe(cuenta), cuenta, true, cuerpo.Password, ErrClaveIncorrecta); err != nil {
		escribirError(w, s, r, err)
		return
	}
	var resp RespuestaDeSesion
	if err := s.enTransaccion(ctx, func(q *gen.Queries, tx pgx.Tx) error {
		if activa.DispositivoID != nil {
			if err := q.TouchDevice(ctx, gen.TouchDeviceParams{ID: *activa.DispositivoID, At: s.ahora()}); err != nil {
				return err
			}
		}
		var err error
		if resp, err = s.abrirSesion(ctx, q, w, r, cuenta, activa.DispositivoID); err != nil {
			return err
		}
		return s.o.Auditoria.EnTransaccion(tx).Registrar(ctx, "Canal.Ingreso.Exitoso", cuenta.ID.String(),
			map[string]any{"metodo": "clave en sesión abierta", "dispositivo": activa.DispositivoID})
	}); err != nil {
		escribirError(w, s, r, err)
		return
	}
	sobre.JSON(w, http.StatusOK, resp)
}
