import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { FinanzasFalsas } from '../../pruebas/finanzasFalsas'
import { instalarApiFalsa, montarRuta, perfilDePrueba, SESION, type ApiFalsa } from '../../pruebas/montaje'

const HOY = '2026-12-22'
const PLATAFORMA = { public: [], personal: [{ code: 'finances', kind: 'System', name: 'Mis finanzas', icon: 'chart', quick: true }], registrationOpen: true }

function conFinanzas(perfil: object = {}): { api: ApiFalsa; finanzas: FinanzasFalsas } {
  const api = instalarApiFalsa()
  const finanzas = new FinanzasFalsas(HOY)
  api.conFinanzas(finanzas)
  api.responder('GET', '/platform', { cuerpo: PLATAFORMA })
  api.responder('GET', '/me', { cuerpo: { ...perfilDePrueba([]), ...perfil } })
  return { api, finanzas }
}

const escribir = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } })
const tocar = (rol: string, nombre: string | RegExp) => fireEvent.click(screen.getByRole(rol, { name: nombre }))
const enviados = (api: ApiFalsa, metodo: string, ruta: string) => api.llamadas.filter((l) => l.metodo === metodo && l.ruta.startsWith(ruta))

beforeEach(() => {
  vi.spyOn(console, 'warn').mockImplementation(() => undefined)
  vi.spyOn(console, 'error').mockImplementation(() => undefined)
})
afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('Mis finanzas (US4)', () => {
  it('un gasto se registra con cuatro toques y el tablero lo muestra', async () => {
    const { api } = conFinanzas()
    montarRuta('/finanzas')
    fireEvent.click(await screen.findByRole('button', { name: 'Gasto' })) // 1
    escribir('Valor', '48500') // 2
    expect(screen.getByLabelText('Valor')).toHaveValue('48.500')
    tocar('radio', 'Restaurantes') // 3
    tocar('button', 'Guardar') // 4

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    const [guardado] = enviados(api, 'PUT', '/finances/entries/')
    expect(guardado?.cuerpo).toEqual({
      kind: 'expense', amount: 48_500, accountId: 'efectivo', toAccountId: null, categoryId: 'restaurantes', note: '', date: HOY,
    })
    const balance = screen.getByRole('region', { name: 'Balance del período' })
    await waitFor(() => expect(balance).toHaveTextContent('Gastaste más de lo que entró'))
    expect(screen.getByRole('button', { name: /Restaurantes.*Hoy · Efectivo.*48\.500/ })).toBeInTheDocument()
  })

  it('si le falta algo lo dice en su campo y no manda nada; reintentar usa el mismo identificador', async () => {
    const { api } = conFinanzas()
    montarRuta('/finanzas')
    fireEvent.click(await screen.findByRole('button', { name: 'Gasto' }))
    tocar('button', 'Guardar')
    expect(screen.getByText('Escribe un valor mayor que cero.')).toBeInTheDocument()
    expect(screen.getByText('Escoge una categoría.')).toBeInTheDocument()
    expect(enviados(api, 'PUT', '/finances')).toHaveLength(0)

    const deVerdad = globalThis.fetch
    let caidas = 1
    vi.stubGlobal('fetch', vi.fn((url: RequestInfo | URL, init?: RequestInit) => {
      if (init?.method === 'PUT' && caidas-- > 0) {
        api.llamadas.push({ metodo: 'PUT', ruta: String(url).replace('/api/v1', ''), cuerpo: null, cabeceras: new Headers() })
        return Promise.reject(new TypeError('Failed to fetch'))
      }
      return deVerdad(url, init)
    }))
    escribir('Valor', '12600')
    tocar('radio', 'Transporte')
    tocar('button', 'Guardar')
    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByLabelText('Valor')).toHaveValue('12.600')
    tocar('button', 'Guardar')
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    const rutas = enviados(api, 'PUT', '/finances/entries/').map((l) => l.ruta)
    expect(rutas).toHaveLength(2)
    expect(new Set(rutas).size).toBe(1)
  })

  it('al llegar al aviso de un presupuesto lo dice al guardar', async () => {
    const { finanzas } = conFinanzas()
    finanzas.poner('budgets', [{ id: 'p1', categoryId: 'mercado', period: 'monthly', amount: 100_000, alertPercent: 80 }])
    montarRuta('/finanzas')
    fireEvent.click(await screen.findByRole('button', { name: 'Gasto' }))
    escribir('Valor', '85000')
    tocar('radio', 'Mercado')
    tocar('button', 'Guardar')
    expect(await screen.findByText('Vas en 85 % del presupuesto de «Mercado».')).toBeInTheDocument()
    expect(await screen.findByRole('meter', { name: 'Gastado de Mercado' })).toHaveAttribute('aria-valuenow', '85000')
  })

  it('el tablero pide el período de la dirección y lleva a los movimientos de una categoría', async () => {
    const { finanzas } = conFinanzas()
    finanzas.registrar({ dias: 40, kind: 'expense', amount: 90_000, categoryId: 'salud' }, { dias: 41, kind: 'expense', amount: 10_000, categoryId: 'ropa' })
    const { enrutador } = montarRuta('/finanzas?ver=mes&desde=2026-11-01')
    const barra = await screen.findByRole('link', { name: /Salud.*90\.000.*90 %/ })
    fireEvent.click(barra)
    expect(await screen.findByRole('heading', { name: 'Movimientos' })).toBeInTheDocument()
    expect(enrutador.state.location.search).toBe('?ver=mes&desde=2026-11-01&categoria=salud')
    expect(await screen.findByRole('button', { name: /Salud/ })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Ropa/ })).toBeNull()
  })

  it('cambiar y borrar uno ya registrado; borrar pregunta primero', async () => {
    const { api, finanzas } = conFinanzas()
    finanzas.registrar({ dias: 0, kind: 'expense', amount: 7_000, categoryId: 'mercado', note: 'Pan' })
    montarRuta('/finanzas/movimientos')
    fireEvent.click(await screen.findByRole('button', { name: /Mercado.*Pan/ }))
    expect(screen.getByRole('dialog', { name: 'Cambiar el movimiento' })).toBeInTheDocument()
    tocar('button', 'Borrar este movimiento')
    expect(enviados(api, 'DELETE', '/finances')).toHaveLength(0)
    tocar('button', 'Sí, borrar')
    expect(await screen.findByText('No hay nada registrado en este período.')).toBeInTheDocument()
    expect(finanzas.movimientos).toHaveLength(0)
  })

  it('un problema que dice el servicio se muestra en su campo', async () => {
    const { api, finanzas } = conFinanzas()
    finanzas.registrar({ dias: 0, kind: 'expense', amount: 7_000, categoryId: 'mercado' })
    api.responder('PUT', `/finances/entries/${finanzas.movimientos[0]?.id}`, {
      status: 422, cuerpo: { code: 'Canal.Finanzas.Invalido', message: 'Esa categoría ya no existe.', data: { campo: 'categoryId' } },
    })
    montarRuta('/finanzas/movimientos')
    fireEvent.click(await screen.findByRole('button', { name: /Mercado/ }))
    tocar('button', 'Guardar')
    expect(await screen.findByText('Esa categoría ya no existe.')).toBeInTheDocument()
    expect(screen.getByRole('dialog')).toBeInTheDocument()
  })
})

