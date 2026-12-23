package entidades

import (
	"context"
	"errors"
	"fmt"
	"strings"
	"testing"
	"time"

	"github.com/google/uuid"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/dbtest"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/erp"
)

type fuenteFija struct {
	cooperativas  []erp.Cooperativa
	err           error
	plataforma    erp.Plataforma
	errPlataforma error
	logo          []byte
	errLogo       error
	bajadas       int
}

func (f *fuenteFija) Plataforma(context.Context) (erp.Plataforma, error) {
	return f.plataforma, f.errPlataforma
}

func (f *fuenteFija) Logo(context.Context, uuid.UUID) ([]byte, error) {
	f.bajadas++
	return f.logo, f.errLogo
}

func (f *fuenteFija) ListarCooperativas(context.Context) ([]erp.Cooperativa, error) {
	return f.cooperativas, f.err
}

func cadena(s string) *string { return &s }

func TestDirectorio(t *testing.T) {
	pool := dbtest.Migrada(t)
	q := gen.New(pool)
	ctx := context.Background()

	a, b := uuid.New(), uuid.New()
	fuente := &fuenteFija{cooperativas: []erp.Cooperativa{
		{TenantPublicID: a, ChannelCode: cadena("CFP"), DisplayName: "Cooperativa A", InactivityMinutes: 5},
		{TenantPublicID: b, ChannelCode: cadena("CAB"), DisplayName: "Cooperativa B", InactivityMinutes: 10, SmsEnabled: true},
		{TenantPublicID: uuid.New(), ChannelCode: nil, DisplayName: "Sin código"},
	}}
	directorio := NuevoDirectorio(q, fuente, dbtest.Silencioso())

	res, err := directorio.Sincronizar(ctx)
	if err != nil {
		t.Fatalf("primera sincronización: %v", err)
	}
	if res.Vigentes != 2 || res.Omitidas != 1 || res.Inhabilitadas != 0 {
		t.Fatalf("resultado inesperado: %+v", res)
	}

	// Repetir no duplica; B deja de estar listada y queda inhabilitada, sin borrarse.
	fuente.cooperativas = fuente.cooperativas[:1]
	res, err = directorio.Sincronizar(ctx)
	if err != nil {
		t.Fatalf("segunda sincronización: %v", err)
	}
	if res.Vigentes != 1 || res.Inhabilitadas != 1 {
		t.Fatalf("resultado inesperado: %+v", res)
	}
	filas, err := q.ListTenants(ctx)
	if err != nil {
		t.Fatalf("listar: %v", err)
	}
	if len(filas) != 2 {
		t.Fatalf("se esperaban 2 filas (ninguna borrada), hay %d", len(filas))
	}
	for _, f := range filas {
		if f.TenantPublicID == b && f.IsEnabled {
			t.Fatalf("B debía quedar inhabilitada")
		}
		if f.TenantPublicID == a && !f.IsEnabled {
			t.Fatalf("A debía seguir habilitada")
		}
	}

	// Una caída del ERP no apaga a nadie.
	fuente.err = errors.New("ERP caído")
	if _, err := directorio.Sincronizar(ctx); err == nil {
		t.Fatalf("se esperaba el error del ERP")
	}
	vigente, err := q.GetTenantByPublicID(ctx, a)
	if err != nil || !vigente.IsEnabled {
		t.Fatalf("A no debía apagarse por una caída del ERP: %v %+v", err, vigente)
	}
}

