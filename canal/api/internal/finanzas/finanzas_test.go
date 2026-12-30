package finanzas

import (
	"archive/zip"
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/http"
	"net/http/httptest"
	"slices"
	"strings"
	"sync"
	"testing"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"
	"github.com/riverqueue/river"
	"github.com/riverqueue/river/rivertype"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/avisos"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/contexto"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/dbtest"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
)

// Mis finanzas contra PostgreSQL real, por las mismas rutas de la app. Cada subprueba usa su persona; las cifras esperadas van sumadas a mano.

func TestFinanzas(t *testing.T) {
	pool := dbtest.Migrada(t)
	t.Run("lo que trae la primera vez", func(t *testing.T) { primeraVez(t, pool) })
	t.Run("saldos y cifras del período", func(t *testing.T) { cifras(t, pool) })
	t.Run("lo que no se puede guardar", func(t *testing.T) { validaciones(t, pool) })
	t.Run("filtros y páginas", func(t *testing.T) { filtrosYPaginas(t, pool) })
	t.Run("archivar y borrar", func(t *testing.T) { archivarYBorrar(t, pool) })
	t.Run("lo de otra persona no existe", func(t *testing.T) { deOtraPersona(t, pool) })
	t.Run("presupuestos y su aviso", func(t *testing.T) { avisoDePresupuesto(t, pool) })
	t.Run("lo que se repite", func(t *testing.T) { recurrentes(t, pool) })
	t.Run("apagadas", func(t *testing.T) { apagadas(t, pool) })
}

type cola struct {
	mu   sync.Mutex
	jobs []avisos.ArgsEnviarAviso
}

func (c *cola) InsertTx(ctx context.Context, _ pgx.Tx, args river.JobArgs, o *river.InsertOpts) (*rivertype.JobInsertResult, error) {
	return c.Insert(ctx, args, o)
}

func (c *cola) Insert(_ context.Context, args river.JobArgs, _ *river.InsertOpts) (*rivertype.JobInsertResult, error) {
	c.mu.Lock()
	defer c.mu.Unlock()
	c.jobs = append(c.jobs, args.(avisos.ArgsEnviarAviso))
	return &rivertype.JobInsertResult{}, nil
}

type mux struct{ *http.ServeMux }

func (m mux) Manejar(patron string, h http.Handler) { m.Handle(patron, h) }

type persona struct {
	t         *testing.T
	s         *Servicio
	h         http.Handler
	q         *gen.Queries
	id        uuid.UUID
	cola      *cola
	ahora     time.Time
	encendida bool
	catalogo  struct {
		Accounts   []Cuenta    `json:"accounts"`
		Categories []Categoria `json:"categories"`
		Today      string      `json:"today"`
	}
}

func nueva(t *testing.T, pool *pgxpool.Pool) *persona {
	t.Helper()
	// Martes 22 de diciembre de 2026, 10 a. m. en Colombia.
	p := &persona{t: t, q: gen.New(pool), id: uuid.Must(uuid.NewV7()), cola: &cola{}, ahora: time.Date(2026, 12, 22, 15, 0, 0, 0, time.UTC), encendida: true}
	correo := p.id.String() + "@correo.test"
	if err := p.q.InsertAccount(context.Background(), gen.InsertAccountParams{ID: p.id, FirstNames: "Ana", Email: &correo, LoginEmail: &correo,
		PasswordHash: strings.Repeat("x", 60), ActivatedAt: p.ahora}); err != nil {
		t.Fatal(err)
	}
	p.s = Nuevo(Opciones{Pool: pool, Encolador: p.cola, Encendida: func(context.Context) (bool, error) { return p.encendida, nil },
		Logger: dbtest.Silencioso(), Publico: "https://ejemplo.test", Ahora: func() time.Time { return p.ahora }})
	conCuenta := func(h http.Handler) http.Handler {
		return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
			h.ServeHTTP(w, r.WithContext(contexto.ConCuenta(r.Context(), p.id)))
		})
	}
	m := mux{http.NewServeMux()}
	p.s.Registrar(m, conCuenta, conCuenta)
	p.h = m
	p.leerCatalogo()
	return p
}

func (p *persona) pedir(metodo, ruta string, cuerpo, respuesta any) (int, string) {
	p.t.Helper()
	var b []byte
	if cuerpo != nil {
		b, _ = json.Marshal(cuerpo)
	}
	r := httptest.NewRequest(metodo, "/api/v1/finances/"+ruta, bytes.NewReader(b))
	r.Header.Set("Content-Type", "application/json")
	w := httptest.NewRecorder()
	p.h.ServeHTTP(w, r)
	if w.Code >= 400 {
		var e struct {
			Code string            `json:"code"`
			Data map[string]string `json:"data"`
		}
		_ = json.Unmarshal(w.Body.Bytes(), &e)
		return w.Code, strings.TrimPrefix(e.Code, "Canal.") + ":" + e.Data["campo"]
	}
	if respuesta != nil {
		if err := json.Unmarshal(w.Body.Bytes(), respuesta); err != nil {
			p.t.Fatalf("%s %s: %v", metodo, ruta, err)
		}
	}
	return w.Code, w.Body.String()
}

