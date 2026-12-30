package finanzas

import (
	"context"
	"encoding/base64"
	"errors"
	"fmt"
	"net/http"
	"slices"
	"strconv"
	"strings"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

const (
	movimientosPorPagina = 50
	movimientosRecientes = 10
)

// Movimiento como lo ve la app. Cuenta: si entra en las cifras del período (un traslado o una cuenta fuera del balance, no).
type Movimiento struct {
	ID         uuid.UUID  `json:"id"`
	Clase      string     `json:"kind"`
	Valor      int64      `json:"amount"`
	Fecha      string     `json:"date"`
	Cuenta     uuid.UUID  `json:"accountId"`
	Destino    *uuid.UUID `json:"toAccountId"`
	Categoria  *uuid.UUID `json:"categoryId"`
	Nota       string     `json:"note"`
	Recurrente *uuid.UUID `json:"recurrenceId"`
	Suma       bool       `json:"counts"`
}

func movimientoDe(f gen.FinEntry, suma bool) Movimiento {
	return Movimiento{ID: f.ID, Clase: f.Kind, Valor: f.Amount, Fecha: f.EntryDate.Format(formatoDeDia), Cuenta: f.FinAccountID, Destino: f.ToAccountID,
		Categoria: f.CategoryID, Nota: f.Note, Recurrente: f.RecurrenceID, Suma: suma}
}

// rango lee desde y hasta; sin ellos, todo.
func rango(r *http.Request) (desde, hasta *time.Time, e *sobre.Error) {
	for _, par := range []struct {
		nombre  string
		destino **time.Time
	}{{"from", &desde}, {"to", &hasta}} {
		crudo := r.URL.Query().Get(par.nombre)
		if crudo == "" {
			continue
		}
		d, ok := leerDia(crudo)
		if !ok {
			return nil, nil, invalido(par.nombre, "Revisa las fechas.")
		}
		*par.destino = &d
	}
	if desde != nil && hasta != nil && hasta.Before(*desde) {
		return nil, nil, invalido("to", "La fecha final es anterior a la inicial.")
	}
	return desde, hasta, nil
}

func filtroDeID(r *http.Request, nombre string) (*uuid.UUID, *sobre.Error) {
	crudo := r.URL.Query().Get(nombre)
	if crudo == "" {
		return nil, nil
	}
	id, err := uuid.Parse(crudo)
	if err != nil {
		return nil, invalido(nombre, "Revisa el filtro.")
	}
	return &id, nil
}

// movimientos atiende GET /finances/entries.
func (s *Servicio) movimientos(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	desde, hasta, e := rango(r)
	if e != nil {
		sobre.Escribir(w, e)
		return
	}
	filtro := gen.ListFinEntriesParams{AccountID: cuentaDe(ctx), Desde: desde, Hasta: hasta, Tope: movimientosPorPagina + 1}
	if clase := r.URL.Query().Get("kind"); clase != "" {
		if !slices.Contains([]string{Ingreso, Gasto, Traslado}, clase) {
			sobre.Escribir(w, invalido("kind", "Revisa el filtro."))
			return
		}
		filtro.Kind = &clase
	}
	if filtro.FinAccountID, e = filtroDeID(r, "account"); e != nil {
		sobre.Escribir(w, e)
		return
	}
	if filtro.CategoryID, e = filtroDeID(r, "category"); e != nil {
		sobre.Escribir(w, e)
		return
	}
	if busca, ok := texto(r.URL.Query().Get("q"), largoDeNota); !ok {
		sobre.Escribir(w, invalido("q", "Busca con menos letras."))
		return
	} else if busca != "" {
		filtro.Patron = ptr("%" + strings.NewReplacer(`\`, `\\`, "%", `\%`, "_", `\_`).Replace(busca) + "%")
	}
	if crudo := r.URL.Query().Get("cursor"); crudo != "" {
		c, ok := leerCursor(crudo)
		if !ok {
			sobre.Escribir(w, errPeticion)
			return
		}
		filtro.AntesDeFecha, filtro.AntesDeCreado, filtro.AntesDeID = &c.fecha, &c.creado, &c.id
	}
	filas, err := s.q.ListFinEntries(ctx, filtro)
	if err != nil {
		s.responderError(w, r, "no se pudieron leer los movimientos", err)
		return
	}
	siguiente := ""
	if len(filas) > movimientosPorPagina {
		filas = filas[:movimientosPorPagina]
		u := filas[len(filas)-1].FinEntry
		siguiente = cursor{u.EntryDate, u.CreatedAt, u.ID}.String()
	}
	salida := make([]Movimiento, 0, len(filas))
	for _, f := range filas {
		salida = append(salida, movimientoDe(f.FinEntry, f.Counts))
	}
	sobre.JSON(w, http.StatusOK, map[string]any{"entries": salida, "cursor": siguiente})
}

// cursor marca hasta dónde llegó la lista: fecha, momento en que se creó e id.
type cursor struct {
	fecha, creado time.Time
	id            uuid.UUID
}

func (c cursor) String() string {
	return base64.RawURLEncoding.EncodeToString(fmt.Appendf(nil, "%s|%d|%s", c.fecha.Format(formatoDeDia), c.creado.UnixMicro(), c.id))
}

func leerCursor(s string) (cursor, bool) {
	crudo, err := base64.RawURLEncoding.DecodeString(s)
	if err != nil || len(crudo) > 120 {
		return cursor{}, false
	}
	p := strings.Split(string(crudo), "|")
	if len(p) != 3 {
		return cursor{}, false
	}
	fecha, ok := leerDia(p[0])
	micros, err := strconv.ParseInt(p[1], 10, 64)
	id, err2 := uuid.Parse(p[2])
	return cursor{fecha, time.UnixMicro(micros).UTC(), id}, ok && err == nil && err2 == nil
}

// guardarMovimiento atiende PUT /finances/entries/{id}: crea o corrige, y dice qué presupuestos llegaron a su aviso.
func (s *Servicio) guardarMovimiento(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	id, e := idDe(r)
	if e != nil {
		sobre.Escribir(w, e)
		return
	}
	var p struct {
		movimientoPedido
		Fecha string `json:"date"`
	}
	if e := leer(w, r, &p); e != nil {
		sobre.Escribir(w, e)
		return
	}
	cuenta := cuentaDe(ctx)
	var alertas []Alerta
	err := s.cambiar(ctx, cuenta, func(q *gen.Queries, tx pgx.Tx) error {
		actual, err := q.GetFinEntry(ctx, gen.GetFinEntryParams{AccountID: cuenta, ID: id})
		var antes usados
		switch {
		case errors.Is(err, pgx.ErrNoRows):
			if n, err := q.CountFinEntries(ctx, cuenta); err != nil {
				return err
			} else if n >= MaximoDeMovimientos {
				return tope("Llegaste al máximo de movimientos. Expórtalos y borra los más viejos.")
			}
		case err != nil:
			return err
		default:
			antes = usados{&actual.FinAccountID, actual.ToAccountID, actual.CategoryID}
		}
		if err := p.validar(ctx, q, cuenta, antes); err != nil {
			return err
		}
		fecha, ok := leerDia(p.Fecha)
		if !ok || fecha.Before(PrimerDia) {
			return invalido("date", "Escribe una fecha válida.")
		}
		if fecha.After(s.hoy()) {
			return invalido("date", "La fecha no puede ser posterior a hoy. Para algo que viene, prográmalo como recurrente.")
		}
		if err := q.UpsertFinEntry(ctx, gen.UpsertFinEntryParams{AccountID: cuenta, ID: id, Kind: p.Clase, Amount: p.Valor, EntryDate: fecha,
			FinAccountID: p.Cuenta, ToAccountID: p.Destino, CategoryID: p.Categoria, Note: p.Nota, At: s.ahora()}); err != nil {
			return err
		}
		if p.Clase == Gasto {
			alertas, err = s.avisarPresupuestos(ctx, q, tx, cuenta, fecha, *p.Categoria)
			return err
		}
		return nil
	})
	if err != nil {
		s.responderError(w, r, "no se pudo guardar el movimiento", err)
		return
	}
	if alertas == nil {
		alertas = []Alerta{}
	}
	sobre.JSON(w, http.StatusOK, map[string]any{"budgetAlerts": alertas})
}

func (s *Servicio) quitarMovimiento(w http.ResponseWriter, r *http.Request) {
	s.quitar(w, r, "no se pudo quitar el movimiento", func(ctx context.Context, q *gen.Queries, cuenta, id uuid.UUID) (int64, error) {
		return q.DeleteFinEntry(ctx, gen.DeleteFinEntryParams{AccountID: cuenta, ID: id})
	})
}

// --------------------------------------------------------------------------------------------------- resumen --

// ParteDelResumen es lo que suma una categoría en el período.
type ParteDelResumen struct {
	Categoria uuid.UUID `json:"categoryId"`
	Clase     string    `json:"kind"`
	Total     int64     `json:"total"`
	Cantidad  int64     `json:"count"`
}

// Resumen del período (FR-025). Ingresos y gastos son la suma de las partes: no pueden contradecirlas.
type Resumen struct {
	Ingresos     int64             `json:"income"`
	Gastos       int64             `json:"expense"`
	Balance      int64             `json:"balance"`
	Partes       []ParteDelResumen `json:"categories"`
	EnCuentas    int64             `json:"accountsBalance"`
	Recientes    []Movimiento      `json:"recent"`
	Presupuestos []Presupuesto     `json:"budgets"`
}

func (s *Servicio) resumen(w http.ResponseWriter, r *http.Request) {
	desde, hasta, e := rango(r)
	if e != nil {
		sobre.Escribir(w, e)
		return
	}
	res, err := s.Resumir(r.Context(), cuentaDe(r.Context()), desde, hasta)
	if err != nil {
		s.responderError(w, r, "no se pudo armar el resumen", err)
		return
	}
	sobre.JSON(w, http.StatusOK, res)
}

// Resumir arma el tablero de un período; sin fechas, de todo.
func (s *Servicio) Resumir(ctx context.Context, cuenta uuid.UUID, desde, hasta *time.Time) (Resumen, error) {
	res := Resumen{Partes: []ParteDelResumen{}, Recientes: []Movimiento{}}
	filas, err := s.q.FinTotals(ctx, gen.FinTotalsParams{AccountID: cuenta, Desde: desde, Hasta: hasta})
	if err != nil {
		return res, err
	}
	for _, f := range filas {
		if f.CategoryID == nil {
			return res, errors.New("finanzas: un ingreso o gasto sin categoría")
		}
		res.Partes = append(res.Partes, ParteDelResumen{Categoria: *f.CategoryID, Clase: f.Kind, Total: f.Total, Cantidad: f.Cantidad})
		if f.Kind == Ingreso {
			res.Ingresos += f.Total
		} else {
			res.Gastos += f.Total
		}
	}
	res.Balance = res.Ingresos - res.Gastos
	cuentas, err := s.cuentasDe(ctx, cuenta)
	if err != nil {
		return res, err
	}
	for _, c := range cuentas {
		if c.Suma && !c.Archivada {
			res.EnCuentas += c.Saldo
		}
	}
	ultimos, err := s.q.ListFinEntries(ctx, gen.ListFinEntriesParams{AccountID: cuenta, Desde: desde, Hasta: hasta, Tope: movimientosRecientes})
	if err != nil {
		return res, err
	}
	for _, f := range ultimos {
		res.Recientes = append(res.Recientes, movimientoDe(f.FinEntry, f.Counts))
	}
	res.Presupuestos, err = s.presupuestosDe(ctx, s.q, cuenta)
	return res, err
}