// Feature 039 (M1): las opciones de cada entidad, las zonas de la plataforma y el logotipo llegan con el directorio, y lo que falla al
// traerlos no detiene lo demás.
func TestDirectorioConOpciones(t *testing.T) {
	pool := dbtest.Migrada(t)
	q := gen.New(pool)
	ctx := context.Background()
	png := append([]byte("\x89PNG\r\n\x1a\n"), make([]byte, 64)...)
	a, b, c := uuid.New(), uuid.New(), uuid.New()
	version := uuid.New()
	fuente := &fuenteFija{logo: png, plataforma: erp.Plataforma{Public: []erp.Opcion{{Code: "c-1", Kind: "Link", Name: "Blog", Icon: "news", URL: cadena("https://ejemplo.com")}}},
		cooperativas: []erp.Cooperativa{
			{TenantPublicID: a, ChannelCode: cadena("OPA"), DisplayName: "ERP anterior", InactivityMinutes: 5},
			{TenantPublicID: b, ChannelCode: cadena("OPB"), DisplayName: "Todo apagado", InactivityMinutes: 5, Options: []erp.Opcion{}},
			{TenantPublicID: c, ChannelCode: cadena("OPC"), DisplayName: "Con lista", InactivityMinutes: 5, Brand: erp.MarcaDeCooperativa{LogoVersion: &version},
				Options: []erp.Opcion{{Code: "pay", Kind: "System", Name: "Pagar", Icon: "card", Quick: true}, {Code: "c-2", Kind: "Link", Name: "Malo", URL: cadena("http://ejemplo.com")}}},
		}}
	directorio := NuevoDirectorio(q, fuente, dbtest.Silencioso())
	sincronizar := func() {
		t.Helper()
		if _, err := directorio.Sincronizar(ctx); err != nil {
			t.Fatal(err)
		}
	}
	opcionesDe := func(publica uuid.UUID) *string {
		t.Helper()
		var s *string
		if err := pool.QueryRow(ctx, "SELECT options::text FROM tenants WHERE tenant_public_id = $1", publica).Scan(&s); err != nil {
			t.Fatal(err)
		}
		return s
	}
	logoDe := func() (uuid.UUID, bool) {
		l, err := q.GetTenantLogo(ctx, c)
		return l.Version, err == nil
	}

	sincronizar()
	if o := opcionesDe(a); o != nil {
		t.Errorf("un ERP que no manda opciones deja NULL: %s", *o)
	}
	if o := opcionesDe(b); o == nil || *o != "[]" {
		t.Errorf("todo apagado es una lista vacía, no NULL")
	}
	if o := opcionesDe(c); o == nil || strings.Contains(*o, "c-2") || !strings.Contains(*o, `"pay"`) {
		t.Errorf("lista: %v", o)
	}
	if v, hay := logoDe(); !hay || v != version || fuente.bajadas != 1 {
		t.Errorf("logotipo: %v %v, %d bajadas", v, hay, fuente.bajadas)
	}
	var marca string
	if err := pool.QueryRow(ctx, "SELECT brand::text FROM tenants WHERE tenant_public_id = $1", c).Scan(&marca); err != nil || strings.Contains(marca, "logoVersion") {
		t.Errorf("la versión del logotipo no va en la marca: %s %v", marca, err)
	}
	if z, err := q.GetPlatformOptions(ctx, "public"); err != nil || !strings.Contains(string(z), "Blog") {
		t.Errorf("zona pública: %s %v", z, err)
	}
	if z, err := q.GetPlatformOptions(ctx, "personal"); err != nil || string(z) != "[]" {
		t.Errorf("zona personal: %s %v", z, err)
	}

	// Los textos legales de la plataforma (M2): queda el más nuevo, y uno que el ERP deja de mandar no se quita.
	for _, version := range []int{2, 1} {
		fuente.plataforma.LegalTexts = []erp.TextoDeLaPlataforma{{Kind: "Terms", Version: version, Content: fmt.Sprint("Términos ", version), PublishedAt: time.Now()}}
		sincronizar()
	}
	fuente.plataforma.LegalTexts = nil
	sincronizar()
	if l, err := q.ListPlatformLegalTexts(ctx); err != nil || len(l) != 1 || l[0].Version != 2 || l[0].Content != "Términos 2" {
		t.Errorf("textos de la plataforma: %+v %v", l, err)
	}

	// La misma versión no se vuelve a bajar. Una nueva que no sirve, o que no baja, deja la anterior.
	sincronizar()
	if fuente.bajadas != 1 {
		t.Errorf("bajó otra vez el mismo logotipo: %d", fuente.bajadas)
	}
	otra := uuid.New()
	fuente.cooperativas[2].Brand.LogoVersion = &otra
	fuente.logo = []byte("<svg onload=alert(1)>")
	sincronizar()
	fuente.logo, fuente.errLogo = nil, errors.New("sin red")
	fuente.cooperativas[2].Brand.LogoVersion = &otra
	sincronizar()
	if v, hay := logoDe(); !hay || v != version {
		t.Errorf("un logotipo que no sirve no quita el anterior: %v %v", v, hay)
	}
	fuente.cooperativas[2].Brand.LogoVersion = nil
	sincronizar()
	if _, hay := logoDe(); hay {
		t.Error("sin logotipo en el ERP, se retira")
	}

	// Un ERP sin /platform, o caído ahí, conserva las zonas y no detiene el directorio.
	for _, falla := range []error{&erp.ErrorDelERP{Estado: 404, Codigo: "Canal.ERP.Respuesta"}, errors.New("caído")} {
		fuente.plataforma, fuente.errPlataforma = erp.Plataforma{}, falla
		sincronizar()
		if z, err := q.GetPlatformOptions(ctx, "public"); err != nil || !strings.Contains(string(z), "Blog") {
			t.Errorf("la zona pública se conserva: %s %v", z, err)
		}
	}
	// Vacías de verdad, se vacían.
	fuente.errPlataforma = nil
	sincronizar()
	if z, err := q.GetPlatformOptions(ctx, "public"); err != nil || string(z) != "[]" {
		t.Errorf("la zona pública quedó vacía en el ERP: %s %v", z, err)
	}
}