func (p *persona) bien(metodo, ruta string, cuerpo, respuesta any) {
	p.t.Helper()
	if n, s := p.pedir(metodo, ruta, cuerpo, respuesta); n >= 300 {
		p.t.Fatalf("%s %s: %d %s", metodo, ruta, n, s)
	}
}

func (p *persona) leerCatalogo() {
	p.t.Helper()
	p.bien("GET", "catalog", nil, &p.catalogo)
}

func (p *persona) categoria(nombre string) uuid.UUID {
	p.t.Helper()
	for _, c := range p.catalogo.Categories {
		if c.Nombre == nombre {
			return c.ID
		}
	}
	p.t.Fatalf("no hay categoría %s", nombre)
	return uuid.Nil
}

func (p *persona) cuenta(nombre string) Cuenta {
	p.t.Helper()
	p.leerCatalogo()
	for _, c := range p.catalogo.Accounts {
		if c.Nombre == nombre {
			return c
		}
	}
	p.t.Fatalf("no hay cuenta %s", nombre)
	return Cuenta{}
}

type cuerpo map[string]any

func (c cuerpo) con(k string, v any) cuerpo {
	r := cuerpo{}
	for a, b := range c {
		r[a] = b
	}
	r[k] = v
	return r
}

func (p *persona) crearCuenta(nombre string, inicial int64, suma bool) uuid.UUID {
	p.t.Helper()
	id := uuid.New()
	p.bien("PUT", "accounts/"+id.String(), cuerpo{"name": nombre, "kind": "bank", "openingBalance": inicial, "includeInBalance": suma}, nil)
	return id
}

// movimiento de una clase; en un traslado, a es la cuenta de destino y en los demás la categoría.
func (p *persona) movimiento(clase string, valor int64, fecha string, cuenta, a uuid.UUID) cuerpo {
	c := cuerpo{"kind": clase, "amount": valor, "date": fecha, "accountId": cuenta, "note": ""}
	if clase == Traslado {
		return c.con("toAccountId", a)
	}
	return c.con("categoryId", a)
}

func (p *persona) guardar(c cuerpo) (uuid.UUID, []Alerta) {
	p.t.Helper()
	id := uuid.New()
	var r struct {
		BudgetAlerts []Alerta `json:"budgetAlerts"`
	}
	p.bien("PUT", "entries/"+id.String(), c, &r)
	return id, r.BudgetAlerts
}

func primeraVez(t *testing.T, pool *pgxpool.Pool) {
	p := nueva(t, pool)
	p.leerCatalogo()
	if len(p.catalogo.Accounts) != 1 || !p.catalogo.Accounts[0].Predeterminada || p.catalogo.Accounts[0].Nombre != "Efectivo" {
		t.Errorf("empieza con efectivo: %+v", p.catalogo.Accounts)
	}
	if len(p.catalogo.Categories) != len(categoriasIniciales) || p.catalogo.Today != "2026-12-22" {
		t.Errorf("categorías: %d; hoy: %s", len(p.catalogo.Categories), p.catalogo.Today)
	}
	var r Resumen
	p.bien("GET", "summary?from=2026-12-01&to=2026-12-31", nil, &r)
	if r.Ingresos != 0 || r.Gastos != 0 || r.Partes == nil || r.Recientes == nil || r.Presupuestos == nil {
		t.Errorf("vacío, no nulo: %+v", r)
	}
	// Borradas todas las categorías, no vuelven solas.
	for _, c := range p.catalogo.Categories {
		p.bien("DELETE", "categories/"+c.ID.String(), nil, nil)
	}
	p.leerCatalogo()
	if len(p.catalogo.Categories) != 0 {
		t.Errorf("lo que la persona borra no reaparece: %d", len(p.catalogo.Categories))
	}
}

