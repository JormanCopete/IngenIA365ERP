// Las opciones que ofrece cada entidad (feature 039, M1). El servicio manda la lista ya resuelta y en orden; aquí sólo se decide a qué
// pantalla lleva cada código. Una opción que esta versión no conoce se ignora (FR-020): no se muestra ni falla.

/** Una opción como la manda el servicio (contracts/opciones.md §B). */
export interface Opcion {
  code: string
  kind: string
  name: string
  icon: string
  /** Va en los accesos rápidos: la barra y el inicio de la entidad. */
  quick: boolean
  url?: string | null
}

/** Dónde vive una opción: en la entidad elegida o en la plataforma (zona pública y personal). */
export type Zona = 'entidad' | 'plataforma'

export type DestinoDeOpcion = { tipo: 'ruta'; ruta: string } | { tipo: 'enlace'; url: string; dominio: string }

export const PRODUCTOS = 'products'
export const PAGAR = 'pay'
export const PAGOS = 'payments'
export const DOCUMENTOS = 'documents'
export const CREDITO = 'credit'
export const SERVICIOS_DEL_VEHICULO = 'vehicle-services'
/** De la plataforma, no de una entidad: «Mis finanzas» (M2). */
export const MIS_FINANZAS = 'finances'

/** Código con el que el servicio niega una opción que la entidad apagó. */
export const CODIGO_OPCION_NO_DISPONIBLE = 'Canal.Opcion.NoDisponible'

/** Pantalla de cada opción del sistema. Agregar un módulo es una línea aquí y su ruta en rutas.tsx. */
const PANTALLAS = new Map<string, string>([
  [PRODUCTOS, '/cooperativa/productos'],
  [PAGAR, '/cooperativa/pagar'],
  [PAGOS, '/cooperativa/pagos'],
  [DOCUMENTOS, '/cooperativa/documentos'],
  [CREDITO, '/cooperativa/credito'],
  [SERVICIOS_DEL_VEHICULO, '/cooperativa/servicios'],
])

/** Pantalla de cada opción de la plataforma. */
const PANTALLAS_DE_LA_PLATAFORMA = new Map<string, string>([[MIS_FINANZAS, '/finanzas']])

/** Dominio de un enlace que se puede abrir (sólo https); `null` si no. */
export function dominioDe(url: string | null | undefined): string | null {
  if (!url) return null
  try {
    const destino = new URL(url)
    return destino.protocol === 'https:' && destino.username === '' && destino.password === '' ? destino.hostname : null
  } catch (error) {
    console.warn('[canal] Una opción trae un enlace que no se puede abrir; no se muestra.', error)
    return null
  }
}

/** A dónde lleva una opción; `null` si esta versión no sabe abrirla. */
export function destinoDe(o: Opcion, zona: Zona): DestinoDeOpcion | null {
  if (o.kind === 'System') {
    const ruta = (zona === 'entidad' ? PANTALLAS : PANTALLAS_DE_LA_PLATAFORMA).get(o.code)
    return ruta ? { tipo: 'ruta', ruta } : null
  }
  if (o.kind === 'Page') {
    const raiz = zona === 'entidad' ? '/cooperativa/informacion/' : '/informacion/'
    return { tipo: 'ruta', ruta: raiz + encodeURIComponent(o.code) }
  }
  if (o.kind === 'Link') {
    const dominio = dominioDe(o.url)
    return dominio && o.url ? { tipo: 'enlace', url: o.url, dominio } : null
  }
  return null
}

/** Las que esta versión sabe abrir, en el orden que puso la entidad. */
export function visibles(opciones: readonly Opcion[], zona: Zona): Opcion[] {
  return opciones.filter((o) => destinoDe(o, zona) !== null)
}
