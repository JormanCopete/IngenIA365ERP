import type { CSSProperties } from 'react'
import { TRASLADO } from './movimiento'
import type { AlertaDePresupuesto, Catalogo, ClaseDeCuenta, DatosDelMovimiento, Frecuencia, PeriodoDePresupuesto } from '../../servicios/finanzas'

export const CLASES_DE_CUENTA: Record<ClaseDeCuenta, string> = {
  cash: 'Efectivo',
  bank: 'Banco',
  card: 'Tarjeta de crédito',
  savings: 'Ahorro',
  other: 'Otra',
}

export const ICONO_DE_LA_CUENTA: Record<ClaseDeCuenta, string> = { cash: 'coins', bank: 'building', card: 'card', savings: 'piggy', other: 'wallet' }

export const PERIODOS_DE_PRESUPUESTO: Record<PeriodoDePresupuesto, string> = {
  weekly: 'Cada semana',
  biweekly: 'Cada quincena',
  monthly: 'Cada mes',
  yearly: 'Cada año',
}

export const FRECUENCIAS: Record<Frecuencia, string> = {
  daily: 'Todos los días',
  weekly: 'Cada semana',
  biweekly: 'Cada 15 días',
  monthly: 'Cada mes',
  bimonthly: 'Cada dos meses',
  quarterly: 'Cada tres meses',
  semiannual: 'Cada seis meses',
  yearly: 'Cada año',
}

const NOMBRE_DEL_ICONO: Record<string, string> = {
  cart: 'Mercado', restaurant: 'Restaurante', coffee: 'Café', bus: 'Bus', fuel: 'Gasolina', car: 'Carro', home: 'Casa', key: 'Llave',
  bulb: 'Bombillo', phone: 'Teléfono', tools: 'Herramientas', health: 'Salud', school: 'Estudio', shirt: 'Ropa', scissors: 'Tijeras',
  dumbbell: 'Deporte', film: 'Cine', plane: 'Avión', paw: 'Mascota', baby: 'Bebé', people: 'Personas', gift: 'Regalo', heart: 'Corazón',
  shield: 'Seguro', document: 'Papel', card: 'Tarjeta', piggy: 'Alcancía', briefcase: 'Maletín', laptop: 'Computador', building: 'Edificio',
  tag: 'Etiqueta', coins: 'Monedas', wallet: 'Billetera', star: 'Estrella', dots: 'Otros',
}
export const nombreDelIcono = (icono: string) => NOMBRE_DEL_ICONO[icono] ?? icono

const NOMBRE_DEL_COLOR: Record<string, string> = {
  blue: 'Azul', aqua: 'Verde agua', green: 'Verde', yellow: 'Amarillo', orange: 'Naranja', red: 'Rojo', magenta: 'Rosado', violet: 'Violeta',
  gray: 'Gris',
}
export const nombreDelColor = (color: string) => NOMBRE_DEL_COLOR[color] ?? color

/** El color de una categoría para la hoja de estilos. Uno que esta versión no conoce se ve gris. */
export function estiloDelColor(color: string | undefined): CSSProperties {
  const conocido = color !== undefined && color in NOMBRE_DEL_COLOR ? color : 'gray'
  return { '--color-categoria': `var(--categoria-${conocido})` } as CSSProperties
}

/** Cómo se llama y se dibuja un movimiento: por su categoría, o de qué cuenta a cuál pasó. */
export function retratoDe(m: DatosDelMovimiento, catalogo: Catalogo): { nombre: string; icono: string; color: string | undefined; cuenta: string } {
  const cuenta = (id: string | null) => catalogo.accounts.find((c) => c.id === id)?.name ?? 'Otra cuenta'
  if (m.kind === TRASLADO) {
    return { nombre: 'Traslado', icono: 'switch', color: undefined, cuenta: `${cuenta(m.accountId)} → ${cuenta(m.toAccountId)}` }
  }
  const c = catalogo.categories.find((x) => x.id === m.categoryId)
  return { nombre: c?.name ?? 'Sin categoría', icono: c?.icon ?? 'dots', color: c?.color, cuenta: cuenta(m.accountId) }
}

export function nombreDelPresupuesto(categoria: string | null, catalogo: Catalogo): string {
  return categoria === null ? 'Todos mis gastos' : (catalogo.categories.find((c) => c.id === categoria)?.name ?? 'Categoría')
}

/** Lo que se dice al guardar un gasto que llevó un presupuesto a su aviso. */
export function textoDeLaAlerta(a: AlertaDePresupuesto, catalogo: Catalogo): string {
  const nombre = nombreDelPresupuesto(a.categoryId, catalogo)
  return a.percent > 100 ? `Te pasaste del presupuesto de «${nombre}»: vas en ${a.percent} %.` : `Vas en ${a.percent} % del presupuesto de «${nombre}».`
}