func cifras(t *testing.T, pool *pgxpool.Pool) {
	p := nueva(t, pool)
	efectivo, mercado, salud, salario := p.cuenta("Efectivo").ID, p.categoria("Mercado"), p.categoria("Salud"), p.categoria("Salario")
	banco, ajena := p.crearCuenta("Banco", 500_000, true), p.crearCuenta("Del negocio", 0, false)

	p.guardar(p.movimiento(Ingreso, 2_000_000, "2026-12-01", banco, salario))
	gasto, _ := p.guardar(p.movimiento(Gasto, 120_000, "2026-12-05", efectivo, mercado))
	p.guardar(p.movimiento(Gasto, 80_000, "2026-12-31", banco, mercado).con("date", "2026-12-22"))
	p.guardar(p.movimiento(Gasto, 50_000, "2026-11-30", efectivo, salud))     // otro mes
	p.guardar(p.movimiento(Traslado, 300_000, "2026-12-10", banco, efectivo)) // no es gasto ni ingreso
	p.guardar(p.movimiento(Gasto, 999_000, "2026-12-11", ajena, salud))       // en una cuenta que no suma

	var r Resumen
	p.bien("GET", "summary?from=2026-12-01&to=2026-12-31", nil, &r)
	if r.Ingresos != 2_000_000 || r.Gastos != 200_000 || r.Balance != 1_800_000 {
		t.Errorf("diciembre: %+v", r)
	}
	if len(r.Partes) != 2 || r.Partes[1].Categoria != mercado || r.Partes[1].Total != 200_000 || r.Partes[1].Cantidad != 2 {
		t.Errorf("por categoría: %+v", r.Partes)
	}
	// Efectivo: −120.000 − 50.000 + 300.000 = 130.000. Banco: 500.000 + 2.000.000 − 80.000 − 300.000 = 2.120.000.
	if e, b, n := p.cuenta("Efectivo").Saldo, p.cuenta("Banco").Saldo, p.cuenta("Del negocio").Saldo; e != 130_000 || b != 2_120_000 || n != -999_000 {
		t.Errorf("saldos: %d, %d, %d", e, b, n)
	}
	if r.EnCuentas != 2_250_000 {
		t.Errorf("en cuentas: %d", r.EnCuentas)
	}
	if len(r.Recientes) != 5 || r.Recientes[0].Fecha != "2026-12-22" {
		t.Errorf("recientes de diciembre: %+v", r.Recientes)
	}
	for _, m := range r.Recientes {
		if m.Suma != (m.Clase != Traslado && m.Cuenta != ajena) {
			t.Errorf("qué suma: %+v", m)
		}
	}
	p.bien("GET", "summary", nil, &r)
	if r.Gastos != 250_000 {
		t.Errorf("de siempre: %d", r.Gastos)
	}

	// Corregir y repetir el mismo pedido (mala señal) no duplican.
	corregido := p.movimiento(Gasto, 100_000, "2026-12-05", efectivo, salud)
	for range 2 {
		p.bien("PUT", "entries/"+gasto.String(), corregido, nil)
	}
	for range 2 {
		if n, _ := p.pedir("DELETE", "entries/"+uuid.NewString(), nil, nil); n != 204 {
			t.Errorf("borrar lo que ya no está: %d", n)
		}
	}
	p.bien("GET", "summary?from=2026-12-01&to=2026-12-31", nil, &r)
	if r.Gastos != 180_000 || p.cuenta("Efectivo").Saldo != 150_000 {
		t.Errorf("corregido: %d y %d", r.Gastos, p.cuenta("Efectivo").Saldo)
	}
}

func validaciones(t *testing.T, pool *pgxpool.Pool) {
	p := nueva(t, pool)
	efectivo, mercado, salario := p.cuenta("Efectivo").ID, p.categoria("Mercado"), p.categoria("Salario")
	bueno := p.movimiento(Gasto, 1000, "2026-12-22", efectivo, mercado)
	for _, c := range []struct {
		nombre string
		cuerpo cuerpo
		campo  string
	}{
		{"clase", bueno.con("kind", "otro"), "kind"},
		{"valor cero", bueno.con("amount", 0), "amount"},
		{"valor negativo", bueno.con("amount", -5), "amount"},
		{"valor enorme", bueno.con("amount", int64(ValorMaximo)+1), "amount"},
		{"cuenta que no existe", bueno.con("accountId", uuid.New()), "accountId"},
		{"sin categoría", bueno.con("categoryId", nil), "categoryId"},
		{"categoría de la otra clase", bueno.con("categoryId", salario), "categoryId"},
		{"mañana", bueno.con("date", "2026-12-23"), "date"},
		{"fecha imposible", bueno.con("date", "2026-02-30"), "date"},
		{"del siglo pasado", bueno.con("date", "1999-12-31"), "date"},
		{"nota larga", bueno.con("note", strings.Repeat("ñ", 201)), "note"},
		{"traslado a la misma", p.movimiento(Traslado, 1000, "2026-12-22", efectivo, efectivo), "toAccountId"},
	} {
		if n, s := p.pedir("PUT", "entries/"+uuid.NewString(), c.cuerpo, nil); n != 422 || s != "Finanzas.Invalido:"+c.campo {
			t.Errorf("%s: %d %s", c.nombre, n, s)
		}
	}
	if n, _ := p.pedir("PUT", "entries/"+uuid.NewString(), bueno.con("amount", 10.5), nil); n != 400 {
		t.Errorf("con centavos: %d", n)
	}
	if n, _ := p.pedir("PUT", "entries/no-es-uuid", bueno, nil); n != 404 {
		t.Errorf("identificador mal escrito: %d", n)
	}
	for _, ruta := range []string{"entries?from=ayer", "entries?from=2026-12-02&to=2026-12-01", "entries?kind=x", "entries?account=x", "summary?to=x"} {
		if n, _ := p.pedir("GET", ruta, nil, nil); n != 422 {
			t.Errorf("%s: %d", ruta, n)
		}
	}
	if n, _ := p.pedir("GET", "entries?cursor=x", nil, nil); n != 400 {
		t.Errorf("cursor: %d", n)
	}
	// 200 letras con tilde caben, y los espacios se limpian.
	id, _ := p.guardar(bueno.con("note", "  "+strings.Repeat("ñ", 200)+"\n"))
	if f, err := p.q.GetFinEntry(context.Background(), gen.GetFinEntryParams{AccountID: p.id, ID: id}); err != nil || f.Note != strings.Repeat("ñ", 200) {
		t.Errorf("nota: %q %v", f.Note, err)
	}
}

