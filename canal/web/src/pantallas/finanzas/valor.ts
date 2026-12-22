// Un valor en pesos enteros mientras se escribe: «1250000» se ve «1.250.000».
import { VALOR_MAXIMO } from '../../servicios/finanzas'

const conMiles = new Intl.NumberFormat('es-CO', { maximumFractionDigits: 0, useGrouping: true })
const DIGITOS_MAXIMOS = String(VALOR_MAXIMO).length

/** Lo escrito letra por letra: sólo cuentan los dígitos, los puntos los pone la app. */
export function leerValor(texto: string): number | null {
  const digitos = texto.replace(/\D/g, '').slice(0, DIGITOS_MAXIMOS)
  return digitos === '' ? null : Number(digitos)
}

/** Lo pegado puede traer centavos («$1.250.000,50», «1,250,000.50»): se quitan, no se suman al número. */
export function leerValorPegado(texto: string): number | null {
  return leerValor(texto.trim().replace(/[.,]\d{1,2}$/, ''))
}

export function escribirValor(valor: number | null): string {
  return valor === null ? '' : conMiles.format(valor)
}

/** Dónde queda el cursor después de poner los puntos: con los mismos dígitos a su derecha. */
export function posicionDelCursor(texto: string, digitosALaDerecha: number): number {
  let i = texto.length
  for (let faltan = digitosALaDerecha; i > 0 && faltan > 0; i--) if (/\d/.test(texto[i - 1] ?? '')) faltan--
  return i
}
