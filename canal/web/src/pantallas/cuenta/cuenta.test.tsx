import { fireEvent, screen, waitFor } from '@testing-library/react'
import { instalarApiFalsa, montarRuta, perfilDePrueba, SESION, type ApiFalsa } from '../../pruebas/montaje'
import { FinanzasFalsas } from '../../pruebas/finanzasFalsas'
import { establecerTokenDeSesion } from '../../servicios/api'

const TEXTOS = [{ kind: 'Terms', version: 1, content: 'Términos de Cuenta365' }, { kind: 'DataPolicy', version: 1, content: 'Política de Cuenta365' }]
const ENVIADO = { sentTo: 'a•••@c•••.test', expiresAt: SESION.idleExpiresAt }
const PLATAFORMA = { public: [], personal: [{ code: 'finances', kind: 'System', name: 'Mis finanzas', icon: 'chart', quick: true }], registrationOpen: true }
const GRATUITA = {
  ...perfilDePrueba([]),
  account: { ...perfilDePrueba([]).account, hasDocument: false, documentType: null, documentNumberMasked: null },
}

const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } })
const tocar = (rol: string, nombre: string | RegExp) => fireEvent.click(screen.getByRole(rol, { name: nombre }))
const enviado = (api: ApiFalsa, ruta: string) => api.llamadas.filter((l) => l.metodo === 'POST' && l.ruta === ruta).at(-1)?.cuerpo

function conPlataforma(perfil?: object): ApiFalsa {
  const api = instalarApiFalsa()
  api.conFinanzas(new FinanzasFalsas('2026-12-22'))
  api.responder('GET', '/platform', { cuerpo: PLATAFORMA })
  api.responder('GET', '/me', perfil ? { cuerpo: perfil } : { status: 401, cuerpo: { code: 'Canal.Sesion.Requerida', message: 'Tu sesión terminó.' } })
  return api
}

async function escribirCodigo(boton: string) {
  fireEvent.change(await screen.findByLabelText('Código'), { target: { value: '123456' } })
  tocar('button', boton)
}

beforeEach(() => {
  vi.spyOn(console, 'warn').mockImplementation(() => undefined)
  vi.spyOn(console, 'error').mockImplementation(() => undefined)
})
afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  establecerTokenDeSesion(null)
})

