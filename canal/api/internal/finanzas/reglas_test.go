package finanzas

import (
	"archive/zip"
	"bytes"
	"encoding/xml"
	"io"
	"slices"
	"strings"
	"testing"
	"time"

	"github.com/google/uuid"
)

func TestPeriodos(t *testing.T) {
	for _, c := range []struct{ periodo, dia, desde, hasta string }{
		{Semanal, "2026-12-22", "2026-12-21", "2026-12-27"}, // martes
		{Semanal, "2026-12-27", "2026-12-21", "2026-12-27"}, // el domingo es el último día, no el primero
		{Semanal, "2027-01-01", "2026-12-28", "2027-01-03"},
		{Quincenal, "2027-02-15", "2027-02-01", "2027-02-15"},
		{Quincenal, "2027-02-16", "2027-02-16", "2027-02-28"},
		{Quincenal, "2028-02-29", "2028-02-16", "2028-02-29"},
		{Mensual, "2026-12-31", "2026-12-01", "2026-12-31"},
		{Anual, "2026-06-15", "2026-01-01", "2026-12-31"},
	} {
		d, _ := leerDia(c.dia)
		desde, hasta, ok := PeriodoDe(c.periodo, d)
		if !ok || desde.Format(formatoDeDia) != c.desde || hasta.Format(formatoDeDia) != c.hasta {
			t.Errorf("%s de %s: %s a %s, se esperaba %s a %s", c.periodo, c.dia, desde.Format(formatoDeDia), hasta.Format(formatoDeDia), c.desde, c.hasta)
		}
	}
	if _, _, ok := PeriodoDe("diario", time.Now()); ok {
		t.Error("un período desconocido no existe")
	}
}

// Las fechas, contadas a mano en el calendario.
func TestFechasDeLoQueSeRepite(t *testing.T) {
	for _, c := range []struct {
		frecuencia, inicio string
		esperadas          []string
	}{
		{Diaria, "2026-12-30", []string{"2026-12-30", "2026-12-31", "2027-01-01"}},
		{CadaSemana, "2026-12-22", []string{"2026-12-22", "2026-12-29", "2027-01-05"}},
		{DosVecesAlMes, "2027-01-15", []string{"2027-01-15", "2027-01-30", "2027-02-15", "2027-02-28", "2027-03-15", "2027-03-30"}},
		{DosVecesAlMes, "2027-01-20", []string{"2027-01-20", "2027-02-05", "2027-02-20", "2027-03-05"}},
		{DosVecesAlMes, "2027-01-31", []string{"2027-01-31", "2027-02-16", "2027-02-28", "2027-03-16", "2027-03-31"}},
		{CadaMes, "2027-01-31", []string{"2027-01-31", "2027-02-28", "2027-03-31", "2027-04-30", "2027-05-31"}},
		{CadaDosMeses, "2026-12-31", []string{"2026-12-31", "2027-02-28", "2027-04-30"}},
		{CadaTresMeses, "2026-11-30", []string{"2026-11-30", "2027-02-28", "2027-05-30"}},
		{CadaSeisMeses, "2026-08-31", []string{"2026-08-31", "2027-02-28", "2027-08-31"}},
		{CadaAno, "2028-02-29", []string{"2028-02-29", "2029-02-28", "2030-02-28", "2031-02-28", "2032-02-29"}},
	} {
		inicio, _ := leerDia(c.inicio)
		var salieron []string
		desde := inicio
		for range c.esperadas {
			f := SiguienteDesde(c.frecuencia, inicio, desde)
			salieron = append(salieron, f.Format(formatoDeDia))
			desde = f.AddDate(0, 0, 1)
		}
		if !slices.Equal(salieron, c.esperadas) {
			t.Errorf("%s desde %s: %v, se esperaba %v", c.frecuencia, c.inicio, salieron, c.esperadas)
		}
	}
}

