package finanzas

import (
	"context"
	"errors"
	"fmt"
	"net/http"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/avisos"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Presupuesto con lo gastado en el período de hoy. Sin categoría es el total de gastos.
type Presupuesto struct {
	ID        uuid.UUID  `json:"id"`
	Categoria *uuid.UUID `json:"categoryId"`
	Periodo   string     `json:"period"`
	Valor     int64      `json:"amount"`
	Aviso     int        `json:"alertPercent"`
	Gastado   int64      `json:"spent"`
	Desde     string     `json:"from"`
	Hasta     string     `json:"to"`
}

// Alerta: un presupuesto que acaba de llegar a su porcentaje.
type Alerta struct {
	Presupuesto uuid.UUID  `json:"budgetId"`
	Categoria   *uuid.UUID `json:"categoryId"`
	Porcentaje  int64      `json:"percent"`
}

func (s *Servicio) presupuestosDe(ctx context.Context, q *gen.Queries, cuenta uuid.UUID) ([]Presupuesto, error) {
	filas, err := q.ListFinBudgets(ctx, cuenta)
	if err != nil {
		return nil, err
	}
	hoy := s.hoy()
	r := make([]Presupuesto, 0, len(filas))
	for _, f := range filas {
		p, _, err := gastoDe(ctx, q, f, hoy)
		if err != nil {
			return nil, err
		}
		r = append(r, p)
	}
	return r, nil
}

func gastoDe(ctx context.Context, q *gen.Queries, f gen.FinBudget, hoy time.Time) (Presupuesto, time.Time, error) {
	desde, hasta, ok := PeriodoDe(f.Period, hoy)
	if !ok {
		return Presupuesto{}, desde, fmt.Errorf("finanzas: período %q desconocido", f.Period)
	}
	gastado, err := q.FinSpent(ctx, gen.FinSpentParams{AccountID: f.AccountID, Desde: desde, Hasta: hasta, CategoryID: f.CategoryID})
	return Presupuesto{ID: f.ID, Categoria: f.CategoryID, Periodo: f.Period, Valor: f.Amount, Aviso: int(f.AlertPercent), Gastado: gastado,
		Desde: desde.Format(formatoDeDia), Hasta: hasta.Format(formatoDeDia)}, desde, err
}

func (s *Servicio) presupuestos(w http.ResponseWriter, r *http.Request) {
	lista, err := s.presupuestosDe(r.Context(), s.q, cuentaDe(r.Context()))
	if err != nil {
		s.responderError(w, r, "no se pudieron leer los presupuestos", err)
		return
	}
	sobre.JSON(w, http.StatusOK, map[string]any{"budgets": lista})
}

func (s *Servicio) guardarPresupuesto(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	id, e := idDe(r)
	if e != nil {
		sobre.Escribir(w, e)
		return
	}
	var p struct {
		Categoria *uuid.UUID `json:"categoryId"`
		Periodo   string     `json:"period"`
		Valor     int64      `json:"amount"`
		Aviso     int32      `json:"alertPercent"`
	}
	if e := leer(w, r, &p); e != nil {
		sobre.Escribir(w, e)
		return
	}
	cuenta := cuentaDe(ctx)
	err := s.cambiar(ctx, cuenta, func(q *gen.Queries, _ pgx.Tx) error {
		if _, _, ok := PeriodoDe(p.Periodo, s.hoy()); !ok {
			return invalido("period", "Escoge cada cuánto se renueva.")
		}
		if p.Valor < 1 || p.Valor > ValorMaximo {
			return invalido("amount", "Escribe un valor mayor que cero.")
		}
		if p.Aviso < 1 || p.Aviso > 100 {
			return invalido("alertPercent", "El aviso va entre 1 % y 100 %.")
		}
		actual, err := q.GetFinBudget(ctx, gen.GetFinBudgetParams{AccountID: cuenta, ID: id})
		nuevo := errors.Is(err, pgx.ErrNoRows)
		if err != nil && !nuevo {
			return err
		}
		if nuevo {
			if n, err := q.CountFinBudgets(ctx, cuenta); err != nil {
				return err
			} else if n >= MaximoDePresupuestos {
				return tope("Llegaste al máximo de 50 presupuestos. Borra uno que no uses.")
			}
		}
		if p.Categoria != nil {
			c, err := q.GetFinCategory(ctx, gen.GetFinCategoryParams{AccountID: cuenta, ID: *p.Categoria})
			if errors.Is(err, pgx.ErrNoRows) || (err == nil && c.Kind != Gasto) {
				return invalido("categoryId", "Escoge una categoría de gastos de la lista.")
			}
			if err != nil {
				return err
			}
			if c.ArchivedAt != nil && (actual.CategoryID == nil || *actual.CategoryID != *p.Categoria) {
				return invalido("categoryId", "Esa categoría está archivada. Escoge otra.")
			}
		}
		if repetido, err := q.OtherFinBudgetExists(ctx, gen.OtherFinBudgetExistsParams{AccountID: cuenta, ID: id, Period: p.Periodo,
			CategoryID: p.Categoria}); err != nil {
			return err
		} else if repetido {
			return invalido("categoryId", "Ya tienes un presupuesto de eso para ese período. Cámbialo en vez de crear otro.")
		}
		return q.UpsertFinBudget(ctx, gen.UpsertFinBudgetParams{AccountID: cuenta, ID: id, CategoryID: p.Categoria, Period: p.Periodo, Amount: p.Valor,
			AlertPercent: p.Aviso, At: s.ahora()})
	})
	s.confirmar(w, r, "no se pudo guardar el presupuesto", err)
}

func (s *Servicio) quitarPresupuesto(w http.ResponseWriter, r *http.Request) {
	s.quitar(w, r, "no se pudo quitar el presupuesto", func(ctx context.Context, q *gen.Queries, cuenta, id uuid.UUID) (int64, error) {
		return q.DeleteFinBudget(ctx, gen.DeleteFinBudgetParams{AccountID: cuenta, ID: id})
	})
}

// avisarPresupuestos mira, después de un gasto, si algún presupuesto llegó a su porcentaje en el período de hoy, y lo dice una sola vez
// (FR-026). El aviso no lleva nombre ni valor: se ve con el teléfono bloqueado.
func (s *Servicio) avisarPresupuestos(ctx context.Context, q *gen.Queries, tx pgx.Tx, cuenta uuid.UUID, fecha time.Time, categoria uuid.UUID) ([]Alerta, error) {
	filas, err := q.ListFinBudgets(ctx, cuenta)
	if err != nil {
		return nil, err
	}
	hoy := s.hoy()
	var alertas []Alerta
	for _, f := range filas {
		if f.CategoryID != nil && *f.CategoryID != categoria {
			continue
		}
		if desde, hasta, ok := PeriodoDe(f.Period, hoy); !ok || fecha.Before(desde) || fecha.After(hasta) {
			continue // un gasto de otro período no mueve el de hoy
		}
		p, desde, err := gastoDe(ctx, q, f, hoy)
		if err != nil {
			return nil, err
		}
		// Sin dividir: 79,9 % no es 80 %.
		if p.Gastado*100 < p.Valor*int64(p.Aviso) {
			continue
		}
		n, err := q.InsertFinBudgetAlert(ctx, gen.InsertFinBudgetAlertParams{AccountID: cuenta, BudgetID: f.ID, PeriodStart: desde, At: s.ahora()})
		if err != nil {
			return nil, err
		}
		if n == 0 {
			continue
		}
		alertas = append(alertas, Alerta{Presupuesto: f.ID, Categoria: f.CategoryID, Porcentaje: p.Gastado * 100 / p.Valor})
		if _, err := s.o.Encolador.InsertTx(ctx, tx, avisos.ArgsEnviarAviso{Cuenta: cuenta, Clase: avisos.Presupuesto, Titulo: "Revisa tu presupuesto",
			Cuerpo: fmt.Sprintf("Uno de tus presupuestos llegó al %d %%.", p.Aviso), URL: s.o.Publico + "/finanzas/presupuestos",
			Llave: "presupuesto:" + f.ID.String() + ":" + desde.Format(formatoDeDia)}, nil); err != nil {
			return nil, err
		}
	}
	return alertas, nil
}
