package finanzas

import (
	"context"
	"errors"
	"net/http"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"
	"github.com/riverqueue/river"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/avisos"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/trabajos"
)

// Qué hace un recurrente cuando llega su fecha.
const (
	Automatico = "auto"
	Recordar   = "remind"
)

// Los recordatorios esperan a esta hora de Colombia; lo que se registra solo, no.
const horaDeRecordar = 7

// Nadie programa algo para dentro de más de diez años: es un año mal escrito.
const anosParaEmpezar = 10

// Recurrente es un movimiento que se repite.
type Recurrente struct {
	ID         uuid.UUID  `json:"id"`
	Clase      string     `json:"kind"`
	Valor      int64      `json:"amount"`
	Cuenta     uuid.UUID  `json:"accountId"`
	Destino    *uuid.UUID `json:"toAccountId"`
	Categoria  *uuid.UUID `json:"categoryId"`
	Nota       string     `json:"note"`
	Frecuencia string     `json:"frequency"`
	Modo       string     `json:"mode"`
	Inicio     string     `json:"startsOn"`
	Fin        *string    `json:"endsOn"`
	// Proxima es nula cuando ya pasó la última.
	Proxima *string `json:"nextOn"`
	Activo  bool    `json:"isActive"`
}

func diaEscrito(d *time.Time) *string {
	if d == nil {
		return nil
	}
	return ptr(d.Format(formatoDeDia))
}

func (s *Servicio) recurrentes(w http.ResponseWriter, r *http.Request) {
	filas, err := s.q.ListFinRecurrences(r.Context(), cuentaDe(r.Context()))
	if err != nil {
		s.responderError(w, r, "no se pudieron leer los recurrentes", err)
		return
	}
	lista := make([]Recurrente, 0, len(filas))
	for _, f := range filas {
		lista = append(lista, Recurrente{ID: f.ID, Clase: f.Kind, Valor: f.Amount, Cuenta: f.FinAccountID, Destino: f.ToAccountID, Categoria: f.CategoryID,
			Nota: f.Note, Frecuencia: f.Frequency, Modo: f.Mode, Inicio: f.StartsOn.Format(formatoDeDia), Fin: diaEscrito(f.EndsOn), Proxima: diaEscrito(f.NextOn),
			Activo: f.IsActive})
	}
	sobre.JSON(w, http.StatusOK, map[string]any{"recurrences": lista})
}

// guardarRecurrente atiende PUT /finances/recurrences/{id}. Uno automático que empieza hoy registra el primero de una vez.
func (s *Servicio) guardarRecurrente(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	id, e := idDe(r)
	if e != nil {
		sobre.Escribir(w, e)
		return
	}
	var p struct {
		movimientoPedido
		Frecuencia string  `json:"frequency"`
		Modo       string  `json:"mode"`
		Inicio     string  `json:"startsOn"`
		Fin        *string `json:"endsOn"`
		Activo     bool    `json:"isActive"`
	}
	if e := leer(w, r, &p); e != nil {
		sobre.Escribir(w, e)
		return
	}
	cuenta := cuentaDe(ctx)
	var alertas []Alerta
	err := s.cambiar(ctx, cuenta, func(q *gen.Queries, tx pgx.Tx) error {
		actual, err := q.GetFinRecurrence(ctx, gen.GetFinRecurrenceParams{AccountID: cuenta, ID: id})
		nuevo := errors.Is(err, pgx.ErrNoRows)
		if err != nil && !nuevo {
			return err
		}
		if nuevo {
			if n, err := q.CountFinRecurrences(ctx, cuenta); err != nil {
				return err
			} else if n >= MaximoDeRecurrentes {
				return tope("Llegaste al máximo de 100 recurrentes. Borra uno que no uses.")
			}
		}
		var antes usados
		if !nuevo && !p.Activo { // uno activo no puede registrar en una cuenta archivada
			antes = usados{&actual.FinAccountID, actual.ToAccountID, actual.CategoryID}
		}
		if err := p.validar(ctx, q, cuenta, antes); err != nil {
			return err
		}
		if !FrecuenciaValida(p.Frecuencia) {
			return invalido("frequency", "Escoge cada cuánto se repite.")
		}
		if p.Modo != Automatico && p.Modo != Recordar {
			return invalido("mode", "Escoge si se registra solo o si te lo recordamos.")
		}
		hoy := s.hoy()
		inicio, ok := leerDia(p.Inicio)
		if !ok || inicio.After(hoy.AddDate(anosParaEmpezar, 0, 0)) {
			return invalido("startsOn", "Escribe una fecha válida.")
		}
		mismoInicio := !nuevo && actual.StartsOn.Equal(inicio)
		if !mismoInicio && inicio.Before(hoy) {
			return invalido("startsOn", "Empieza hoy o más adelante. Lo que ya pasó regístralo como un movimiento.")
		}
		var fin *time.Time
		if p.Fin != nil && *p.Fin != "" {
			f, ok := leerDia(*p.Fin)
			if !ok {
				return invalido("endsOn", "Escribe una fecha válida.")
			}
			if f.Before(inicio) {
				return invalido("endsOn", "La última fecha es anterior a la primera.")
			}
			fin = &f
		}
		// La serie sigue donde iba. Una nueva, una que cambió de calendario o una que se reactiva, desde hoy: lo que no se registró en pausa no
		// aparece de golpe.
		desde := hoy
		if mismoInicio && actual.Frequency == p.Frecuencia && actual.NextOn != nil && (actual.IsActive == p.Activo || actual.NextOn.After(hoy)) {
			desde = *actual.NextOn
		}
		ahora := s.ahora()
		if err := q.UpsertFinRecurrence(ctx, gen.UpsertFinRecurrenceParams{AccountID: cuenta, ID: id, Kind: p.Clase, Amount: p.Valor, FinAccountID: p.Cuenta,
			ToAccountID: p.Destino, CategoryID: p.Categoria, Note: p.Nota, Frequency: p.Frecuencia, Mode: p.Modo, StartsOn: inicio, EndsOn: fin,
			NextOn: proximaDe(p.Frecuencia, inicio, fin, desde), IsActive: p.Activo, At: ahora}); err != nil {
			return err
		}
		if !p.Activo || p.Modo != Automatico {
			return nil
		}
		guardado, err := q.GetFinRecurrence(ctx, gen.GetFinRecurrenceParams{AccountID: cuenta, ID: id})
		if err != nil {
			return err
		}
		alertas, err = s.ponerAlDia(ctx, q, tx, guardado, hoy)
		return err
	})
	if err != nil {
		s.responderError(w, r, "no se pudo guardar el recurrente", err)
		return
	}
	if alertas == nil {
		alertas = []Alerta{}
	}
	sobre.JSON(w, http.StatusOK, map[string]any{"budgetAlerts": alertas})
}

