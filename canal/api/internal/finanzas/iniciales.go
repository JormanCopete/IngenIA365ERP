package finanzas

import "slices"

// Límites por persona.
const (
	MaximoDeCuentas      = 30
	MaximoDeCategorias   = 100
	MaximoDePresupuestos = 50
	MaximoDeRecurrentes  = 100
	MaximoDeMovimientos  = 50000

	ValorMaximo = 999_999_999_999

	largoDeCuenta    = 60
	largoDeCategoria = 40
	largoDeNota      = 200
)

// Clases de cuenta.
var clasesDeCuenta = []string{"cash", "bank", "card", "savings", "other"}

// Clases de movimiento.
const (
	Ingreso  = "income"
	Gasto    = "expense"
	Traslado = "transfer"
)

// Iconos y Colores son listas cerradas: la app sabe dibujarlos todos (FR-024). Los colores son nombres; cada tema pone el suyo.
var (
	Iconos = []string{"cart", "restaurant", "coffee", "bus", "fuel", "car", "home", "key", "bulb", "phone", "tools", "health", "school", "shirt",
		"scissors", "dumbbell", "film", "plane", "paw", "baby", "people", "gift", "heart", "shield", "document", "card", "piggy", "briefcase",
		"laptop", "building", "tag", "coins", "wallet", "star", "dots"}
	Colores = []string{"blue", "aqua", "green", "yellow", "orange", "red", "magenta", "violet", "gray"}
)

func esIcono(c string) bool { return slices.Contains(Iconos, c) }
func esColor(c string) bool { return slices.Contains(Colores, c) }

type categoriaInicial struct{ codigo, clase, nombre, icono, color string }

// Con qué empieza una persona. El código no cambia nunca: con él se reconocen al unir dos cuentas.
var categoriasIniciales = []categoriaInicial{
	{"mercado", Gasto, "Mercado", "cart", "green"},
	{"restaurantes", Gasto, "Restaurantes", "restaurant", "orange"},
	{"transporte", Gasto, "Transporte", "bus", "blue"},
	{"vivienda", Gasto, "Vivienda", "home", "violet"},
	{"servicios", Gasto, "Servicios públicos", "bulb", "yellow"},
	{"telefono", Gasto, "Teléfono e internet", "phone", "aqua"},
	{"salud", Gasto, "Salud", "health", "red"},
	{"educacion", Gasto, "Educación", "school", "blue"},
	{"ropa", Gasto, "Ropa", "shirt", "magenta"},
	{"diversion", Gasto, "Diversión", "film", "violet"},
	{"deudas", Gasto, "Créditos y deudas", "card", "red"},
	{"otros-gastos", Gasto, "Otros gastos", "dots", "gray"},
	{"salario", Ingreso, "Salario", "briefcase", "green"},
	{"negocio", Ingreso, "Negocio", "building", "blue"},
	{"arriendos", Ingreso, "Arriendos", "key", "violet"},
	{"rendimientos", Ingreso, "Rendimientos", "coins", "yellow"},
	{"otros-ingresos", Ingreso, "Otros ingresos", "dots", "gray"},
}