func filtrosYPaginas(t *testing.T, pool *pgxpool.Pool) {
	p := nueva(t, pool)
	efectivo, mercado, salud := p.cuenta("Efectivo").ID, p.categoria("Mercado"), p.categoria("Salud")
	banco := p.crearCuenta("Banco", 0, true)
	for i := range 120 { // muchos el mismo día y con el mismo instante: el orden no puede repetir ni saltarse ninguno
		p.guardar(p.movimiento(Gasto, int64(i+1), fmt.Sprintf("2026-12-%02d", 20+i/50), efectivo, mercado))
	}
	p.guardar(p.movimiento(Gasto, 7, "2026-12-01", banco, salud).con("note", "Droguería 100%"))
	p.guardar(p.movimiento(Traslado, 9, "2026-12-01", efectivo, banco))

	type pagina struct {
		Entries []Movimiento `json:"entries"`
		Cursor  string       `json:"cursor"`
	}
	vistos, cursor, paginas := map[uuid.UUID]bool{}, "", 0
	for {
		var r pagina
		p.bien("GET", "entries?cursor="+cursor, nil, &r)
		paginas++
		for i, m := range r.Entries {
			if vistos[m.ID] {
				t.Fatalf("repetido en la página %d", paginas)
			}
			if i > 0 && m.Fecha > r.Entries[i-1].Fecha {
				t.Fatal("de la más nueva a la más vieja")
			}
			vistos[m.ID] = true
		}
		if cursor = r.Cursor; cursor == "" {
			break
		}
	}
	if len(vistos) != 122 || paginas != 3 {
		t.Errorf("%d movimientos en %d páginas", len(vistos), paginas)
	}
	for ruta, esperados := range map[string]int{
		"entries?account=" + banco.String():           2, // el gasto y el traslado que llegó
		"entries?category=" + salud.String():          1,
		"entries?kind=transfer":                       1,
		"entries?q=droguer":                           1,
		"entries?q=100%25":                            1, // el % se busca, no comodín
		"entries?q=salud":                             1, // por el nombre de la categoría
		"entries?q=_":                                 0,
		"entries?from=2026-12-01&to=2026-12-01":       2,
		"entries?from=2026-12-01&to=2026-12-01&q=dro": 1,
	} {
		var r pagina
		p.bien("GET", ruta, nil, &r)
		if len(r.Entries) != esperados {
			t.Errorf("%s: %d, se esperaban %d", ruta, len(r.Entries), esperados)
		}
	}
}

