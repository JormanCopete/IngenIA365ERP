package finanzas

import (
	"archive/zip"
	"bufio"
	"bytes"
	"encoding/xml"
	"fmt"
	"io"
	"iter"
	"net/http"
	"strconv"
	"strings"
	"time"

	"github.com/google/uuid"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

const tipoXlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"

var (
	nombreDeClase       = map[string]string{Ingreso: "Ingreso", Gasto: "Gasto", Traslado: "Traslado"}
	nombreDeClaseCuenta = map[string]string{"cash": "Efectivo", "bank": "Banco", "card": "Tarjeta de crédito", "savings": "Ahorro", "other": "Otra"}
)

// exportar atiende GET /finances/export: los movimientos y las cuentas en Excel. Es de la persona: se entrega aunque la opción esté apagada, falte
// aceptar un texto nuevo o la cuenta esté por eliminarse.
func (s *Servicio) exportar(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	cuenta := cuentaDe(ctx)
	desde, hasta, e := rango(r)
	if e != nil {
		sobre.Escribir(w, e)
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
	deCuenta, deCategoria := map[uuid.UUID]string{}, map[uuid.UUID]string{}
	hojaDeCuentas := [][]any{{"Cuenta", "Clase", "Saldo inicial", "Saldo", "Suma en el balance", "Estado"}}
	for _, c := range cuentas {
		deCuenta[c.ID] = c.Nombre
		estado, suma := "En uso", "Sí"
		if c.Archivada {
			estado = "Archivada"
		}
		if !c.Suma {
			suma = "No"
		}
		hojaDeCuentas = append(hojaDeCuentas, []any{c.Nombre, nombreDeClaseCuenta[c.Clase], c.SaldoInicial, c.Saldo, suma, estado})
	}
	for _, c := range categorias {
		deCategoria[c.ID] = c.Nombre
	}
	nombre := func(de map[uuid.UUID]string, id *uuid.UUID) string {
		if id == nil {
			return ""
		}
		return de[*id]
	}
	// Todos, sin tope: quien los descarga para hacer espacio borra después los que cree tener. Se leen y se escriben por partes, para que una
	// descarga grande no ocupe la memoria del servicio.
	movimientos := func(yield func([]any, error) bool) {
		if !yield([]any{"Fecha", "Tipo", "Categoría", "Cuenta", "Pasa a", "Valor", "Nota"}, nil) {
			return
		}
		pagina := gen.ListFinEntriesParams{AccountID: cuenta, Desde: desde, Hasta: hasta, Tope: movimientosPorLectura}
		for {
			filas, err := s.q.ListFinEntries(ctx, pagina)
			if err != nil {
				yield(nil, err)
				return
			}
			for _, f := range filas {
				m := f.FinEntry
				if !yield([]any{m.EntryDate, nombreDeClase[m.Kind], nombre(deCategoria, m.CategoryID), deCuenta[m.FinAccountID],
					nombre(deCuenta, m.ToAccountID), m.Amount, m.Note}, nil) {
					return
				}
			}
			if len(filas) < movimientosPorLectura {
				return
			}
			ultimo := filas[len(filas)-1].FinEntry
			pagina.AntesDeFecha, pagina.AntesDeCreado, pagina.AntesDeID = &ultimo.EntryDate, &ultimo.CreatedAt, &ultimo.ID
		}
	}
	var libro bytes.Buffer
	if err := escribirLibro(&libro, []hoja{
		{"Movimientos", []int{12, 12, 24, 24, 24, 16, 50}, movimientos},
		{"Cuentas", []int{30, 20, 16, 16, 20, 14}, enMemoria(hojaDeCuentas)},
	}); err != nil {
		s.responderError(w, r, "no se pudo armar el archivo", err)
		return
	}
	w.Header().Set("Content-Type", tipoXlsx)
	w.Header().Set("Content-Disposition", fmt.Sprintf(`attachment; filename="mis-finanzas-%s.xlsx"`, s.hoy().Format(formatoDeDia)))
	w.Header().Set("Cache-Control", "no-store")
	w.Header().Set("Content-Length", strconv.Itoa(libro.Len()))
	_, _ = libro.WriteTo(w)
}

// movimientosPorLectura es cuántos se traen de la base cada vez al descargar.
const movimientosPorLectura = 1000

// hoja de un libro: la primera fila es el encabezado. Las celdas son string, int64 (pesos) o time.Time (días). Las filas llegan de a una; un
// error al leerlas detiene el libro.
type hoja struct {
	nombre string
	anchos []int
	filas  iter.Seq2[[]any, error]
}

func enMemoria(filas [][]any) iter.Seq2[[]any, error] {
	return func(yield func([]any, error) bool) {
		for _, fila := range filas {
			if !yield(fila, nil) {
				return
			}
		}
	}
}

// Estilos de styles.xml, en su orden.
const (
	estiloEncabezado = 1
	estiloFecha      = 2
	estiloPesos      = 3
)

// escribirLibro arma un xlsx mínimo. Los textos van como cadenas en línea: uno que empiece por «=» es texto, nunca una fórmula.
func escribirLibro(w io.Writer, hojas []hoja) error {
	z := zip.NewWriter(w)
	var tipos, lista, relaciones strings.Builder
	for i, h := range hojas {
		n := i + 1
		fmt.Fprintf(&tipos, `<Override PartName="/xl/worksheets/sheet%d.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>`, n)
		fmt.Fprintf(&lista, `<sheet name="%s" sheetId="%d" r:id="rId%d"/>`, escapado(h.nombre), n, n)
		fmt.Fprintf(&relaciones, `<Relationship Id="rId%d" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet%d.xml"/>`, n, n)
	}
	partes := []struct{ nombre, contenido string }{
		{"[Content_Types].xml", `<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>` + tipos.String() + `</Types>`},
		{"_rels/.rels", `<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>`},
		{"xl/workbook.xml", `<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>` + lista.String() + `</sheets></workbook>`},
		{"xl/_rels/workbook.xml.rels", `<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">` + relaciones.String() + `<Relationship Id="rIdEstilos" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>`},
		{"xl/styles.xml", `<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><numFmts count="1"><numFmt numFmtId="164" formatCode="dd/mm/yyyy"/></numFmts><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="4"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/><xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="3" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs></styleSheet>`},
	}
	for _, p := range partes {
		f, err := z.Create(p.nombre)
		if err != nil {
			return err
		}
		if _, err := io.WriteString(f, xml.Header+p.contenido); err != nil {
			return err
		}
	}
	for i, h := range hojas {
		f, err := z.Create(fmt.Sprintf("xl/worksheets/sheet%d.xml", i+1))
		if err != nil {
			return err
		}
		if err := escribirHoja(f, h); err != nil {
			return err
		}
	}
	return z.Close()
}

func escribirHoja(w io.Writer, h hoja) error {
	b := bufio.NewWriter(w)
	_, _ = b.WriteString(xml.Header + `<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews><cols>`)
	for i, ancho := range h.anchos {
		_, _ = fmt.Fprintf(b, `<col min="%d" max="%d" width="%d" customWidth="1"/>`, i+1, i+1, ancho)
	}
	_, _ = b.WriteString("</cols><sheetData>")
	i := 0
	for fila, err := range h.filas {
		if err != nil {
			return err
		}
		_, _ = fmt.Fprintf(b, `<row r="%d">`, i+1)
		for j, valor := range fila {
			celda := string(rune('A'+j)) + strconv.Itoa(i+1)
			switch v := valor.(type) {
			case int64:
				_, _ = fmt.Fprintf(b, `<c r="%s" s="%d"><v>%d</v></c>`, celda, estiloPesos, v)
			case time.Time:
				_, _ = fmt.Fprintf(b, `<c r="%s" s="%d"><v>%d</v></c>`, celda, estiloFecha, diaDeExcel(v))
			case string:
				if v == "" {
					continue
				}
				estilo := 0
				if i == 0 {
					estilo = estiloEncabezado
				}
				_, _ = fmt.Fprintf(b, `<c r="%s" s="%d" t="inlineStr"><is><t xml:space="preserve">%s</t></is></c>`, celda, estilo, escapado(v))
			default:
				return fmt.Errorf("finanzas: una celda no puede llevar un %T", valor)
			}
		}
		_, _ = b.WriteString("</row>")
		i++
	}
	_, _ = b.WriteString("</sheetData></worksheet>")
	return b.Flush() // el primer error de escritura se queda en b y sale aquí
}

// diaDeExcel: Excel cuenta los días desde el 30 de diciembre de 1899.
func diaDeExcel(d time.Time) int {
	return int(d.Sub(dia(1899, time.December, 30)).Hours() / 24)
}

func escapado(s string) string {
	var b strings.Builder
	_ = xml.EscapeText(&b, []byte(s))
	return b.String()
}
