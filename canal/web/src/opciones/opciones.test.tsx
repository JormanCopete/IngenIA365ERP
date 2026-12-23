import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { instalarApiFalsa, montarRuta, OPCIONES_DE_SIEMPRE, perfilDePrueba, type ApiFalsa } from '../pruebas/montaje'
import { tieneDibujo } from './Icono'
import { destinoDe, visibles, type Opcion } from './opciones'

const opcion = (o: Partial<Opcion>): Opcion => ({ code: 'x', kind: 'System', name: 'Opción', icon: 'link', quick: false, ...o })
const ENLACE = opcion({ code: 'enlace-1', kind: 'Link', name: 'Nuestra página', url: 'https://entidad.example/inicio', quick: true })
const PAGINA = opcion({ code: 'pagina-1', kind: 'Page', name: 'Horarios', icon: 'clock' })

/** Los de IconosDeOpciones (ERP): un ícono que se pueda escoger tiene que tener dibujo. */
const ICONOS_DEL_CATALOGO = [
  'link', 'info', 'wallet', 'card', 'receipt', 'document', 'coins', 'car', 'phone', 'mail', 'chat', 'calendar', 'clock', 'map', 'building', 'people',
  'news', 'megaphone', 'gift', 'handshake', 'heart', 'health', 'school', 'home', 'chart', 'vote', 'ticket', 'shield', 'help', 'star',
]

function conEntidad(options: Opcion[], otras: { tenantPublicId: string; displayName: string }[] = []): ApiFalsa {
  const api = instalarApiFalsa()
  api.responder('GET', '/me', { cuerpo: perfilDePrueba([{ tenantPublicId: 't1', displayName: 'Entidad Uno', options }, ...otras], 't1') })
  api.responder('GET', '/platform', { cuerpo: { public: [], personal: [] } })
  api.responder('GET', '/payables', { cuerpo: { asOf: '2026-12-21', items: [], notices: [] } })
  return api
}

const barra = () => screen.findByRole('navigation', { name: 'Accesos rápidos' })
const nombres = (dentro: HTMLElement) => within(dentro).getAllByRole('listitem').map((li) => li.textContent)

beforeEach(() => {
  vi.spyOn(console, 'warn').mockImplementation(() => undefined)
  vi.spyOn(console, 'error').mockImplementation(() => undefined)
})
afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('catálogo de opciones', () => {
  it('una opción o un tipo que esta versión no conoce se ignora (FR-020)', () => {
    const lista = [opcion({ code: 'events' }), opcion({ kind: 'Hologram' }), ENLACE, opcion({ code: 'pay' })]
    expect(visibles(lista, 'entidad').map((o) => o.code)).toEqual(['enlace-1', 'pay'])
  })

  it('las del sistema son de la entidad: en la zona de la plataforma no se abren', () => {
    expect(destinoDe(opcion({ code: 'pay' }), 'plataforma')).toBeNull()
    expect(destinoDe(PAGINA, 'plataforma')).toEqual({ tipo: 'ruta', ruta: '/informacion/pagina-1' })
    expect(destinoDe(PAGINA, 'entidad')).toEqual({ tipo: 'ruta', ruta: '/cooperativa/informacion/pagina-1' })
  })

  it.each(['http://entidad.example', 'javascript:alert(1)', 'https://banco@otro.example', 'no es una dirección', null])(
    'no abre el enlace %s',
    (url) => {
      expect(destinoDe({ ...ENLACE, url }, 'entidad')).toBeNull()
    },
  )

  it.each(ICONOS_DEL_CATALOGO)('el ícono %s tiene dibujo', (nombre) => {
    expect(tieneDibujo(nombre)).toBe(true)
  })
})