func archivarYBorrar(t *testing.T, pool *pgxpool.Pool) {
	p := nueva(t, pool)
	efectivo, mercado := p.cuenta("Efectivo").ID, p.categoria("Mercado")
	banco := p.crearCuenta("Banco", 0, true)
	gasto, _ := p.guardar(p.movimiento(Gasto, 5000, "2026-12-20", banco, mercado))

	comoBanco := cuerpo{"name": "Banco", "kind": "bank", "openingBalance": 0, "includeInBalance": true}
	if n, s := p.pedir("DELETE", "accounts/"+banco.String(), nil, nil); n != 409 || s != "Finanzas.EnUso:" {
		t.Errorf("con movimientos no se borra: %d %s", n, s)
	}
	if n, s := p.pedir("DELETE", "accounts/"+efectivo.String(), nil, nil); n != 409 {
		t.Errorf("la predeterminada tampoco: %d %s", n, s)
	}
	if n, s := p.pedir("DELETE", "categories/"+mercado.String(), nil, nil); n != 409 || s != "Finanzas.EnUso:" {
		t.Errorf("la categoría con movimientos: %d %s", n, s)
	}
	p.bien("PUT", "accounts/"+banco.String(), comoBanco.con("archived", true), nil)
	if n, s := p.pedir("PUT", "entries/"+uuid.NewString(), p.movimiento(Gasto, 1, "2026-12-20", banco, mercado), nil); n != 422 || s != "Finanzas.Invalido:accountId" {
		t.Errorf("en una archivada no se registra: %d %s", n, s)
	}
	p.bien("PUT", "entries/"+gasto.String(), p.movimiento(Gasto, 6000, "2026-12-20", banco, mercado), nil) // lo que ya estaba se corrige
	var r Resumen
	p.bien("GET", "summary?from=2026-12-01&to=2026-12-31", nil, &r)
	if r.Gastos != 6000 || r.EnCuentas != 0 {
		t.Errorf("lo anotado se conserva y la archivada no suma en cuentas: %+v", r)
	}

	// Siempre hay una predeterminada, y sólo una.
	comoEfectivo := cuerpo{"name": "Efectivo", "kind": "cash", "openingBalance": 0, "includeInBalance": true}
	if n, s := p.pedir("PUT", "accounts/"+efectivo.String(), comoEfectivo, nil); n != 422 || s != "Finanzas.Invalido:isDefault" {
		t.Errorf("quitarla sin poner otra: %d %s", n, s)
	}
	if n, s := p.pedir("PUT", "accounts/"+efectivo.String(), comoEfectivo.con("isDefault", true).con("archived", true), nil); n != 422 || s != "Finanzas.Invalido:archived" {
		t.Errorf("archivar la predeterminada: %d %s", n, s)
	}
	p.bien("PUT", "accounts/"+banco.String(), comoBanco.con("isDefault", true), nil)
	if p.cuenta("Efectivo").Predeterminada || !p.cuenta("Banco").Predeterminada {
		t.Error("al marcar otra, la primera deja de serlo")
	}
	p.bien("DELETE", "accounts/"+efectivo.String(), nil, nil)

	comoMercado := cuerpo{"kind": Gasto, "name": "Mercado", "icon": "cart", "color": "green"}
	if n, s := p.pedir("PUT", "categories/"+mercado.String(), comoMercado.con("kind", Ingreso), nil); n != 422 || s != "Finanzas.Invalido:kind" {
		t.Errorf("una de gastos no pasa a ingresos: %d %s", n, s)
	}
	for campo, malo := range map[string]string{"icon": "calavera", "color": "#ff0000", "name": " "} {
		if n, s := p.pedir("PUT", "categories/"+uuid.NewString(), comoMercado.con(campo, malo), nil); n != 422 || s != "Finanzas.Invalido:"+campo {
			t.Errorf("%s: %d %s", campo, n, s)
		}
	}
}

func deOtraPersona(t *testing.T, pool *pgxpool.Pool) {
	ana, beto := nueva(t, pool), nueva(t, pool)
	suyo, _ := ana.guardar(ana.movimiento(Gasto, 1234, "2026-12-20", ana.cuenta("Efectivo").ID, ana.categoria("Mercado")))
	if n, s := beto.pedir("PUT", "entries/"+uuid.NewString(), beto.movimiento(Gasto, 1, "2026-12-20", ana.cuenta("Efectivo").ID, beto.categoria("Mercado")), nil); s != "Finanzas.Invalido:accountId" {
		t.Errorf("con la cuenta de otra: %d %s", n, s)
	}
	if n, s := beto.pedir("PUT", "entries/"+uuid.NewString(), beto.movimiento(Gasto, 1, "2026-12-20", beto.cuenta("Efectivo").ID, ana.categoria("Mercado")), nil); s != "Finanzas.Invalido:categoryId" {
		t.Errorf("con la categoría de otra: %d %s", n, s)
	}
	// El mismo id en otra persona es otra cosa: ni choca ni avisa que existe, y borrarlo no toca el de Ana.
	beto.bien("PUT", "entries/"+suyo.String(), beto.movimiento(Gasto, 1, "2026-12-20", beto.cuenta("Efectivo").ID, beto.categoria("Mercado")), nil)
	beto.bien("DELETE", "entries/"+suyo.String(), nil, nil)
	var r Resumen
	ana.bien("GET", "summary", nil, &r)
	if r.Gastos != 1234 {
		t.Errorf("lo de Ana sigue igual: %d", r.Gastos)
	}
}

