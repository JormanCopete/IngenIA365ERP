package finanzas

import (
	"net/http"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// ErrApagadas: la plataforma no ofrece «Mis finanzas».
var ErrApagadas = sobre.Nuevo(http.StatusForbidden, "Canal.Opcion.NoDisponible", "«Mis finanzas» no está disponible por ahora.")

// Registrador es el servidor donde se ponen las rutas.
type Registrador interface {
	Manejar(patron string, h http.Handler)
}

// Registrar pone las rutas de /api/v1/finances (contracts/cuenta-y-finanzas.md §C). usar exige la sesión de la persona con los textos de la
// plataforma aceptados; llevar, sólo la sesión: con ella saca lo suyo aunque ya no pueda usarlas.
func (s *Servicio) Registrar(m Registrador, usar, llevar func(http.Handler) http.Handler) {
	ruta := func(patron string, h http.HandlerFunc) { m.Manejar(patron, usar(s.siEstanEncendidas(h))) }

	ruta("GET /api/v1/finances/catalog", s.catalogo)
	ruta("GET /api/v1/finances/summary", s.resumen)
	ruta("GET /api/v1/finances/entries", s.movimientos)
	ruta("PUT /api/v1/finances/entries/{id}", s.guardarMovimiento)
	ruta("DELETE /api/v1/finances/entries/{id}", s.quitarMovimiento)
	ruta("PUT /api/v1/finances/accounts/{id}", s.guardarCuenta)
	ruta("DELETE /api/v1/finances/accounts/{id}", s.quitarCuenta)
	ruta("PUT /api/v1/finances/categories/{id}", s.guardarCategoria)
	ruta("DELETE /api/v1/finances/categories/{id}", s.quitarCategoria)
	ruta("GET /api/v1/finances/budgets", s.presupuestos)
	ruta("PUT /api/v1/finances/budgets/{id}", s.guardarPresupuesto)
	ruta("DELETE /api/v1/finances/budgets/{id}", s.quitarPresupuesto)
	ruta("GET /api/v1/finances/recurrences", s.recurrentes)
	ruta("PUT /api/v1/finances/recurrences/{id}", s.guardarRecurrente)
	ruta("DELETE /api/v1/finances/recurrences/{id}", s.quitarRecurrente)

	m.Manejar("GET /api/v1/finances/export", llevar(http.HandlerFunc(s.exportar)))
}

func (s *Servicio) siEstanEncendidas(h http.HandlerFunc) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		encendidas, err := s.o.Encendida(r.Context())
		if err != nil {
			s.responderError(w, r, "no se pudo saber si las finanzas están encendidas", err)
			return
		}
		if !encendidas {
			sobre.Escribir(w, ErrApagadas)
			return
		}
		h(w, r)
	})
}