describe('lo que ve el asociado (US2)', () => {
  it('ve las opciones con el nombre y el orden de su entidad, y los accesos rápidos en la barra', async () => {
    conEntidad([
      opcion({ code: 'payments', name: 'Historial', icon: 'receipt', quick: true }),
      opcion({ code: 'pay', name: 'Pagar mis cuotas', icon: 'card', quick: true }),
      opcion({ code: 'credit', name: 'Pedir un crédito', icon: 'coins' }),
    ])
    montarRuta('/menu')
    const menu = within(await screen.findByRole('main'))
    expect(await menu.findByRole('heading', { name: 'Entidad Uno' })).toBeInTheDocument()
    expect(nombres(menu.getAllByRole('list')[0] as HTMLElement)).toEqual(['Historial', 'Pagar mis cuotas', 'Pedir un crédito'])
    expect(within(await barra()).getAllByRole('link').map((a) => a.textContent)).toEqual(['Inicio', 'Historial', 'Pagar mis cuotas', 'Menú'])
  })

  it('la barra lleva a lo sumo tres accesos', async () => {
    conEntidad(OPCIONES_DE_SIEMPRE)
    montarRuta('/menu')
    expect(within(await barra()).getAllByRole('link')).toHaveLength(5)
  })

  it('sin la opción de productos no los consulta', async () => {
    const api = conEntidad([opcion({ code: 'documents', name: 'Extractos', icon: 'document' })])
    montarRuta('/cooperativa')
    expect(await screen.findByRole('link', { name: 'Extractos' })).toHaveAttribute('href', '/cooperativa/documentos')
    expect(api.llamadas.map((l) => l.ruta)).not.toContain('/payables')
  })

  it.each([
    ['/cooperativa/pagar', 'pay'],
    ['/cooperativa/productos', 'products'],
    ['/cooperativa/documentos', 'documents'],
    ['/cooperativa/credito', 'credit'],
    ['/cooperativa/servicios', 'vehicle-services'],
  ])('escribir %s con «%s» apagada no la abre (FR-015)', async (ruta, codigo) => {
    const api = conEntidad(OPCIONES_DE_SIEMPRE.filter((o) => o.code !== codigo))
    montarRuta(ruta)
    expect(await screen.findByRole('heading', { name: 'Esta opción no está disponible' })).toBeInTheDocument()
    expect(api.llamadas.map((l) => l.ruta).filter((r) => r !== '/me')).toEqual([])
  })

  it('sin «Pagar», los productos son sólo de consulta', async () => {
    const api = conEntidad(OPCIONES_DE_SIEMPRE.filter((o) => o.code !== 'pay'))
    api.responder('GET', '/payables', {
      cuerpo: {
        asOf: '2026-12-21', notices: [],
        items: [{
          conceptKey: 'LOAN:1', kind: 'Loan', lineCode: 'L', description: 'Crédito 1', productPublicId: 'p1', productNumber: '1', balance: 100, pastDue: 0,
          defaultInterest: 0, cycleInstallment: 10, dueToday: 10, payoffAmount: null, nextDueDate: null, daysPastDue: 0, destinationPublicId: 'd1',
          payable: true, modes: { due: true, partial: null, prepayment: null, payoff: false }, canCombine: true, installment: null, blockReasons: [],
        }],
      },
    })
    montarRuta('/cooperativa/conceptos/LOAN%3A1')
    expect(await screen.findByText(/es sólo de consulta/)).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Pagar este producto' })).not.toBeInTheDocument()
  })

  it('si la entidad apaga la opción mientras se usa, el menú se actualiza', async () => {
    const api = conEntidad(OPCIONES_DE_SIEMPRE)
    api.responder('GET', '/documents', () => {
      api.responder('GET', '/me', {
        cuerpo: perfilDePrueba([{ tenantPublicId: 't1', displayName: 'Entidad Uno', options: OPCIONES_DE_SIEMPRE.filter((o) => o.code !== 'documents') }], 't1'),
      })
      return { status: 403, cuerpo: { code: 'Canal.Opcion.NoDisponible', message: 'Esta opción no está disponible en tu entidad.' } }
    })
    montarRuta('/cooperativa/documentos')
    expect(await screen.findByRole('heading', { name: 'Esta opción no está disponible' })).toBeInTheDocument()
  })

  it('una entidad sin opciones lo dice', async () => {
    conEntidad([])
    montarRuta('/cooperativa')
    expect(await screen.findByText(/todavía no tiene opciones encendidas/)).toBeInTheDocument()
  })

  it('con varias entidades deja cambiar desde el encabezado; con una, no', async () => {
    conEntidad(OPCIONES_DE_SIEMPRE, [{ tenantPublicId: 't2', displayName: 'Entidad Dos' }])
    montarRuta('/menu')
    expect(await screen.findByRole('link', { name: 'Cambiar de entidad' })).toHaveAttribute('href', '/cooperativas')
  })
})

