// Ayudantes de las pruebas de pantallas: monta las rutas reales con un enrutador en memoria y responde las llamadas a
// la API con un doble de fetch que contesta por método y ruta.
import { render } from '@testing-library/react'
import { QueryClientProvider } from '@tanstack/react-query'
import { createMemoryRouter } from 'react-router'
import { RouterProvider } from 'react-router/dom'
import { ProveedorDeMarca } from '../marca/ContextoDeMarca'
import type { Opcion } from '../opciones/opciones'
import { rutas } from '../rutas'
import { crearClienteDeConsultas } from '../servicios/consultas'
import type { FinanzasFalsas } from './finanzasFalsas'

export type Respondedor = (cuerpo: unknown, url: string) => { status?: number; cuerpo?: unknown } | undefined

export interface ApiFalsa {
  llamadas: { metodo: string; ruta: string; cuerpo: unknown; cabeceras: Headers }[]
  responder: (metodo: string, ruta: string, r: Respondedor | { status?: number; cuerpo?: unknown }) => void
  /** Contesta `/finances/*` con estas finanzas; una respuesta puesta con `responder` va primero. */
  conFinanzas: (f: FinanzasFalsas) => void
}

/** Instala un fetch falso. Una ruta sin respuesta registrada responde 404 con el sobre. */
export function instalarApiFalsa(): ApiFalsa {
  const respuestas = new Map<string, Respondedor>()
  let finanzas: FinanzasFalsas | undefined
  const api: ApiFalsa = {
    llamadas: [],
    responder: (metodo, ruta, r) => respuestas.set(`${metodo} ${ruta}`, typeof r === 'function' ? r : () => r),
    conFinanzas: (f) => {
      finanzas = f
    },
  }
  vi.stubGlobal('fetch', vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
    const url = String(entrada)
    const ruta = url.replace(/^\/api\/v1/, '').split('?')[0] ?? ''
    const metodo = init?.method ?? 'GET'
    const cuerpo: unknown = typeof init?.body === 'string' ? JSON.parse(init.body) : undefined
    api.llamadas.push({ metodo, ruta, cuerpo, cabeceras: new Headers(init?.headers) })
    const r = respuestas.get(`${metodo} ${ruta}`)?.(cuerpo, url) ?? deFinanzas(finanzas, metodo, ruta, url, cuerpo) ?? {
      status: 404,
      cuerpo: { code: 'Canal.Ruta.NoExiste', message: 'Recurso no encontrado.' },
    }
    const status = r.status ?? 200
    if (status === 204) return new Response(null, { status })
    return new Response(JSON.stringify(r.cuerpo ?? {}), { status, headers: { 'Content-Type': 'application/json' } })
  }))
  return api
}

function deFinanzas(finanzas: FinanzasFalsas | undefined, metodo: string, ruta: string, url: string, cuerpo: unknown) {
  if (!finanzas || !ruta.startsWith('/finances/')) return undefined
  const r = finanzas.atender(metodo, ruta, new URLSearchParams(url.split('?')[1] ?? ''), (cuerpo ?? null) as Record<string, unknown> | null)
  if (r === null) return undefined
  return r === undefined ? { status: 204, cuerpo: undefined } : { status: 200, cuerpo: r }
}

export function montarRuta(ruta: string) {
  const enrutador = createMemoryRouter(rutas, { initialEntries: [ruta] })
  const cliente = crearClienteDeConsultas()
  render(
    <QueryClientProvider client={cliente}>
      <ProveedorDeMarca>
        <RouterProvider router={enrutador} />
      </ProveedorDeMarca>
    </QueryClientProvider>,
  )
  return { enrutador, cliente }
}

export const SESION = {
  inactivityMinutes: 5,
  idleExpiresAt: new Date(Date.now() + 5 * 60_000).toISOString(),
  expiresAt: new Date(Date.now() + 8 * 3_600_000).toISOString(),
  tenantSelected: false,
  level: 'full',
}

/** Las seis opciones del sistema, como las manda el servicio a una entidad que no ha configurado nada. */
export const OPCIONES_DE_SIEMPRE: Opcion[] = [
  { code: 'products', kind: 'System', name: 'Mis productos', icon: 'wallet', quick: true },
  { code: 'pay', kind: 'System', name: 'Pagar en línea', icon: 'card', quick: true },
  { code: 'payments', kind: 'System', name: 'Mis pagos', icon: 'receipt', quick: true },
  { code: 'documents', kind: 'System', name: 'Extractos y certificados', icon: 'document', quick: true },
  { code: 'credit', kind: 'System', name: 'Solicitar un crédito', icon: 'coins', quick: false },
  { code: 'vehicle-services', kind: 'System', name: 'Pagar servicios del vehículo', icon: 'car', quick: false },
]

interface EntidadDePrueba {
  tenantPublicId: string
  displayName: string
  options?: Opcion[]
}

export function perfilDePrueba(tenants: EntidadDePrueba[], tenant: string | null = null) {
  return {
    account: {
      firstNames: 'Ana', lastNames: 'Prueba', hasDocument: true, documentType: 'CC', documentNumberMasked: '••••••1010',
      emailMasked: 'a•••@c•••.test', mobileMasked: null, loginEmailMasked: 'a•••@c•••.test',
    },
    tenants: tenants.map((t) => ({ options: OPCIONES_DE_SIEMPRE, ...t, brand: {}, support: {}, inactivityMinutes: 5 })),
    tenant,
    session: { ...SESION, tenantSelected: tenant !== null },
    passkeysAvailable: false,
    platformLegalPending: false,
    personal: { canKeep: false, kept: false, days: 30 },
    deletion: null,
  }
}