describe('presupuestos, recurrentes y ajustes (US5, US6)', () => {
  it('crea un presupuesto por categoría y lo muestra', async () => {
    const { api } = conFinanzas()
    montarRuta('/finanzas/presupuestos')
    fireEvent.click(await screen.findByRole('button', { name: 'Crear un presupuesto' }))
    escribir('Tope', '600000')
    escribir('De qué', 'mercado')
    escribir('Avísame al llegar a (%)', '120')
    tocar('button', 'Guardar')
    expect(screen.getByText('El aviso va entre 1 % y 100 %.')).toBeInTheDocument()
    escribir('Avísame al llegar a (%)', '90')
    tocar('button', 'Guardar')
    expect(await screen.findByRole('button', { name: /Mercado.*600\.000.*Cada mes · 1 al 31 de diciembre de 2026/ })).toBeInTheDocument()
    expect(enviados(api, 'PUT', '/finances/budgets/')[0]?.cuerpo).toEqual({ categoryId: 'mercado', period: 'monthly', amount: 600_000, alertPercent: 90 })
  })

  it('el recordatorio abre el movimiento con todo puesto, una sola vez', async () => {
    const { api, finanzas } = conFinanzas()
    finanzas.poner('recurrences', [{
      id: 'r1', kind: 'expense', amount: 950_000, accountId: 'efectivo', toAccountId: null, categoryId: 'vivienda', note: 'Arriendo', frequency: 'monthly',
      mode: 'remind', startsOn: '2026-12-20', endsOn: null, nextOn: '2027-01-20', isActive: true,
    }])
    const { enrutador } = montarRuta('/finanzas/recurrentes?registrar=r1&fecha=2026-12-20')
    expect(await screen.findByRole('dialog', { name: 'Registrar' })).toBeInTheDocument()
    expect(screen.getByLabelText('Valor')).toHaveValue('950.000')
    expect(screen.getByLabelText('Fecha')).toHaveValue('2026-12-20')
    expect(enrutador.state.location.search).toBe('')
    tocar('button', 'Guardar')
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(enviados(api, 'PUT', '/finances/entries/')[0]?.cuerpo).toMatchObject({ amount: 950_000, categoryId: 'vivienda', date: '2026-12-20' })
  })

  it('un recordatorio de algo que ya se borró no abre nada', async () => {
    conFinanzas()
    const { enrutador } = montarRuta('/finanzas/recurrentes?registrar=no-esta&fecha=2026-12-20')
    expect(await screen.findByText('Todavía no has programado ninguno.')).toBeInTheDocument()
    await waitFor(() => expect(enrutador.state.location.search).toBe(''))
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('lo programado empieza hoy o después', async () => {
    const { api } = conFinanzas()
    montarRuta('/finanzas/recurrentes')
    fireEvent.click(await screen.findByRole('button', { name: 'Programar uno' }))
    escribir('Valor', '80000')
    tocar('radio', 'Teléfono e internet')
    escribir('Desde', '2026-12-01')
    tocar('button', 'Guardar')
    expect(screen.getByText(/Empieza hoy o más adelante/)).toBeInTheDocument()
    escribir('Desde', '2027-01-05')
    tocar('radio', 'Recuérdamelo')
    tocar('button', 'Guardar')
    expect(await screen.findByRole('button', { name: /Sigue el 5 de enero de 2027 · Te lo recordamos/ })).toBeInTheDocument()
    expect(enviados(api, 'PUT', '/finances/recurrences/')[0]?.cuerpo).toMatchObject({ frequency: 'monthly', mode: 'remind', startsOn: '2027-01-05', endsOn: null })
  })

  it('una tarjeta de crédito empieza con lo que se debe', async () => {
    const { api } = conFinanzas()
    montarRuta('/finanzas/ajustes')
    fireEvent.click(await screen.findByRole('button', { name: 'Agregar una cuenta' }))
    escribir('Nombre', ' Mi tarjeta ')
    escribir('Clase', 'card')
    escribir('Saldo al empezar', '300000')
    tocar('checkbox', /Es lo que debo/)
    tocar('button', 'Guardar')
    expect(await screen.findByRole('button', { name: /Mi tarjeta.*Tarjeta de crédito.*300\.000/ })).toBeInTheDocument()
    expect(enviados(api, 'PUT', '/finances/accounts/')[0]?.cuerpo).toMatchObject({ name: 'Mi tarjeta', kind: 'card', openingBalance: -300_000 })
  })
})

describe('quién puede entrar', () => {
  it('sin aceptar los textos de Cuenta365 no se pide nada de las finanzas; al aceptarlos se abre', async () => {
    const { api } = conFinanzas({ platformLegalPending: true })
    const textos = [{ kind: 'Terms', version: 3, content: 'Términos de Cuenta365' }]
    api.responder('GET', '/me/legal', { cuerpo: { pending: textos, adultDeclared: false } })
    api.responder('POST', '/me/legal', () => {
      api.responder('GET', '/me', { cuerpo: perfilDePrueba([]) })
      return { cuerpo: { pending: [], adultDeclared: true } }
    })
    montarRuta('/finanzas')
    const seguir = await screen.findByRole('button', { name: 'Aceptar y seguir' })
    fireEvent.click(screen.getByLabelText(/acepto términos y condiciones \(versión 3\)/i))
    expect(seguir).toBeDisabled() // falta la edad
    fireEvent.click(screen.getByLabelText('Soy mayor de 18 años.'))
    expect(enviados(api, 'GET', '/finances')).toHaveLength(0)
    fireEvent.click(seguir)
    expect(await screen.findByRole('region', { name: 'Balance del período' })).toBeInTheDocument()
    expect(enviados(api, 'POST', '/me/legal')[0]?.cuerpo).toEqual({ acceptances: [{ kind: 'Terms', version: 3 }], adult: true })
  })

  it('si la plataforma la apagó, lo dice', async () => {
    const { api } = conFinanzas()
    api.responder('GET', '/platform', { cuerpo: { ...PLATAFORMA, personal: [] } })
    montarRuta('/finanzas')
    expect(await screen.findByRole('heading', { name: 'Mis finanzas no está disponible' })).toBeInTheDocument()
    expect(enviados(api, 'GET', '/finances')).toHaveLength(0)
  })

  it('con la sesión en lo personal, Mis finanzas sigue abierta y el perfil pide la clave', async () => {
    const { api } = conFinanzas({ session: { ...SESION, level: 'personal' } })
    api.responder('POST', '/session/unlock', (cuerpo) => {
      if ((cuerpo as { password: string }).password !== 'Cafetal2026x') {
        return { status: 422, cuerpo: { code: 'Canal.Clave.Incorrecta', message: 'La clave no es correcta.' } }
      }
      api.responder('GET', '/me', { cuerpo: perfilDePrueba([]) })
      return { cuerpo: { session: SESION } }
    })
    api.responder('GET', '/me/devices', { cuerpo: { devices: [], sessions: [] } })
    api.responder('GET', '/notifications/preferences', { cuerpo: { preferences: [], webPush: false } })
    const { enrutador } = montarRuta('/finanzas')
    expect(await screen.findByRole('region', { name: 'Balance del período' })).toBeInTheDocument()

    await enrutador.navigate('/perfil')
    expect(await screen.findByRole('heading', { name: 'Escribe tu clave para seguir' })).toBeInTheDocument()
    escribir('Clave', 'otra')
    tocar('button', 'Seguir')
    expect(await screen.findByRole('alert')).toHaveTextContent('La clave no es correcta.')
    escribir('Clave', 'Cafetal2026x')
    tocar('button', 'Seguir')
    expect(await screen.findByRole('heading', { name: 'Mi perfil' })).toBeInTheDocument()
  })

  it('las cifras no quedan en el almacenamiento del navegador', async () => {
    const { finanzas } = conFinanzas()
    finanzas.registrar({ dias: 0, kind: 'income', amount: 2_850_000, categoryId: 'salario' })
    montarRuta('/finanzas')
    const region = await screen.findByRole('region', { name: 'Balance del período' })
    expect(within(region).getAllByText('$ 2.850.000').length).toBeGreaterThan(0)
    expect(localStorage).toHaveLength(0)
    expect(sessionStorage).toHaveLength(0)
  })
})
