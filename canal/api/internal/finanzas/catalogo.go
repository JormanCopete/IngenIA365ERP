package finanzas

import (
	"context"
	"errors"
	"net/http"
	"slices"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Cuenta es un lugar donde la persona tiene o debe dinero.
type Cuenta struct {
	ID             uuid.UUID `json:"id"`
	Nombre         string    `json:"name"`
	Clase          string    `json:"kind"`
	SaldoInicial   int64     `json:"openingBalance"`
	Saldo          int64     `json:"balance"`
	Suma           bool      `json:"includeInBalance"`
	Predeterminada bool      `json:"isDefault"`
	Archivada      bool      `json:"archived"`
}

// Categoria de ingresos o de gastos.
type Categoria struct {
	ID        uuid.UUID `json:"id"`
	Clase     string    `json:"kind"`
	Nombre    string    `json:"name"`
	Icono     string    `json:"icon"`
	Color     string    `json:"color"`
	Archivada bool      `json:"archived"`
}

// asegurarIniciales crea «Efectivo» y las categorías de siempre la primera vez que la persona entra.
func (s *Servicio) asegurarIniciales(ctx context.Context, cuenta uuid.UUID) error {
	if n, err := s.q.CountFinAccounts(ctx, cuenta); err != nil || n > 0 {
		return err
	}
	return s.cambiar(ctx, cuenta, func(q *gen.Queries, _ pgx.Tx) error {
		if n, err := q.CountFinAccounts(ctx, cuenta); err != nil || n > 0 {
			return err
		}
		ahora := s.ahora()
		if err := q.InsertInitialFinAccount(ctx, gen.InsertInitialFinAccountParams{AccountID: cuenta, ID: idInicial(cuenta, "efectivo"), Name: "Efectivo",
			Kind: "cash", At: ahora}); err != nil {
			return err
		}
		for i, c := range categoriasIniciales {
			// Un microsegundo de diferencia: la lista sale en este orden.
			if err := q.InsertInitialFinCategory(ctx, gen.InsertInitialFinCategoryParams{AccountID: cuenta, ID: idInicial(cuenta, c.codigo), Kind: c.clase,
				Name: c.nombre, Icon: c.icono, Color: c.color, SystemCode: &c.codigo, At: ahora.Add(time.Duration(i) * time.Microsecond)}); err != nil {
				return err
			}
		}
		return nil
	})
}

// idInicial sale de la cuenta y el código: crearlas dos veces a la vez no las repite.
func idInicial(cuenta uuid.UUID, codigo string) uuid.UUID {
	return uuid.NewSHA1(cuenta, []byte("finanzas:"+codigo))
}

func (s *Servicio) cuentasDe(ctx context.Context, cuenta uuid.UUID) ([]Cuenta, error) {
	filas, err := s.q.ListFinAccounts(ctx, cuenta)
	if err != nil {
		return nil, err
	}
	r := make([]Cuenta, 0, len(filas))
	for _, f := range filas {
		r = append(r, Cuenta{ID: f.ID, Nombre: f.Name, Clase: f.Kind, SaldoInicial: f.OpeningBalance, Saldo: f.Balance, Suma: f.IncludeInBalance,
			Predeterminada: f.IsDefault, Archivada: f.ArchivedAt != nil})
	}
	return r, nil
}

func (s *Servicio) categoriasDe(ctx context.Context, cuenta uuid.UUID) ([]Categoria, error) {
	filas, err := s.q.ListFinCategories(ctx, cuenta)
	if err != nil {
		return nil, err
	}
	r := make([]Categoria, 0, len(filas))
	for _, f := range filas {
		r = append(r, Categoria{ID: f.ID, Clase: f.Kind, Nombre: f.Name, Icono: f.Icon, Color: f.Color, Archivada: f.ArchivedAt != nil})
	}
	return r, nil
}

// catalogo atiende GET /finances/catalog: con qué se registra un movimiento.
func (s *Servicio) catalogo(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	cuenta := cuentaDe(ctx)
	if err := s.asegurarIniciales(ctx, cuenta); err != nil {
		s.responderError(w, r, "no se pudieron crear las cuentas y categorías iniciales", err)
		return
	}
	cuentas, err := s.cuentasDe(ctx, cuenta)
	if err != nil {
		s.responderError(w, r, "no se pudieron leer las cuentas", err)
		return
	}
	categorias, err := s.categoriasDe(ctx, cuenta)
	if err != nil {
		s.responderError(w, r, "no se pudieron leer las categorías", err)
		return
	}
	sobre.JSON(w, http.StatusOK, map[string]any{"accounts": cuentas, "categories": categorias, "icons": Iconos, "colors": Colores,
		"today": s.hoy().Format(formatoDeDia)})
}

// --------------------------------------------------------------------------------------------------- cuentas --

func (s *Servicio) guardarCuenta(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	id, e := idDe(r)
	if e != nil {
		sobre.Escribir(w, e)
		return
	}
	var p struct {
		Nombre         string `json:"name"`
		Clase          string `json:"kind"`
		SaldoInicial   int64  `json:"openingBalance"`
		Suma           bool   `json:"includeInBalance"`
		Predeterminada bool   `json:"isDefault"`
		Archivada      bool   `json:"archived"`
	}
	if e := leer(w, r, &p); e != nil {
		sobre.Escribir(w, e)
		return
	}
	cuenta := cuentaDe(ctx)
	if err := s.asegurarIniciales(ctx, cuenta); err != nil {
		s.responderError(w, r, "no se pudieron crear las cuentas y categorías iniciales", err)
		return
	}
	err := s.cambiar(ctx, cuenta, func(q *gen.Queries, _ pgx.Tx) error {
		nombre, e := nombreValido(p.Nombre, largoDeCuenta)
		if e != nil {
			return e
		}
		if !slices.Contains(clasesDeCuenta, p.Clase) {
			return invalido("kind", "Escoge qué clase de cuenta es.")
		}
		if p.SaldoInicial < -ValorMaximo || p.SaldoInicial > ValorMaximo {
			return invalido("openingBalance", "El saldo inicial es demasiado grande.")
		}
		if p.Archivada && p.Predeterminada {
			return invalido("archived", "Es la cuenta con la que empiezas a registrar. Escoge otra como predeterminada antes de archivarla.")
		}
		actual, err := q.GetFinAccount(ctx, gen.GetFinAccountParams{AccountID: cuenta, ID: id})
		nueva := errors.Is(err, pgx.ErrNoRows)
		if err != nil && !nueva {
			return err
		}
		ahora := s.ahora()
		archivada := actual.ArchivedAt
		switch {
		case nueva:
			if n, err := q.CountFinAccounts(ctx, cuenta); err != nil {
				return err
			} else if n >= MaximoDeCuentas {
				return tope("Llegaste al máximo de 30 cuentas. Borra una que no uses.")
			}
		case actual.IsDefault && !p.Predeterminada:
			if p.Archivada {
				return invalido("archived", "Es la cuenta con la que empiezas a registrar. Escoge otra como predeterminada antes de archivarla.")
			}
			return invalido("isDefault", "Siempre hay una predeterminada. Márcala en la otra cuenta y ésta deja de serlo.")
		}
		switch {
		case !p.Archivada:
			archivada = nil
		case archivada == nil:
			if !nueva {
				uso, err := q.FinAccountUse(ctx, gen.FinAccountUseParams{AccountID: cuenta, ID: id})
				if err != nil {
					return err
				}
				if uso.HasActiveRecurrences {
					return enUso("Un movimiento que se repite usa esta cuenta. Cámbialo o páusalo antes de archivarla.")
				}
			}
			archivada = &ahora
		}
		if p.Predeterminada {
			if err := q.ClearDefaultFinAccount(ctx, gen.ClearDefaultFinAccountParams{AccountID: cuenta, ExceptID: id, At: ahora}); err != nil {
				return err
			}
		}
		return q.UpsertFinAccount(ctx, gen.UpsertFinAccountParams{AccountID: cuenta, ID: id, Name: nombre, Kind: p.Clase, OpeningBalance: p.SaldoInicial,
			IncludeInBalance: p.Suma, IsDefault: p.Predeterminada, ArchivedAt: archivada, At: ahora})
	})
	s.confirmar(w, r, "no se pudo guardar la cuenta", err)
}

func (s *Servicio) quitarCuenta(w http.ResponseWriter, r *http.Request) {
	s.quitar(w, r, "no se pudo quitar la cuenta", func(ctx context.Context, q *gen.Queries, cuenta, id uuid.UUID) (int64, error) {
		a, err := q.GetFinAccount(ctx, gen.GetFinAccountParams{AccountID: cuenta, ID: id})
		if err != nil {
			return 0, err
		}
		if a.IsDefault {
			return 0, enUso("Es la cuenta con la que empiezas a registrar. Escoge otra como predeterminada antes de borrarla.")
		}
		uso, err := q.FinAccountUse(ctx, gen.FinAccountUseParams{AccountID: cuenta, ID: id})
		if err != nil {
			return 0, err
		}
		if uso.HasEntries || uso.HasRecurrences {
			return 0, enUso("Esta cuenta tiene movimientos. Archívala: deja de salir al registrar y lo anotado se conserva.")
		}
		return q.DeleteFinAccount(ctx, gen.DeleteFinAccountParams{AccountID: cuenta, ID: id})
	})
}

// ------------------------------------------------------------------------------------------------ categorías --

func (s *Servicio) guardarCategoria(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	id, e := idDe(r)
	if e != nil {
		sobre.Escribir(w, e)
		return
	}
	var p struct {
		Clase     string `json:"kind"`
		Nombre    string `json:"name"`
		Icono     string `json:"icon"`
		Color     string `json:"color"`
		Archivada bool   `json:"archived"`
	}
	if e := leer(w, r, &p); e != nil {
		sobre.Escribir(w, e)
		return
	}
	cuenta := cuentaDe(ctx)
	if err := s.asegurarIniciales(ctx, cuenta); err != nil {
		s.responderError(w, r, "no se pudieron crear las cuentas y categorías iniciales", err)
		return
	}
	err := s.cambiar(ctx, cuenta, func(q *gen.Queries, _ pgx.Tx) error {
		nombre, e := nombreValido(p.Nombre, largoDeCategoria)
		if e != nil {
			return e
		}
		if p.Clase != Ingreso && p.Clase != Gasto {
			return invalido("kind", "Escoge si es de ingresos o de gastos.")
		}
		if !esIcono(p.Icono) {
			return invalido("icon", "Escoge un ícono de la lista.")
		}
		if !esColor(p.Color) {
			return invalido("color", "Escoge un color de la lista.")
		}
		actual, err := q.GetFinCategory(ctx, gen.GetFinCategoryParams{AccountID: cuenta, ID: id})
		nueva := errors.Is(err, pgx.ErrNoRows)
		if err != nil && !nueva {
			return err
		}
		if nueva {
			if n, err := q.CountFinCategories(ctx, cuenta); err != nil {
				return err
			} else if n >= MaximoDeCategorias {
				return tope("Llegaste al máximo de 100 categorías. Borra una que no uses.")
			}
		} else if actual.Kind != p.Clase {
			return invalido("kind", "Una categoría no cambia entre ingresos y gastos. Crea otra.")
		}
		ahora := s.ahora()
		archivada := actual.ArchivedAt
		switch {
		case !p.Archivada:
			archivada = nil
		case archivada == nil:
			if !nueva {
				uso, err := q.FinCategoryUse(ctx, gen.FinCategoryUseParams{AccountID: cuenta, ID: &id})
				if err != nil {
					return err
				}
				if uso.HasActiveRecurrences {
					return enUso("Un movimiento que se repite usa esta categoría. Cámbialo o páusalo antes de archivarla.")
				}
			}
			archivada = &ahora
		}
		return q.UpsertFinCategory(ctx, gen.UpsertFinCategoryParams{AccountID: cuenta, ID: id, Kind: p.Clase, Name: nombre, Icon: p.Icono, Color: p.Color,
			ArchivedAt: archivada, At: ahora})
	})
	s.confirmar(w, r, "no se pudo guardar la categoría", err)
}

func (s *Servicio) quitarCategoria(w http.ResponseWriter, r *http.Request) {
	s.quitar(w, r, "no se pudo quitar la categoría", func(ctx context.Context, q *gen.Queries, cuenta, id uuid.UUID) (int64, error) {
		uso, err := q.FinCategoryUse(ctx, gen.FinCategoryUseParams{AccountID: cuenta, ID: &id})
		if err != nil {
			return 0, err
		}
		if uso.HasEntries || uso.HasBudgets || uso.HasRecurrences {
			return 0, enUso("Esta categoría tiene movimientos o un presupuesto. Archívala: deja de salir al registrar y lo anotado se conserva.")
		}
		return q.DeleteFinCategory(ctx, gen.DeleteFinCategoryParams{AccountID: cuenta, ID: id})
	})
}

// confirmar responde un cambio sin cuerpo.
func (s *Servicio) confirmar(w http.ResponseWriter, r *http.Request, que string, err error) {
	if err != nil {
		s.responderError(w, r, que, err)
		return
	}
	w.WriteHeader(http.StatusNoContent)
}

// quitar borra algo de la persona. Lo que ya no está responde igual: repetir por mala señal no es un error.
func (s *Servicio) quitar(w http.ResponseWriter, r *http.Request, que string, fn func(ctx context.Context, q *gen.Queries, cuenta, id uuid.UUID) (int64, error)) {
	ctx := r.Context()
	id, e := idDe(r)
	if e != nil {
		sobre.Escribir(w, e)
		return
	}
	cuenta := cuentaDe(ctx)
	err := s.cambiar(ctx, cuenta, func(q *gen.Queries, _ pgx.Tx) error {
		_, err := fn(ctx, q, cuenta, id)
		if errors.Is(err, pgx.ErrNoRows) {
			return nil
		}
		return err
	})
	s.confirmar(w, r, que, err)
}