describe('enlaces y páginas propias (US2.5)', () => {
  it('un enlace avisa que se sale y a qué dominio, y sólo entonces lo abre', async () => {
    const abrir = vi.spyOn(window, 'open').mockReturnValue(null)
    conEntidad([ENLACE])
    montarRuta('/menu')
    const enElMenu = () => within(screen.getByRole('main')).findByRole('button', { name: /Nuestra página/ })
    fireEvent.click(await enElMenu())
    const aviso = await screen.findByRole('dialog', { name: 'Vas a salir de Cuenta365' })
    expect(aviso).toHaveTextContent('entidad.example')
    expect(abrir).not.toHaveBeenCalled()

    fireEvent.click(within(aviso).getByRole('button', { name: 'Quedarme aquí' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(abrir).not.toHaveBeenCalled()

    fireEvent.click(await enElMenu())
    fireEvent.click(await screen.findByRole('button', { name: 'Continuar' }))
    await waitFor(() => expect(abrir).toHaveBeenCalledWith('https://entidad.example/inicio', '_blank', 'noopener,noreferrer'))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })

  it('una página de la entidad se dibuja con su formato, sin interpretar HTML', async () => {
    const api = conEntidad([PAGINA])
    api.responder('GET', '/pages/pagina-1', {
      cuerpo: {
        code: 'pagina-1', name: 'Horarios',
        content: '# Oficina\nAbrimos de **8 a 5**.\n\n- Lunes\n- Martes\n\n1. Llega\n2. Toma turno\n\n<img src=x onerror=alert(1)>\n\n[Mapa](https://mapas.example/x) y [malo](http://otro.example)',
      },
    })
    montarRuta('/cooperativa/informacion/pagina-1')
    expect(await screen.findByRole('heading', { level: 1, name: 'Horarios' })).toBeInTheDocument()
    const texto = document.querySelector('.texto-con-formato') as HTMLElement
    expect(within(texto).getByRole('heading', { level: 2, name: 'Oficina' })).toBeInTheDocument()
    expect(within(texto).getByText('8 a 5').tagName).toBe('STRONG')
    expect(within(texto).getAllByRole('listitem').map((li) => li.textContent)).toEqual(['Lunes', 'Martes', 'Llega', 'Toma turno'])
    expect(texto.querySelector('img')).toBeNull()
    expect(texto).toHaveTextContent('<img src=x onerror=alert(1)>')
    expect(texto).toHaveTextContent('[malo](http://otro.example)')
    fireEvent.click(within(texto).getByRole('button', { name: 'Mapa' }))
    expect(await screen.findByRole('dialog')).toHaveTextContent('mapas.example')
  })
})

describe('zona pública y zona personal', () => {
  const publica = { public: [{ ...PAGINA, name: 'Quiénes somos' }, ENLACE, opcion({ code: 'pay' })], personal: [{ ...PAGINA, name: 'Educación financiera' }] }

  it('sin ingresar muestra lo que la plataforma publica y cómo entrar', async () => {
    const api = instalarApiFalsa()
    api.responder('GET', '/platform', { cuerpo: publica })
    montarRuta('/')
    expect(await screen.findByRole('link', { name: 'Quiénes somos' })).toHaveAttribute('href', '/informacion/pagina-1')
    expect(screen.getByRole('link', { name: 'Ingresa con tu documento' })).toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Accesos rápidos' })).not.toBeInTheDocument()
  })

  it('con la sesión abierta, el inicio sigue a la entidad', async () => {
    conEntidad(OPCIONES_DE_SIEMPRE)
    const { enrutador } = montarRuta('/')
    await waitFor(() => expect(enrutador.state.location.pathname).toBe('/cooperativa'))
  })

  it('quien no tiene entidades llega a su zona personal, no a un error (US1.6)', async () => {
    const api = instalarApiFalsa()
    api.responder('GET', '/me', { cuerpo: perfilDePrueba([]) })
    api.responder('GET', '/platform', { cuerpo: publica })
    const { enrutador } = montarRuta('/cooperativa')
    await waitFor(() => expect(enrutador.state.location.pathname).toBe('/personal'))
    expect(await screen.findByRole('heading', { name: 'Hola, Ana' })).toBeInTheDocument()
    expect(await screen.findByRole('link', { name: 'Educación financiera' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Mi perfil' })).toBeInTheDocument()
  })
})
