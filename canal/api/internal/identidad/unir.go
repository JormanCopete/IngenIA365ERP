package identidad

import (
	"bytes"
	"context"
	"net/http"
	"slices"
	"strings"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/mensajeria"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Unir dos cuentas de la misma persona (feature 039, FR-008; research R14): la que nació con el correo y la que activó con el documento. Pide lo
// mismo que ingresar en la otra, su clave y un código, y también la clave de ésta, como al eliminarla: una de las dos desaparece y no basta con
// encontrar una sesión abierta. Nada se pierde: lo anotado en las dos queda en una.

var (
	ErrUnionInvalida = sobre.Nuevo(http.StatusUnprocessableEntity, "Canal.Union.Invalida", "Los datos de la otra cuenta o su clave no son correctos.")
	ErrUnionMisma    = sobre.Nuevo(http.StatusConflict, "Canal.Union.MismaCuenta", "Esa es la cuenta en la que estás. Escribe los datos de la otra.")
	ErrUnionDos      = sobre.Nuevo(http.StatusConflict, "Canal.Union.DosDocumentos",
		"Las dos cuentas tienen documento, así que son de dos personas y no se pueden unir.")
)

// iniciarUnion atiende POST /api/v1/me/merge/start.
func (s *Servicio) iniciarUnion(w http.ResponseWriter, r *http.Request) {
	inicio := time.Now()
	ctx := r.Context()
	activa, _ := SesionDe(ctx)
	var cuerpo struct {
		Identificacion
		Password        string `json:"password"`
		CurrentPassword string `json:"currentPassword"`
	}
	if e := leer(w, r, &cuerpo); e != nil {
		sobre.Escribir(w, e)
		return
	}
	defer s.igualar(ctx, inicio)
	quien := cuerpo.Identificacion.leer()
	if !quien.valido {
		sobre.Escribir(w, cuerpo.invalido())
		return
	}
	mia, err := s.q.GetAccount(ctx, activa.CuentaID)
	if err != nil {
		s.fallo(w, r, "no se pudo leer la cuenta", err)
		return
	}
	if err := s.comprobarClave(ctx, llaveDe(mia), mia, true, cuerpo.CurrentPassword, ErrClaveIncorrecta); err != nil {
		escribirError(w, s, r, err)
		return
	}
	otra, existe, err := s.cuentaDe(ctx, quien)
	if err != nil {
		s.fallo(w, r, "no se pudo leer la otra cuenta", err)
		return
	}
	if existe && otra.ID == activa.CuentaID {
		sobre.Escribir(w, ErrUnionMisma)
		return
	}
	if err := s.comprobarClave(ctx, quien.llave, otra, existe, cuerpo.Password, ErrUnionInvalida); err != nil {
		escribirError(w, s, r, err)
		return
	}
	if otra.Status != cuentaActiva {
		sobre.Escribir(w, ErrCuentaBloqueada)
		return
	}
	if activa.Documento.Tiene() && otra.DocumentType != nil {
		sobre.Escribir(w, ErrUnionDos)
		return
	}
	if e := s.limitarDesafios(ctx, quien.llave); e != nil {
		sobre.Escribir(w, e)
		return
	}
	id, err := s.nuevoDesafio(ctx, s.q, gen.InsertChallengeParams{Purpose: propositoUnir, AccountID: &otra.ID, RequesterAccountID: &activa.CuentaID,
		DocumentKey: quien.llave})
	if err != nil {
		s.fallo(w, r, "no se pudo crear el desafío de unión", err)
		return
	}
	_, sms := s.cooperativaDeLaCuenta(ctx, &otra.ID)
	sobre.JSON(w, http.StatusOK, RespuestaDeInicio{ChallengeID: id, Channels: s.canalesDeContacto(otra.Email, otra.Mobile, sms)})
}

// verificarUnion atiende POST /api/v1/me/merge/verify: con el código, une. Si la cuenta de la sesión es la que desaparece, abre la sesión en la
// que queda; el equipo conserva la confianza que tenía.
func (s *Servicio) verificarUnion(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	activa, _ := SesionDe(ctx)
	var cuerpo struct {
		ChallengeID uuid.UUID `json:"challengeId"`
		Code        string    `json:"code"`
	}
	if e := leer(w, r, &cuerpo); e != nil {
		sobre.Escribir(w, e)
		return
	}
	if !s.esDeLaSesion(ctx, cuerpo.ChallengeID) {
		sobre.Escribir(w, ErrDesafioVencido)
		return
	}
	credencial, hashCredencial, err := NuevoSecreto()
	if err != nil {
		s.fallo(w, r, "no se pudo generar la credencial de dispositivo", err)
		return
	}
	resp := RespuestaDeSesion{Session: estadoDe(activa)}
	var queda gen.Account
	var correos []string
	e := s.verificarCodigo(ctx, cuerpo.ChallengeID, strings.TrimSpace(cuerpo.Code), propositoUnir, nil,
		func(q *gen.Queries, tx pgx.Tx, d gen.OtpChallenge) error {
			if d.AccountID == nil || d.RequesterAccountID == nil || *d.RequesterAccountID != activa.CuentaID {
				return ErrDesafioVencido
			}
			mia, otra, err := tomarLasDos(ctx, q, activa.CuentaID, *d.AccountID)
			if err != nil {
				return err
			}
			if mia.Status != cuentaActiva || otra.Status != cuentaActiva {
				return ErrCuentaBloqueada
			}
			if mia.DocumentType != nil && otra.DocumentType != nil {
				return ErrUnionDos
			}
			// Permanece la que tiene documento; sin documento en ninguna, la de la sesión.
			permanece, desaparece := mia, otra
			if otra.DocumentType != nil {
				permanece, desaparece = otra, mia
			}
			// Antes de unir: el equipo de la cuenta que desaparece se borra con ella.
			confianza := false
			if activa.DispositivoID != nil {
				equipo, err := q.GetDevice(ctx, *activa.DispositivoID)
				if err != nil {
					return err
				}
				confianza = equipo.CredentialHash != nil
			}
			correos = correosDe(mia, otra)
			movidos, err := s.unir(ctx, q, tx, permanece, desaparece)
			if err != nil {
				return err
			}
			if queda, err = q.GetAccount(ctx, permanece.ID); err != nil {
				return err
			}
			if err := s.o.Auditoria.EnTransaccion(tx).Registrar(ctx, "Canal.Cuenta.Unida", permanece.ID.String(),
				map[string]any{"desaparece": desaparece.ID, "movimientos": movidos}); err != nil {
				return err
			}
			if permanece.ID == activa.CuentaID {
				credencial = ""
				return nil
			}
			if !confianza {
				credencial, hashCredencial = "", nil
			}
			dispositivo, err := s.nuevoDispositivo(ctx, q, r, queda.ID, hashCredencial, s.ahora())
			if err != nil {
				return err
			}
			abierta := confianza && activa.VencePersonal != nil
			if abierta {
				if err := q.SetDeviceKeepPersonal(ctx, gen.SetDeviceKeepPersonalParams{ID: *dispositivo, AccountID: queda.ID, KeepPersonal: true}); err != nil {
					return err
				}
			}
			resp, err = s.nuevaSesion(ctx, q, w, r, queda, dispositivo, abierta)
			return err
		})
	if e != nil {
		sobre.Escribir(w, e)
		return
	}
	// A los dos correos que había: el que deja de servir es el que más necesita saberlo.
	for _, correo := range correos {
		s.avisar(ctx, mensajeria.AvisoDeUnion(correo))
	}
	s.entregarCredencialDeDispositivo(w, r, &resp, credencial)
	sobre.JSON(w, http.StatusOK, resp)
}

// tomarLasDos bloquea las dos cuentas siempre en el mismo orden: dos uniones cruzadas no se esperan una a la otra.
func tomarLasDos(ctx context.Context, q *gen.Queries, mia, otra uuid.UUID) (gen.Account, gen.Account, error) {
	primera, segunda := mia, otra
	if bytes.Compare(otra[:], mia[:]) < 0 {
		primera, segunda = otra, mia
	}
	a, err := q.LockAccount(ctx, primera)
	if err != nil {
		return a, a, err
	}
	b, err := q.LockAccount(ctx, segunda)
	if err != nil {
		return a, b, err
	}
	if primera == mia {
		return a, b, nil
	}
	return b, a, nil
}

// unir pasa a permanece todo lo de desaparece y la deja sin datos de la persona. Devuelve cuántos movimientos de Mis finanzas pasaron.
func (s *Servicio) unir(ctx context.Context, q *gen.Queries, tx pgx.Tx, permanece, desaparece gen.Account) (int64, error) {
	ahora := s.ahora()
	a, de := permanece.ID, desaparece.ID
	motivo := "merged"
	if _, err := q.EndOtherSessions(ctx, gen.EndOtherSessionsParams{AccountID: de, At: ahora, EndReason: &motivo, KeepID: uuid.Nil}); err != nil {
		return 0, err
	}
	// Las relaciones de Mis finanzas llevan la cuenta: mientras se mudan no cuadran, y se comprueban al confirmar.
	if _, err := tx.Exec(ctx, "SET CONSTRAINTS ALL DEFERRED"); err != nil {
		return 0, err
	}
	var movidos int64
	for _, paso := range []func() error{
		func() error { return q.SuppressSessions(ctx, de) },
		func() error {
			return q.SuppressChallenges(ctx, gen.SuppressChallengesParams{AccountID: &de, DocumentKeys: llavesDe(desaparece)})
		},
		func() error { return q.DeleteCeremonies(ctx, &de) },
		func() error { return q.DeletePushSubscriptions(ctx, de) },
		func() error { return q.DeleteDevices(ctx, de) },
		func() error {
			return q.MoveNotificationPreferences(ctx, gen.MoveNotificationPreferencesParams{ToAccount: a, FromAccount: de})
		},
		func() error { return q.DeleteNotificationPreferences(ctx, de) },
		func() error {
			return q.CopyPlatformAcceptances(ctx, gen.CopyPlatformAcceptancesParams{ToAccount: a, FromAccount: de})
		},
		func() error {
			return q.MergeFinAccountNames(ctx, gen.MergeFinAccountNamesParams{ToAccount: a, FromAccount: de, At: ahora})
		},
		func() error {
			return q.MergeFinDefaultAccount(ctx, gen.MergeFinDefaultAccountParams{ToAccount: a, FromAccount: de, At: ahora})
		},
		func() error {
			return q.MergeFinEntriesCategory(ctx, gen.MergeFinEntriesCategoryParams{ToAccount: a, FromAccount: de})
		},
		func() error {
			return q.MergeFinRecurrencesCategory(ctx, gen.MergeFinRecurrencesCategoryParams{ToAccount: a, FromAccount: de})
		},
		func() error {
			return q.MergeFinBudgetsCategory(ctx, gen.MergeFinBudgetsCategoryParams{ToAccount: a, FromAccount: de})
		},
		func() error {
			return q.MergeFinDropBudgets(ctx, gen.MergeFinDropBudgetsParams{ToAccount: a, FromAccount: de})
		},
		func() error {
			return q.MergeFinDropCategories(ctx, gen.MergeFinDropCategoriesParams{ToAccount: a, FromAccount: de})
		},
		func() error { return q.MoveFinAccounts(ctx, gen.MoveFinAccountsParams{ToAccount: a, FromAccount: de}) },
		func() error {
			return q.MoveFinCategories(ctx, gen.MoveFinCategoriesParams{ToAccount: a, FromAccount: de})
		},
		func() (err error) {
			movidos, err = q.MoveFinEntries(ctx, gen.MoveFinEntriesParams{ToAccount: a, FromAccount: de})
			return err
		},
		func() error { return q.MoveFinBudgets(ctx, gen.MoveFinBudgetsParams{ToAccount: a, FromAccount: de}) },
		func() error {
			return q.MoveFinBudgetAlerts(ctx, gen.MoveFinBudgetAlertsParams{ToAccount: a, FromAccount: de})
		},
		func() error {
			return q.MoveFinRecurrences(ctx, gen.MoveFinRecurrencesParams{ToAccount: a, FromAccount: de})
		},
		func() error { return q.MarkAccountMerged(ctx, gen.MarkAccountMergedParams{ID: de, MergedInto: &a}) },
		func() error {
			return q.CompleteMergedAccount(ctx, gen.CompleteMergedAccountParams{ID: a, LoginEmail: desaparece.LoginEmail, Mobile: desaparece.Mobile,
				AdultDeclaredAt: desaparece.AdultDeclaredAt})
		},
	} {
		if err := paso(); err != nil {
			return 0, err
		}
	}
	return movidos, nil
}

// correosDe: los de contacto de las cuentas, sin repetir.
func correosDe(cuentas ...gen.Account) []string {
	var correos []string
	for _, c := range cuentas {
		if c.Email != nil && !slices.ContainsFunc(correos, func(otro string) bool { return strings.EqualFold(otro, *c.Email) }) {
			correos = append(correos, *c.Email)
		}
	}
	return correos
}