func avisoDePresupuesto(t *testing.T, pool *pgxpool.Pool) {
	p := nueva(t, pool)
	efectivo, mercado, salud := p.cuenta("Efectivo").ID, p.categoria("Mercado"), p.categoria("Salud")
	delMercado, total := uuid.New(), uuid.New()
	comoMercado := cuerpo{"categoryId": mercado, "period": Mensual, "amount": 100_000, "alertPercent": 80}
	p.bien("PUT", "budgets/"+delMercado.String(), comoMercado, nil)
	p.bien("PUT", "budgets/"+total.String(), cuerpo{"categoryId": nil, "period": Mensual, "amount": 1_000_000, "alertPercent": 100}, nil)
	for campo, malo := range map[string]any{"period": "daily", "amount": 0, "alertPercent": 101, "categoryId": p.categoria("Salario")} {
		if n, s := p.pedir("PUT", "budgets/"+uuid.NewString(), comoMercado.con("period", Semanal).con(campo, malo), nil); n != 422 || s != "Finanzas.Invalido:"+campo {
			t.Errorf("%s: %d %s", campo, n, s)
		}
	}
	if n, s := p.pedir("PUT", "budgets/"+uuid.NewString(), comoMercado, nil); n != 422 || s != "Finanzas.Invalido:categoryId" {
		t.Errorf("repetido: %d %s", n, s)
	}

	if _, a := p.guardar(p.movimiento(Gasto, 79_999, "2026-12-03", efectivo, mercado)); len(a) != 0 {
		t.Errorf("79,999 %% todavía no avisa: %+v", a)
	}
	if _, a := p.guardar(p.movimiento(Gasto, 90_000, "2026-11-30", efectivo, mercado)); len(a) != 0 {
		t.Errorf("lo de noviembre no es de este presupuesto: %+v", a)
	}
	if _, a := p.guardar(p.movimiento(Gasto, 1, "2026-12-03", efectivo, mercado)); len(a) != 1 || a[0].Presupuesto != delMercado || a[0].Porcentaje != 80 {
		t.Errorf("al 80 %% justo: %+v", a)
	}
	if _, a := p.guardar(p.movimiento(Gasto, 50_000, "2026-12-04", efectivo, mercado)); len(a) != 0 {
		t.Errorf("una vez por período: %+v", a)
	}
	if _, a := p.guardar(p.movimiento(Gasto, 870_000, "2026-12-04", efectivo, salud)); len(a) != 1 || a[0].Presupuesto != total {
		t.Errorf("el total suma todas las categorías: %+v", a)
	}
	if len(p.cola.jobs) != 2 {
		t.Fatalf("avisos: %+v", p.cola.jobs)
	}
	for _, j := range p.cola.jobs {
		if j.Cuenta != p.id || j.Clase != avisos.Presupuesto || strings.Contains(j.Cuerpo, "Mercado") || strings.Contains(j.Cuerpo, "100") && !strings.Contains(j.Cuerpo, "100 %") {
			t.Errorf("el aviso se ve con el teléfono bloqueado: %+v", j)
		}
	}
	var r struct {
		Budgets []Presupuesto `json:"budgets"`
	}
	p.bien("GET", "budgets", nil, &r)
	if len(r.Budgets) != 2 || r.Budgets[0].Categoria != nil || r.Budgets[0].Gastado != 1_000_000 || r.Budgets[1].Gastado != 130_000 ||
		r.Budgets[1].Desde != "2026-12-01" || r.Budgets[1].Hasta != "2026-12-31" {
		t.Errorf("presupuestos: %+v", r.Budgets)
	}
	// Enero empieza de cero.
	p.ahora = time.Date(2027, 1, 5, 15, 0, 0, 0, time.UTC)
	p.bien("GET", "budgets", nil, &r)
	if r.Budgets[1].Gastado != 0 || r.Budgets[1].Desde != "2027-01-01" {
		t.Errorf("en enero: %+v", r.Budgets[1])
	}
	if _, a := p.guardar(p.movimiento(Gasto, 85_000, "2027-01-05", efectivo, mercado)); len(a) != 1 {
		t.Errorf("y vuelve a avisar: %+v", a)
	}
}