// quitarRecurrente lo borra; lo que ya registró se queda.
func (s *Servicio) quitarRecurrente(w http.ResponseWriter, r *http.Request) {
	s.quitar(w, r, "no se pudo quitar el recurrente", func(ctx context.Context, q *gen.Queries, cuenta, id uuid.UUID) (int64, error) {
		return q.DeleteFinRecurrence(ctx, gen.DeleteFinRecurrenceParams{AccountID: cuenta, ID: id})
	})
}

// ponerAlDia registra o recuerda lo que ya tocaba y deja la próxima fecha. Va con la fila de la cuenta tomada.
func (s *Servicio) ponerAlDia(ctx context.Context, q *gen.Queries, tx pgx.Tx, f gen.FinRecurrence, hoy time.Time) ([]Alerta, error) {
	if !f.IsActive || f.NextOn == nil || f.NextOn.After(hoy) {
		return nil, nil
	}
	if f.Mode == Recordar {
		// Si pasaron varias (el servicio estuvo detenido), un solo recordatorio: el de la última.
		ultima := *f.NextOn
		for p := &ultima; p != nil && !p.After(hoy); p = proximaDe(f.Frequency, f.StartsOn, f.EndsOn, p.AddDate(0, 0, 1)) {
			ultima = *p
		}
		if _, err := s.o.Encolador.InsertTx(ctx, tx, avisos.ArgsEnviarAviso{Cuenta: f.AccountID, Clase: avisos.Recurrente,
			Titulo: "Tienes un movimiento por registrar", Cuerpo: "Llegó la fecha de un movimiento que programaste en Mis finanzas.",
			URL:   s.o.Publico + "/finanzas/recurrentes?registrar=" + f.ID.String() + "&fecha=" + ultima.Format(formatoDeDia),
			Llave: "recurrente:" + f.ID.String() + ":" + ultima.Format(formatoDeDia)}, nil); err != nil {
			return nil, err
		}
		return nil, s.dejarProxima(ctx, q, f, proximaDe(f.Frequency, f.StartsOn, f.EndsOn, ultima.AddDate(0, 0, 1)))
	}

	registrados, err := q.CountFinEntries(ctx, f.AccountID)
	if err != nil {
		return nil, err
	}
	var alertas []Alerta
	proxima := f.NextOn
	for proxima != nil && !proxima.After(hoy) {
		if registrados >= MaximoDeMovimientos {
			// Espera a que la persona haga espacio, y se lo dice una vez al día (la llave), aunque el trabajo corra cada hora.
			if _, err := s.o.Encolador.InsertTx(ctx, tx, avisos.ArgsEnviarAviso{Cuenta: f.AccountID, Clase: avisos.Recurrente,
				Titulo: "No pudimos registrar un movimiento", Cuerpo: "Llegaste al máximo de movimientos de Mis finanzas. Descárgalos y borra los más viejos: " +
					"lo que programaste se registra cuando haya espacio.",
				URL:   s.o.Publico + "/finanzas/movimientos",
				Llave: "recurrente-sin-espacio:" + f.ID.String() + ":" + proxima.Format(formatoDeDia)}, nil); err != nil {
				return nil, err
			}
			break
		}
		fecha := *proxima
		n, err := q.InsertRecurringFinEntry(ctx, gen.InsertRecurringFinEntryParams{AccountID: f.AccountID, ID: idDeOcurrencia(f.ID, fecha), Kind: f.Kind,
			Amount: f.Amount, EntryDate: fecha, FinAccountID: f.FinAccountID, ToAccountID: f.ToAccountID, CategoryID: f.CategoryID, Note: f.Note,
			RecurrenceID: f.ID, At: s.ahora()})
		if err != nil {
			return nil, err
		}
		registrados += n
		if n > 0 && f.Kind == Gasto {
			nuevas, err := s.avisarPresupuestos(ctx, q, tx, f.AccountID, fecha, *f.CategoryID)
			if err != nil {
				return nil, err
			}
			alertas = append(alertas, nuevas...)
		}
		proxima = proximaDe(f.Frequency, f.StartsOn, f.EndsOn, fecha.AddDate(0, 0, 1))
	}
	return alertas, s.dejarProxima(ctx, q, f, proxima)
}