describe('cuenta gratuita (US3)', () => {
  it('se crea con correo, código, nombre, clave, textos y edad, y abre Mis finanzas', async () => {
    const api = conPlataforma()
    api.responder('POST', '/register/start', { cuerpo: { challengeId: 'r1', ...ENVIADO } })
    api.responder('POST', '/register/verify', { cuerpo: { registrationToken: 'permiso', legalTexts: TEXTOS, hasDocumentAccount: true } })
    api.responder('POST', '/register/complete', () => {
      api.responder('GET', '/me', { cuerpo: GRATUITA })
      return { status: 201, cuerpo: { session: SESION } }
    })
    const { enrutador } = montarRuta('/registro')
    escribir('Correo', 'ana@correo.test')
    tocar('button', 'Continuar')
    await escribirCodigo('Continuar')

    expect(await screen.findByText(/Ya hay una cuenta activada con documento que usa este correo/)).toBeInTheDocument()
    escribir('Nombres', 'Ana')
    escribir('Clave', 'Cafetal2026x')
    escribir('Repite la clave', 'Cafetal2026x')
    fireEvent.click(screen.getByLabelText(/acepto términos y condiciones/i))
    fireEvent.click(screen.getByLabelText(/acepto política de tratamiento/i))
    expect(screen.getByRole('button', { name: 'Crear mi cuenta' })).toBeDisabled()
    fireEvent.click(screen.getByLabelText('Soy mayor de 18 años.'))
    tocar('button', 'Crear mi cuenta')

    await waitFor(() => expect(enrutador.state.location.pathname).toBe('/finanzas'))
    expect(enviado(api, '/register/start')).toEqual({ email: 'ana@correo.test' })
    expect(enviado(api, '/register/complete')).toEqual({
      registrationToken: 'permiso', firstNames: 'Ana', lastNames: '', password: 'Cafetal2026x', adult: true,
      acceptances: [{ kind: 'Terms', version: 1 }, { kind: 'DataPolicy', version: 1 }],
    })
  })

  it('mientras no se publiquen los textos legales, el registro está cerrado y no se ofrece', async () => {
    const api = conPlataforma()
    api.responder('GET', '/platform', { cuerpo: { ...PLATAFORMA, registrationOpen: false } })
    const { enrutador } = montarRuta('/registro')
    expect(await screen.findByText(/Todavía no estamos creando cuentas gratuitas/)).toBeInTheDocument()
    expect(screen.queryByLabelText('Correo')).toBeNull()
    await enrutador.navigate('/ingreso')
    expect(await screen.findByRole('heading', { name: 'Ingresa a tu cuenta' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Crea tu cuenta gratis' })).toBeNull()
  })

  it('se ingresa con el correo y se vuelve directo a lo personal', async () => {
    const api = conPlataforma()
    api.responder('POST', '/auth/login', () => {
      api.responder('GET', '/me', { cuerpo: GRATUITA })
      return { cuerpo: { session: SESION } }
    })
    const { enrutador } = montarRuta('/ingreso?volver=%2Ffinanzas%2Fpresupuestos')
    tocar('radio', 'Con mi correo')
    escribir('Correo', 'ana@correo.test')
    escribir('Clave', 'Cafetal2026x')
    tocar('button', 'Ingresar')
    await waitFor(() => expect(enrutador.state.location.pathname).toBe('/finanzas/presupuestos'))
    expect(enviado(api, '/auth/login')).toEqual({ email: 'ana@correo.test', password: 'Cafetal2026x' })
  })
})

describe('ligar el documento y unir cuentas (US3)', () => {
  it('liga el documento con el código de la entidad y sus textos', async () => {
    const api = conPlataforma(GRATUITA)
    api.responder('POST', '/me/document/start', { cuerpo: { challengeId: 'd1', channels: [{ kind: 'email', masked: 'a•••@e•••.test' }] } })
    api.responder('POST', '/me/document/send', { status: 202, cuerpo: ENVIADO })
    api.responder('POST', '/me/document/verify', { cuerpo: { linkToken: 'liga', entityName: 'Entidad Uno', legalTexts: TEXTOS.slice(0, 1) } })
    api.responder('POST', '/me/document/complete', { status: 204 })
    montarRuta('/perfil/documento')
    await screen.findByRole('heading', { name: 'Agrega tu documento' })
    escribir('Número de documento', '1010')
    tocar('button', 'Continuar')
    fireEvent.click(await screen.findByRole('button', { name: 'Enviar código' }))
    await escribirCodigo('Continuar')
    fireEvent.click(await screen.findByLabelText(/acepto términos y condiciones/i))
    tocar('button', 'Agregar mi documento')
    expect(await screen.findByText(/Ya puedes ver lo tuyo en Entidad Uno/)).toBeInTheDocument()
    expect(enviado(api, '/me/document/complete')).toEqual({ linkToken: 'liga', acceptances: [{ kind: 'Terms', version: 1 }] })
  })

  it('si el documento ya tiene cuenta, ofrece unirlas', async () => {
    const api = conPlataforma(GRATUITA)
    api.responder('POST', '/me/document/start', { cuerpo: { challengeId: 'd1', channels: [{ kind: 'email', masked: 'a•••@e•••.test' }] } })
    api.responder('POST', '/me/document/send', { status: 202, cuerpo: ENVIADO })
    api.responder('POST', '/me/document/verify', { cuerpo: { alreadyActive: true } })
    api.responder('POST', '/me/merge/start', { status: 422, cuerpo: { code: 'Canal.Clave.Incorrecta', message: 'La clave no es correcta.' } })
    api.responder('POST', '/me/merge/send', { status: 202, cuerpo: ENVIADO })
    api.responder('POST', '/me/merge/verify', { cuerpo: { session: SESION } })
    montarRuta('/perfil/documento')
    await screen.findByRole('heading', { name: 'Agrega tu documento' })
    escribir('Número de documento', '1010')
    tocar('button', 'Continuar')
    fireEvent.click(await screen.findByRole('button', { name: 'Enviar código' }))
    await escribirCodigo('Continuar')
    fireEvent.click(await screen.findByRole('link', { name: 'Unir mis cuentas' }))

    await screen.findByRole('heading', { name: 'Une tus cuentas' })
    escribir('Número de documento', '1010')
    escribir('Clave de esa cuenta', 'Cafetal2026x')
    escribir('Clave de la cuenta en la que estás', 'Errada2026x')
    tocar('button', 'Continuar')
    // Hay dos claves: se marca la que no era.
    await waitFor(() => expect(screen.getByLabelText('Clave de la cuenta en la que estás')).toBeInvalid())
    expect(screen.getByLabelText('Clave de esa cuenta')).toBeValid()
    api.responder('POST', '/me/merge/start', { cuerpo: { challengeId: 'u1', channels: [{ kind: 'email', masked: 'a•••@e•••.test' }] } })
    escribir('Clave de la cuenta en la que estás', 'Palmera2026x')
    tocar('button', 'Continuar')
    fireEvent.click(await screen.findByRole('button', { name: 'Enviar código' }))
    await escribirCodigo('Unir las dos')
    expect(await screen.findByText(/Ahora tienes una sola cuenta/)).toBeInTheDocument()
    expect(enviado(api, '/me/merge/start')).toEqual({ documentType: 'CC', documentNumber: '1010', password: 'Cafetal2026x', currentPassword: 'Palmera2026x' })
  })
})

describe('eliminar la cuenta (US7)', () => {
  it('sin sesión dice qué se borra y qué no, y cómo pedirlo', async () => {
    conPlataforma()
    montarRuta('/cuenta/eliminar')
    expect(await screen.findByRole('heading', { name: 'Qué no se borra' })).toBeInTheDocument()
    expect(await screen.findByRole('link', { name: 'Ingresar para eliminarla' })).toHaveAttribute('href', '/ingreso?volver=/cuenta/eliminar')
  })

  it('pide la clave, dice la fecha y no deja nada de la persona en memoria', async () => {
    const api = conPlataforma(GRATUITA)
    api.responder('POST', '/me/deletion', () => {
      api.responder('GET', '/me', { status: 401, cuerpo: { code: 'Canal.Sesion.Requerida', message: 'Tu sesión terminó.' } })
      return { cuerpo: { dueAt: '2027-01-06T17:00:00Z' } }
    })
    const { cliente } = montarRuta('/cuenta/eliminar')
    await screen.findByLabelText('Clave')
    tocar('button', 'Eliminar mi cuenta')
    await waitFor(() => expect(screen.getByLabelText('Clave')).toBeInvalid())
    expect(enviado(api, '/me/deletion')).toBeUndefined()
    escribir('Clave', 'Cafetal2026x')
    tocar('button', 'Eliminar mi cuenta')
    expect(await screen.findByRole('heading', { name: 'Recibimos tu solicitud' })).toBeInTheDocument()
    expect(screen.getByText('6 de enero de 2027')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('link', { name: 'Menú' })).toBeNull())
    expect(cliente.getQueryData(['perfil'])).toBeUndefined()
  })

  it('quien vuelve antes del plazo sólo puede conservarla, descargar o salir', async () => {
    const api = conPlataforma({ ...GRATUITA, deletion: { requestedAt: '2026-12-22T17:00:00Z', dueAt: '2027-01-06T17:00:00Z' } })
    api.responder('POST', '/me/deletion/cancel', () => {
      api.responder('GET', '/me', { cuerpo: GRATUITA })
      return { status: 204 }
    })
    montarRuta('/finanzas')
    expect(await screen.findByRole('heading', { name: 'Tu cuenta se va a eliminar' })).toBeInTheDocument()
    expect(api.llamadas.some((l) => l.ruta.startsWith('/finances'))).toBe(false)
    tocar('button', 'Conservar mi cuenta')
    expect(await screen.findByRole('region', { name: 'Balance del período' })).toBeInTheDocument()
  })
})
