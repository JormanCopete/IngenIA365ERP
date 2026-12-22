package identidad

import (
	"context"
	"errors"
	"fmt"
	"net/http"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"
	"github.com/riverqueue/river"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/contexto"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/mensajeria"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Eliminar la cuenta (feature 039, FR-011; research R15; constitución 2.2.0, «Sistemas satélite», regla 6). La clave confirma; corre un plazo
// para arrepentirse y después se suprime de verdad: lo anotado se borra y la cuenta queda sin nombre, documento ni contacto. Se conservan los
// pagos, la auditoría y la constancia de los textos aceptados, que la ley pide guardar.

// eliminacion es lo que ve la persona mientras corre el plazo.
type eliminacion struct {
	RequestedAt time.Time `json:"requestedAt"`
	DueAt       time.Time `json:"dueAt"`
}

func (s *Servicio) eliminacionDe(ctx context.Context, cuenta uuid.UUID) (*eliminacion, error) {
	f, err := s.q.OpenAccountDeletion(ctx, cuenta)
	if errors.Is(err, pgx.ErrNoRows) {
		return nil, nil
	}
	if err != nil {
		return nil, err
	}
	return &eliminacion{RequestedAt: f.RequestedAt, DueAt: f.DueAt}, nil
}

// eliminarCuenta atiende POST /api/v1/me/deletion: cierra todo y empieza el plazo.
func (s *Servicio) eliminarCuenta(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	activa, _ := SesionDe(ctx)
	var cuerpo struct {
		Password string `json:"password"`
	}
	if e := leer(w, r, &cuerpo); e != nil {
		sobre.Escribir(w, e)
		return
	}
	cuenta, err := s.q.GetAccount(ctx, activa.CuentaID)
	if err != nil {
		s.fallo(w, r, "no se pudo leer la cuenta", err)
		return
	}
	if err := s.comprobarClave(ctx, llaveDe(cuenta), cuenta, true, cuerpo.Password, ErrClaveIncorrecta); err != nil {
		escribirError(w, s, r, err)
		return
	}
	ahora := s.ahora()
	vence := ahora.AddDate(0, 0, s.o.DiasParaArrepentirse)
	if err := s.enTransaccion(ctx, func(q *gen.Queries, tx pgx.Tx) error {
		n, err := q.SetAccountStatus(ctx, gen.SetAccountStatusParams{ID: cuenta.ID, Status: cuentaEnEliminacion, FromStatus: cuentaActiva})
		if err != nil {
			return err
		}
		if n == 0 {
			return ErrEnEliminacion
		}
		if err := q.InsertAccountDeletion(ctx, gen.InsertAccountDeletionParams{ID: nuevoID(), AccountID: cuenta.ID, RequestedAt: ahora, DueAt: vence}); err != nil {
			return err
		}
		motivo := "account_deleted"
		if _, err := q.EndOtherSessions(ctx, gen.EndOtherSessionsParams{AccountID: cuenta.ID, At: ahora, EndReason: &motivo, KeepID: uuid.Nil}); err != nil {
			return err
		}
		if err := q.RevokeAllDevices(ctx, gen.RevokeAllDevicesParams{AccountID: cuenta.ID, At: ahora}); err != nil {
			return err
		}
		if err := q.RevokeAllPushSubscriptions(ctx, gen.RevokeAllPushSubscriptionsParams{AccountID: cuenta.ID, At: ahora}); err != nil {
			return err
		}
		return s.o.Auditoria.EnTransaccion(tx).Registrar(ctx, "Canal.Cuenta.EliminacionPedida", cuenta.ID.String(), map[string]any{"hasta": vence})
	}); err != nil {
		escribirError(w, s, r, err)
		return
	}
	if cuenta.Email != nil {
		s.avisar(ctx, mensajeria.AvisoDeEliminacion(*cuenta.Email, fechaLarga(vence)))
	}
	if !PlataformaDe(r).esApp() {
		s.borrarCookieDeSesion(w)
	}
	sobre.JSON(w, http.StatusOK, map[string]any{"dueAt": vence})
}

// recuperarCuenta atiende POST /api/v1/me/deletion/cancel: la cuenta vuelve a ser la de antes.
func (s *Servicio) recuperarCuenta(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	activa, _ := SesionDe(ctx)
	if err := s.enTransaccion(ctx, func(q *gen.Queries, tx pgx.Tx) error {
		// La fila primero: el trabajo que suprime la toma igual, y uno de los dos llega tarde.
		cuenta, err := q.LockAccount(ctx, activa.CuentaID)
		if err != nil {
			return err
		}
		if cuenta.Status == cuentaActiva {
			return nil // no la había pedido: ya está como la quiere
		}
		n, err := q.CancelAccountDeletion(ctx, gen.CancelAccountDeletionParams{AccountID: activa.CuentaID, At: s.ahora()})
		if err != nil {
			return err
		}
		if n == 0 {
			return ErrSesionRequerida // llegó tarde: ya se suprimió, y su sesión con ella
		}
		if _, err := q.SetAccountStatus(ctx, gen.SetAccountStatusParams{ID: activa.CuentaID, Status: cuentaActiva, FromStatus: cuentaEnEliminacion}); err != nil {
			return err
		}
		return s.o.Auditoria.EnTransaccion(tx).Registrar(ctx, "Canal.Cuenta.EliminacionCancelada", activa.CuentaID.String(), nil)
	}); err != nil {
		escribirError(w, s, r, err)
		return
	}
	if cuenta, err := s.q.GetAccount(ctx, activa.CuentaID); err == nil && cuenta.Email != nil && activa.EstadoCuenta == cuentaEnEliminacion {
		s.avisar(ctx, mensajeria.AvisoDeCuentaRecuperada(*cuenta.Email))
	}
	w.WriteHeader(http.StatusNoContent)
}

// ArgsSuprimirCuentas es el trabajo periódico delete_accounts.
type ArgsSuprimirCuentas struct{}

// Kind del trabajo.
func (ArgsSuprimirCuentas) Kind() string { return "delete_accounts" }

// TrabajadorDeSupresion corre delete_accounts.
type TrabajadorDeSupresion struct {
	river.WorkerDefaults[ArgsSuprimirCuentas]
	Identidad *Servicio
}

// Work suprime las cuentas con el plazo vencido.
func (t *TrabajadorDeSupresion) Work(ctx context.Context, _ *river.Job[ArgsSuprimirCuentas]) error {
	_, err := t.Identidad.SuprimirVencidas(ctx)
	return err
}

// SuprimirVencidas suprime cada cuenta con el plazo vencido y olvida lo que ya no sirve de los códigos y los intentos viejos, también de correos
// que la persona ya no usa o de quien nunca tuvo cuenta. Una que falla no detiene a las demás.
func (s *Servicio) SuprimirVencidas(ctx context.Context) (int, error) {
	unDia, unMes := s.ahora().Add(-24*time.Hour), s.ahora().AddDate(0, 0, -30)
	for _, olvidar := range []func() (int64, error){
		func() (int64, error) { return s.q.ForgetChallengeContacts(ctx, unDia) },
		func() (int64, error) { return s.q.ForgetOldChallenges(ctx, unMes) },
		func() (int64, error) { return s.q.ForgetOldThrottles(ctx, unDia) },
	} {
		if _, err := olvidar(); err != nil {
			return 0, err
		}
	}
	cuentas, err := s.q.DueAccountDeletions(ctx, s.ahora())
	if err != nil {
		return 0, err
	}
	hechas := 0
	var fallas []error
	for _, id := range cuentas {
		ok, err := s.suprimir(ctx, id)
		if err != nil {
			fallas = append(fallas, fmt.Errorf("cuenta %s: %w", id, err))
			continue
		}
		if ok {
			hechas++
		}
	}
	return hechas, errors.Join(fallas...)
}

func (s *Servicio) suprimir(ctx context.Context, id uuid.UUID) (bool, error) {
	hecha := false
	err := s.enTransaccion(ctx, func(q *gen.Queries, tx pgx.Tx) error {
		cuenta, err := q.LockAccount(ctx, id)
		if err != nil {
			return err
		}
		n, err := q.CompleteAccountDeletion(ctx, gen.CompleteAccountDeletionParams{AccountID: id, At: s.ahora()})
		if err != nil || n == 0 || cuenta.Status != cuentaEnEliminacion {
			return err // la recuperó mientras tanto
		}
		llaves := llavesDe(cuenta)
		for _, llave := range llaves {
			if err := q.ClearThrottle(ctx, llave); err != nil {
				return err
			}
		}
		var movimientos int64
		for _, paso := range []func() error{
			func() error { return q.DeleteFinRecurrences(ctx, id) },
			func() error { return q.DeleteFinBudgets(ctx, id) },
			func() (err error) { movimientos, err = q.DeleteFinEntries(ctx, id); return err },
			func() error { return q.DeleteFinCategories(ctx, id) },
			func() error { return q.DeleteFinAccounts(ctx, id) },
			func() error { return q.SuppressSessions(ctx, id) },
			func() error {
				return q.SuppressChallenges(ctx, gen.SuppressChallengesParams{AccountID: &id, DocumentKeys: llaves})
			},
			func() error { return q.DeleteCeremonies(ctx, &id) },
			func() error { return q.DeletePushSubscriptions(ctx, id) },
			func() error { return q.DeleteDevices(ctx, id) },
			func() error { return q.DeleteNotificationPreferences(ctx, id) },
			func() error { return q.SuppressAccount(ctx, id) },
		} {
			if err := paso(); err != nil {
				return err
			}
		}
		hecha = true
		return s.o.Auditoria.EnTransaccion(tx).Registrar(contexto.ConActor(contexto.ConCuenta(ctx, id), contexto.ActorSistema), "Canal.Cuenta.Suprimida",
			id.String(), map[string]any{"movimientos": movimientos})
	})
	return hecha && err == nil, err
}

// fechaLarga escribe «21 de enero de 2027», en hora de Colombia.
func fechaLarga(t time.Time) string {
	meses := []string{"enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"}
	l := t.In(time.FixedZone("Colombia", -5*3600))
	return fmt.Sprintf("%d de %s de %d", l.Day(), meses[l.Month()-1], l.Year())
}