// Saltar a una fecha lejana da lo mismo que recorrer la serie: el atajo no se come ninguna.
func TestSiguienteDesdeNoSaltaFechas(t *testing.T) {
	for _, f := range []string{Diaria, CadaSemana, DosVecesAlMes, CadaMes, CadaDosMeses, CadaTresMeses, CadaSeisMeses, CadaAno} {
		for _, d := range []int{1, 14, 15, 16, 28, 29, 30, 31} {
			inicio := dia(2024, time.January, d)
			n := 0
			for desde := inicio; desde.Before(dia(2027, time.January, 1)); desde = desde.AddDate(0, 0, 1) {
				for ocurrencia(f, inicio, n).Before(desde) {
					n++
				}
				if quiere, sale := ocurrencia(f, inicio, n), SiguienteDesde(f, inicio, desde); !sale.Equal(quiere) {
					t.Fatalf("%s del %d, desde %s: %s, se esperaba %s", f, d, desde.Format(formatoDeDia), sale.Format(formatoDeDia), quiere.Format(formatoDeDia))
				}
			}
		}
	}
}

func TestHoyEsElDeColombia(t *testing.T) {
	if h := HoyEnColombia(time.Date(2026, 12, 23, 4, 59, 0, 0, time.UTC)); h.Format(formatoDeDia) != "2026-12-22" {
		t.Errorf("a las 11:59 p. m. del 22 en Colombia: %s", h.Format(formatoDeDia))
	}
	if h := HoyEnColombia(time.Date(2026, 12, 23, 5, 0, 0, 0, time.UTC)); h.Format(formatoDeDia) != "2026-12-23" {
		t.Errorf("a la medianoche: %s", h.Format(formatoDeDia))
	}
}

func TestCursor(t *testing.T) {
	c := cursor{dia(2026, time.December, 22), time.UnixMicro(1766400000123456).UTC(), uuid.New()}
	if leido, ok := leerCursor(c.String()); !ok || !leido.fecha.Equal(c.fecha) || !leido.creado.Equal(c.creado) || leido.id != c.id {
		t.Errorf("ida y vuelta: %+v", leido)
	}
	for _, malo := range []string{"", "%%%", "YWJj", strings.Repeat("A", 500)} {
		if _, ok := leerCursor(malo); ok {
			t.Errorf("%.20q no es un cursor", malo)
		}
	}
}

// Los iniciales sólo pueden usar lo que la app sabe dibujar, y su código no se repite.
func TestIniciales(t *testing.T) {
	codigos, ingresos := map[string]bool{}, 0
	for _, c := range categoriasIniciales {
		if codigos[c.codigo] || !esIcono(c.icono) || !esColor(c.color) || len([]rune(c.nombre)) > largoDeCategoria {
			t.Errorf("categoría inicial inválida: %+v", c)
		}
		codigos[c.codigo] = true
		if c.clase == Ingreso {
			ingresos++
		}
	}
	if ingresos == 0 || ingresos == len(categoriasIniciales) {
		t.Errorf("hacen falta de las dos clases: %d de ingresos", ingresos)
	}
}

func TestLibroDeExcel(t *testing.T) {
	var b bytes.Buffer
	if err := escribirLibro(&b, []hoja{{"Movimientos", []int{12, 12}, enMemoria([][]any{{"Fecha", "Valor", "Nota"},
		{dia(2026, time.December, 22), int64(-1500), `=HYPERLINK("http://x") & <b>`}})}}); err != nil {
		t.Fatal(err)
	}
	z, err := zip.NewReader(bytes.NewReader(b.Bytes()), int64(b.Len()))
	if err != nil {
		t.Fatal(err)
	}
	hojas := 0
	for _, f := range z.File {
		r, err := f.Open()
		if err != nil {
			t.Fatal(err)
		}
		crudo, _ := io.ReadAll(r)
		_ = r.Close()
		d := xml.NewDecoder(bytes.NewReader(crudo))
		for {
			if _, err := d.Token(); err == io.EOF {
				break
			} else if err != nil {
				t.Fatalf("%s no es XML válido: %v", f.Name, err)
			}
		}
		if f.Name == "xl/worksheets/sheet1.xml" {
			hojas++
			s := string(crudo)
			// El 22 de diciembre de 2026 es el día 46378 de Excel (el 1 de enero de 2026 es el 46023).
			for _, trozo := range []string{`<c r="A2" s="2"><v>46378</v></c>`, `<c r="B2" s="3"><v>-1500</v></c>`, `t="inlineStr"`, "&lt;b&gt;"} {
				if !strings.Contains(s, trozo) {
					t.Errorf("falta %s en %s", trozo, s)
				}
			}
			if strings.Contains(s, "<f>") {
				t.Error("lo que escribe la persona nunca es una fórmula")
			}
		}
	}
	if hojas != 1 || len(z.File) != 6 {
		t.Errorf("partes del libro: %d", len(z.File))
	}
}