func recurrentes(t *testing.T, pool *pgxpool.Pool) {
	ctx := context.Background()
	p := nueva(t, pool)
	efectivo, mercado, salario := p.cuenta("Efectivo").ID, p.categoria("Mercado"), p.categoria("Salario")
	leer := func(id uuid.UUID) Recurrente {
		t.Helper()
		var r struct {
			Recurrences []Recurrente `json:"recurrences"`
		}
		p.bien("GET", "recurrences", nil, &r)
		for _, x := range r.Recurrences {
			if x.ID == id {
				return x
			}
		}
		t.Fatalf("no está el recurrente %s", id)
		return Recurrente{}
	}
	registrados := func(id uuid.UUID) (fechas []string) {
		t.Helper()
		var r struct {
			Entries []Movimiento `json:"entries"`
		}
		p.bien("GET", "entries", nil, &r)
		for _, m := range r.Entries {
			if m.Recurrente != nil && *m.Recurrente == id {
				fechas = append([]string{m.Fecha}, fechas...)
			}
		}
		return fechas
	}
	correr := func() {
		t.Helper()
		if err := p.s.RegistrarRecurrentes(ctx); err != nil {
			t.Fatal(err)
		}
	}
	bueno := cuerpo{"kind": Gasto, "amount": 1000, "accountId": efectivo, "categoryId": mercado, "note": "Gimnasio", "frequency": CadaMes, "mode": Automatico,
		"startsOn": "2026-12-22", "endsOn": nil, "isActive": true}
	for campo, malo := range map[string]any{"frequency": "a veces", "mode": "x", "startsOn": "2026-12-21", "endsOn": "2026-12-01", "amount": 0} {
		if n, s := p.pedir("PUT", "recurrences/"+uuid.NewString(), bueno.con(campo, malo), nil); n != 422 || s != "Finanzas.Invalido:"+campo {
			t.Errorf("%s: %d %s", campo, n, s)
		}
	}

	// El que empieza hoy se registra al guardarlo; el del 31, cuando llega.
	gimnasio, fin, avisar := uuid.New(), uuid.New(), uuid.New()
	p.bien("PUT", "recurrences/"+gimnasio.String(), bueno, nil)
	if f := registrados(gimnasio); fmt.Sprint(f) != "[2026-12-22]" || *leer(gimnasio).Proxima != "2027-01-22" {
		t.Errorf("hoy: %v, próxima %v", f, *leer(gimnasio).Proxima)
	}
	p.bien("PUT", "recurrences/"+gimnasio.String(), bueno.con("amount", 1500), nil) // corregirlo no registra otra vez
	p.bien("PUT", "recurrences/"+fin.String(), bueno.con("kind", Ingreso).con("categoryId", salario).con("startsOn", "2026-12-31").con("endsOn", "2027-03-30"), nil)
	p.bien("PUT", "recurrences/"+avisar.String(), bueno.con("mode", Recordar).con("startsOn", "2026-12-25").con("frequency", CadaSemana), nil)
	correr()
	if len(registrados(gimnasio)) != 1 || registrados(fin) != nil || len(p.cola.jobs) != 0 {
		t.Error("nada antes de tiempo")
	}

	// El servicio estuvo detenido hasta el 2 de abril de 2027: registra lo atrasado y recuerda una sola vez.
	p.ahora = time.Date(2027, 4, 2, 11, 0, 0, 0, time.UTC) // 6 a. m.: todavía no es hora de recordar
	correr()
	if f := fmt.Sprint(registrados(gimnasio)); f != "[2026-12-22 2027-01-22 2027-02-22 2027-03-22]" {
		t.Errorf("gimnasio: %s", f)
	}
	if f := fmt.Sprint(registrados(fin)); f != "[2026-12-31 2027-01-31 2027-02-28]" { // el 31 de marzo pasa de la última fecha
		t.Errorf("fin de mes: %s", f)
	}
	if leer(fin).Proxima != nil {
		t.Errorf("ya pasó la última: %v", *leer(fin).Proxima)
	}
	if len(p.cola.jobs) != 0 {
		t.Errorf("a las 6 a. m. no se molesta a nadie: %+v", p.cola.jobs)
	}
	p.ahora = p.ahora.Add(2 * time.Hour)
	for range 2 {
		correr()
	}
	if len(p.cola.jobs) != 1 || p.cola.jobs[0].Clase != avisos.Recurrente || p.cola.jobs[0].URL != "https://ejemplo.test/finanzas/recurrentes?registrar="+avisar.String()+"&fecha=2027-04-02" {
		t.Errorf("un recordatorio, el de la última fecha: %+v", p.cola.jobs)
	}
	if registrados(avisar) != nil || *leer(avisar).Proxima != "2027-04-09" {
		t.Errorf("recordar no registra; próxima %v", *leer(avisar).Proxima)
	}
	if len(registrados(gimnasio)) != 4 {
		t.Error("correrlo dos veces no repite")
	}

	// En pausa no registra, y al volver no aparece de golpe lo que no se registró.
	p.bien("PUT", "recurrences/"+gimnasio.String(), bueno.con("isActive", false), nil)
	p.ahora = time.Date(2027, 6, 10, 15, 0, 0, 0, time.UTC)
	correr()
	p.bien("PUT", "recurrences/"+gimnasio.String(), bueno, nil)
	if f := registrados(gimnasio); len(f) != 4 || *leer(gimnasio).Proxima != "2027-06-22" {
		t.Errorf("después de la pausa: %v, próxima %s", f, *leer(gimnasio).Proxima)
	}
	// La cuenta que usa uno activo no se archiva ni se borra; quitar el recurrente deja lo registrado.
	if n, s := p.pedir("DELETE", "categories/"+mercado.String(), nil, nil); n != 409 {
		t.Errorf("la categoría de un recurrente: %d %s", n, s)
	}
	p.bien("DELETE", "recurrences/"+gimnasio.String(), nil, nil)
	if len(registrados(gimnasio)) != 4 {
		t.Error("lo registrado se queda")
	}
	// Sin espacio no registra, no pierde la fecha y lo dice.
	lleno := uuid.New()
	p.bien("PUT", "recurrences/"+lleno.String(), bueno.con("startsOn", "2027-06-12"), nil)
	if _, err := pool.Exec(ctx, `INSERT INTO fin_entries (account_id, id, kind, amount, entry_date, fin_account_id, category_id, note, created_at, updated_at)
		SELECT $1, gen_random_uuid(), 'expense', 1, '2027-01-01', $2, $3, 'relleno', now(), now() FROM generate_series(1, $4::int)`, p.id, efectivo, mercado, MaximoDeMovimientos); err != nil {
		t.Fatal(err)
	}
	antes := p.ahora
	p.ahora, p.cola.jobs = p.ahora.AddDate(0, 0, 2), nil
	correr()
	if registrados(lleno) != nil || *leer(lleno).Proxima != "2027-06-12" {
		t.Errorf("sin espacio espera: próxima %v", *leer(lleno).Proxima)
	}
	if !slices.ContainsFunc(p.cola.jobs, func(a avisos.ArgsEnviarAviso) bool {
		return a.Llave == "recurrente-sin-espacio:"+lleno.String()+":2027-06-12"
	}) {
		t.Errorf("sin espacio avisa: %+v", p.cola.jobs)
	}
	// Y al descargar salen todos, aunque no quepan en una lectura.
	_, libro := p.pedir("GET", "export", nil, nil)
	guardados, err := p.q.CountFinEntries(ctx, p.id)
	if n := filasDeLaPrimeraHoja(t, libro); err != nil || guardados <= MaximoDeMovimientos || int64(n) != guardados+1 {
		t.Errorf("filas descargadas: %d de %d y el encabezado (%v)", n, guardados, err)
	}
	if _, err := pool.Exec(ctx, `DELETE FROM fin_entries WHERE account_id = $1 AND note = 'relleno'`, p.id); err != nil {
		t.Fatal(err)
	}
	correr()
	if f := fmt.Sprint(registrados(lleno)); f != "[2027-06-12]" {
		t.Errorf("con espacio se pone al día: %s", f)
	}
	p.bien("DELETE", "recurrences/"+lleno.String(), nil, nil)
	p.ahora = antes
	// De una cuenta que se está eliminando no se registra nada.
	p.bien("PUT", "recurrences/"+avisar.String(), bueno.con("startsOn", "2027-06-11").con("frequency", Diaria), nil)
	if _, err := p.q.SetAccountStatus(ctx, gen.SetAccountStatusParams{ID: p.id, Status: "deleting", FromStatus: "active"}); err != nil {
		t.Fatal(err)
	}
	p.ahora = p.ahora.AddDate(0, 0, 5)
	correr()
	if registrados(avisar) != nil {
		t.Error("una cuenta en eliminación no registra")
	}
}