func (s *Servicio) dejarProxima(ctx context.Context, q *gen.Queries, f gen.FinRecurrence, proxima *time.Time) error {
	return q.SetFinRecurrenceNext(ctx, gen.SetFinRecurrenceNextParams{AccountID: f.AccountID, ID: f.ID, NextOn: proxima})
}

// idDeOcurrencia sale del recurrente y la fecha: registrar dos veces la misma no la repite.
func idDeOcurrencia(recurrente uuid.UUID, fecha time.Time) uuid.UUID {
	return uuid.NewSHA1(recurrente, []byte(fecha.Format(formatoDeDia)))
}

// ------------------------------------------------------------------------------------------------- el trabajo --

// ArgsRegistrarRecurrentes es el trabajo de cada hora.
type ArgsRegistrarRecurrentes struct{}

// Kind del trabajo.
func (ArgsRegistrarRecurrentes) Kind() string { return "run_finance_recurrences" }

// InsertOpts: sin reintentos; el de la hora siguiente recoge lo que falte.
func (ArgsRegistrarRecurrentes) InsertOpts() river.InsertOpts {
	return river.InsertOpts{MaxAttempts: 1}
}

// TrabajadorDeRecurrentes corre RegistrarRecurrentes.
type TrabajadorDeRecurrentes struct {
	river.WorkerDefaults[ArgsRegistrarRecurrentes]
	Finanzas *Servicio
}

// Work atiende el trabajo.
func (t *TrabajadorDeRecurrentes) Work(ctx context.Context, _ *river.Job[ArgsRegistrarRecurrentes]) error {
	return t.Finanzas.RegistrarRecurrentes(ctx)
}

// Timeout: puede haber muchos el primero de mes.
func (t *TrabajadorDeRecurrentes) Timeout(*river.Job[ArgsRegistrarRecurrentes]) time.Duration {
	return 20 * time.Minute
}

// RegistrarRecurrentes pone al día todo lo que ya tocaba, cada uno en su transacción: uno que falle no detiene a los demás.
func (s *Servicio) RegistrarRecurrentes(ctx context.Context) error {
	if encendida, err := s.o.Encendida(ctx); err != nil || !encendida {
		return err
	}
	hoy := s.hoy()
	filas, err := s.q.DueFinRecurrences(ctx, gen.DueFinRecurrencesParams{Hoy: hoy,
		Recordar: s.o.Ahora().In(trabajos.HoraDeColombia).Hour() >= horaDeRecordar})
	if err != nil {
		return err
	}
	var fallos error
	for _, f := range filas {
		if ctx.Err() != nil {
			return errors.Join(fallos, ctx.Err())
		}
		err := s.cambiar(ctx, f.AccountID, func(q *gen.Queries, tx pgx.Tx) error {
			r, err := q.GetFinRecurrence(ctx, gen.GetFinRecurrenceParams(f))
			if errors.Is(err, pgx.ErrNoRows) {
				return nil
			}
			if err != nil {
				return err
			}
			_, err = s.ponerAlDia(ctx, q, tx, r, hoy)
			return err
		})
		if err != nil && !errors.Is(err, ErrNoExiste) {
			s.o.Logger.ErrorContext(ctx, "no se pudo poner al día un recurrente", "recurrente", f.ID, "error", err)
			fallos = errors.Join(fallos, err)
		}
	}
	return fallos
}
