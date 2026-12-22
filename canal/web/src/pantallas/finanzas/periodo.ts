// Los períodos de Mis finanzas. Todo son días «2026-12-05» y se calcula en UTC: la zona horaria no puede correr ninguno.
import { fechaLarga } from '../../servicios/conceptos'
import { PRIMER_DIA } from '../../servicios/finanzas'

export type ClaseDePeriodo = 'dia' | 'semana' | 'mes' | 'ano' | 'todo' | 'rango'

export const PERIODOS: { clase: ClaseDePeriodo; nombre: string }[] = [
  { clase: 'dia', nombre: 'Día' },
  { clase: 'semana', nombre: 'Semana' },
  { clase: 'mes', nombre: 'Mes' },
  { clase: 'ano', nombre: 'Año' },
  { clase: 'todo', nombre: 'Todo' },
  { clase: 'rango', nombre: 'Entre fechas' },
]

/** Sin fechas, todo lo registrado. */
export interface Periodo {
  clase: ClaseDePeriodo
  desde?: string | undefined
  hasta?: string | undefined
}

const fecha = (dia: string) => new Date(`${dia}T00:00:00Z`)
const dia = (f: Date) => f.toISOString().slice(0, 10)

export function esDia(texto: string | null | undefined): texto is string {
  if (!texto || !/^\d{4}-\d{2}-\d{2}$/.test(texto)) return false
  const f = fecha(texto)
  return !Number.isNaN(f.getTime()) && dia(f) === texto
}

export function sumarDias(d: string, n: number): string {
  const f = fecha(d)
  f.setUTCDate(f.getUTCDate() + n)
  return dia(f)
}

/** El período de una clase que contiene ese día. La semana empieza el lunes, como los presupuestos semanales del servicio. */
export function periodoQueContiene(clase: 'dia' | 'semana' | 'mes' | 'ano', d: string): Periodo {
  const f = fecha(d)
  const [ano, mes] = [f.getUTCFullYear(), f.getUTCMonth()]
  switch (clase) {
    case 'dia':
      return { clase, desde: d, hasta: d }
    case 'semana': {
      const lunes = sumarDias(d, -((f.getUTCDay() + 6) % 7))
      return { clase, desde: lunes, hasta: sumarDias(lunes, 6) }
    }
    case 'mes':
      return { clase, desde: dia(new Date(Date.UTC(ano, mes, 1))), hasta: dia(new Date(Date.UTC(ano, mes + 1, 0))) }
    case 'ano':
      return { clase, desde: `${ano}-01-01`, hasta: `${ano}-12-31` }
  }
}

const tieneVecinos = (c: ClaseDePeriodo): c is 'dia' | 'semana' | 'mes' | 'ano' => c !== 'todo' && c !== 'rango'

/** El período de antes o el de después; nulo donde no puede haber nada registrado. */
export function periodoVecino(p: Periodo, hacia: -1 | 1, hoy: string): Periodo | null {
  if (!tieneVecinos(p.clase) || !p.desde || !p.hasta) return null
  const otro = periodoQueContiene(p.clase, hacia === 1 ? sumarDias(p.hasta, 1) : sumarDias(p.desde, -1))
  if ((otro.desde ?? '') > hoy || (otro.hasta ?? '') < PRIMER_DIA) return null
  return otro
}

/** Lo que dice la dirección (`?ver=mes&desde=…`); lo que no se entienda es el mes de hoy. */
export function leerPeriodo(parametros: URLSearchParams, hoy: string): Periodo {
  const clase = PERIODOS.find((p) => p.clase === parametros.get('ver'))?.clase ?? 'mes'
  const [desde, hasta] = [parametros.get('desde'), parametros.get('hasta')]
  if (clase === 'todo') return { clase }
  if (clase === 'rango') {
    const mes = periodoQueContiene('mes', hoy)
    const [a, b] = [esDia(desde) ? desde : mes.desde, esDia(hasta) ? hasta : hoy]
    return { clase, desde: a, hasta: b }
  }
  return periodoQueContiene(clase, esDia(desde) && desde <= hoy ? desde : hoy)
}

/** Lo que se escribe en la dirección. Son sólo fechas: ningún valor de la persona queda en el historial. */
export function escribirPeriodo(p: Periodo): Record<string, string> {
  return {
    ver: p.clase,
    ...(p.clase !== 'todo' && p.desde ? { desde: p.desde } : {}),
    ...(p.clase === 'rango' && p.hasta ? { hasta: p.hasta } : {}),
  }
}

/** Al cambiar de clase se sigue mirando lo mismo: del mes de noviembre a su año, o a un rango con sus fechas. */
export function cambiarClase(p: Periodo, clase: ClaseDePeriodo, hoy: string): Periodo {
  if (clase === 'todo') return { clase }
  const enPresente = !p.desde || !p.hasta || (p.desde <= hoy && hoy <= p.hasta)
  if (clase === 'rango') {
    const base = p.desde && p.hasta ? p : periodoQueContiene('mes', hoy)
    return { clase, desde: base.desde, hasta: (base.hasta ?? hoy) > hoy ? hoy : base.hasta }
  }
  return periodoQueContiene(clase, enPresente ? hoy : (p.desde ?? hoy))
}

const mesYAno = new Intl.DateTimeFormat('es-CO', { month: 'long', year: 'numeric', timeZone: 'UTC' })
const cortaSinAno = new Intl.DateTimeFormat('es-CO', { day: 'numeric', month: 'short', timeZone: 'UTC' })
const diaYMes = new Intl.DateTimeFormat('es-CO', { day: 'numeric', month: 'long', timeZone: 'UTC' })

/** «Hoy», «Ayer» o la fecha en letras. */
export function nombreDelDia(d: string, hoy: string): string {
  if (d === hoy) return 'Hoy'
  return d === sumarDias(hoy, -1) ? 'Ayer' : fechaLarga(d)
}

/** Lo mismo, corto, para un renglón: «Hoy», «19 dic», y con el año si es otro. */
export function diaCorto(d: string, hoy: string): string {
  if (d === hoy || d === sumarDias(hoy, -1)) return nombreDelDia(d, hoy)
  const corta = cortaSinAno.format(fecha(d)).replace(' de ', ' ').replace('.', '')
  return d.slice(0, 4) === hoy.slice(0, 4) ? corta : `${corta} ${d.slice(0, 4)}`
}

export function nombreDelPeriodo(p: Periodo, hoy: string): string {
  if (!p.desde || !p.hasta) return 'Todo lo registrado'
  switch (p.clase) {
    case 'dia':
      return nombreDelDia(p.desde, hoy)
    case 'mes':
      return mesYAno.format(fecha(p.desde))
    case 'ano':
      return p.desde.slice(0, 4)
    default:
      if (p.desde === p.hasta) return fechaLarga(p.desde)
      if (p.desde.slice(0, 7) === p.hasta.slice(0, 7)) return `${Number(p.desde.slice(8))} al ${fechaLarga(p.hasta)}`
      return p.desde.slice(0, 4) === p.hasta.slice(0, 4)
        ? `${diaYMes.format(fecha(p.desde))} al ${fechaLarga(p.hasta)}`
        : `${fechaLarga(p.desde)} al ${fechaLarga(p.hasta)}`
  }
}