func filasDeLaPrimeraHoja(t *testing.T, libro string) int {
	t.Helper()
	z, err := zip.NewReader(strings.NewReader(libro), int64(len(libro)))
	if err != nil {
		t.Fatal(err)
	}
	f, err := z.Open("xl/worksheets/sheet1.xml")
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _ = f.Close() }()
	hoja, err := io.ReadAll(f)
	if err != nil {
		t.Fatal(err)
	}
	return bytes.Count(hoja, []byte("<row "))
}

func apagadas(t *testing.T, pool *pgxpool.Pool) {
	p := nueva(t, pool)
	p.guardar(p.movimiento(Gasto, 1, "2026-12-20", p.cuenta("Efectivo").ID, p.categoria("Mercado")))
	p.encendida = false
	if n, s := p.pedir("GET", "catalog", nil, nil); n != 403 || s != "Opcion.NoDisponible:" {
		t.Errorf("apagadas: %d %s", n, s)
	}
	if n, s := p.pedir("GET", "export", nil, nil); n != 200 || !strings.HasPrefix(s, "PK") {
		t.Errorf("lo suyo se lo puede llevar: %d", n)
	}
	p.s.o.Encendida = func(context.Context) (bool, error) { return false, errors.New("sin base") }
	if n, _ := p.pedir("GET", "catalog", nil, nil); n != 500 {
		t.Errorf("un error no es «apagadas»: %d", n)
	}
}
