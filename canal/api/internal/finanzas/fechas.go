package finanzas

import (
	"time"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/trabajos"
)

const formatoDeDia = "2006-01-02"

// PrimerDia es el más viejo que se puede registrar.
var PrimerDia = dia(2000, time.January, 1)

func dia(a int, m time.Month, d int) time.Time { return time.Date(a, m, d, 0, 0, 0, 0, time.UTC) }

// HoyEnColombia: el día de ese instante en Colombia, a medianoche UTC (así se comparan los días de la base).
func HoyEnColombia(t time.Time) time.Time {
	c := t.In(trabajos.HoraDeColombia)
	return dia(c.Year(), c.Month(), c.Day())
}

func leerDia(s string) (time.Time, bool) {
	t, err := time.Parse(formatoDeDia, s)
	return t, err == nil
}

func ultimoDelMes(a int, m time.Month) int { return dia(a, m+1, 0).Day() }

// diaTopado: ese día del mes, o el último si el mes no lo tiene. El mes puede venir pasado de 12.
func diaTopado(a int, m time.Month, d int) time.Time {
	primero := dia(a, m, 1)
	return dia(primero.Year(), primero.Month(), min(d, ultimoDelMes(primero.Year(), primero.Month())))
}

// Períodos de un presupuesto.
const (
	Semanal   = "weekly"
	Quincenal = "biweekly"
	Mensual   = "monthly"
	Anual     = "yearly"
)

// PeriodoDe devuelve el primero y el último día del período que contiene ese día: semana de lunes a domingo, quincena del 1 al 15 y del 16 al
// último, mes y año del calendario.
func PeriodoDe(periodo string, d time.Time) (desde, hasta time.Time, ok bool) {
	a, m, n := d.Date()
	switch periodo {
	case Semanal:
		desde = d.AddDate(0, 0, -((int(d.Weekday()) + 6) % 7))
		return desde, desde.AddDate(0, 0, 6), true
	case Quincenal:
		if n <= 15 {
			return dia(a, m, 1), dia(a, m, 15), true
		}
		return dia(a, m, 16), dia(a, m, ultimoDelMes(a, m)), true
	case Mensual:
		return dia(a, m, 1), dia(a, m, ultimoDelMes(a, m)), true
	case Anual:
		return dia(a, time.January, 1), dia(a, time.December, 31), true
	}
	return time.Time{}, time.Time{}, false
}

// Frecuencias de lo que se repite; las que van por meses dicen cada cuántos.
const (
	Diaria            = "daily"
	CadaSemana        = "weekly"
	DosVecesAlMes     = "biweekly"
	CadaMes           = "monthly"
	CadaDosMeses      = "bimonthly"
	CadaTresMeses     = "quarterly"
	CadaSeisMeses     = "semiannual"
	CadaAno           = "yearly"
	diasDeLaQuincena  = 15
	topeDeOcurrencias = 1 << 20
)

var mesesDe = map[string]int{CadaMes: 1, CadaDosMeses: 2, CadaTresMeses: 3, CadaSeisMeses: 6, CadaAno: 12}

// FrecuenciaValida dice si existe.
func FrecuenciaValida(f string) bool {
	return f == Diaria || f == CadaSemana || f == DosVecesAlMes || mesesDe[f] > 0
}

// ocurrencia es la fecha número n (la 0 es el inicio). Se calcula siempre desde el inicio: por eso el 31 cae en 28 en febrero y vuelve a 31 en
// marzo.
func ocurrencia(frecuencia string, inicio time.Time, n int) time.Time {
	a, m, d := inicio.Date()
	switch frecuencia {
	case Diaria:
		return inicio.AddDate(0, 0, n)
	case CadaSemana:
		return inicio.AddDate(0, 0, 7*n)
	case DosVecesAlMes:
		// Dos veces al mes, con quince días de diferencia. Quien empieza el 15 recibe 15 y 30; quien empieza el 20, 5 y 20.
		primero := d
		if d > diasDeLaQuincena {
			primero, n = d-diasDeLaQuincena, n+1
		}
		return diaTopado(a, m+time.Month(n/2), primero+diasDeLaQuincena*(n%2))
	}
	return diaTopado(a, m+time.Month(n*mesesDe[frecuencia]), d)
}

// SiguienteDesde devuelve la primera fecha de la serie que no es anterior a ese día.
func SiguienteDesde(frecuencia string, inicio, desde time.Time) time.Time {
	if !inicio.Before(desde) {
		return inicio
	}
	dias := int(desde.Sub(inicio).Hours() / 24)
	n := 0
	switch frecuencia {
	case Diaria:
		n = dias
	case CadaSemana:
		n = dias / 7
	case DosVecesAlMes:
		n = max(0, dias/16-1)
	default:
		n = max(0, dias/(31*mesesDe[frecuencia])-1)
	}
	for ; n < topeDeOcurrencias; n++ {
		if f := ocurrencia(frecuencia, inicio, n); !f.Before(desde) {
			return f
		}
	}
	return desde
}

// proximaDe: la siguiente fecha de la serie desde ese día, o nil si ya pasó la última.
func proximaDe(frecuencia string, inicio time.Time, fin *time.Time, desde time.Time) *time.Time {
	f := SiguienteDesde(frecuencia, inicio, desde)
	if fin != nil && f.After(*fin) {
		return nil
	}
	return &f
}
