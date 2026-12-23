// Mis finanzas de mentira (feature 039, contracts/finanzas.md): guarda lo que la persona registra y suma como el servicio. La usan las pruebas de
// pantallas y el canal falso de Playwright.

interface Registro { [campo: string]: unknown }
interface Movimiento extends Registro {
  id: string; kind: string; amount: number; date: string; accountId: string; toAccountId: string | null; categoryId: string | null; note: string
}

const CATEGORIAS = [
  ['mercado', 'expense', 'Mercado', 'cart', 'green'], ['restaurantes', 'expense', 'Restaurantes', 'restaurant', 'orange'],
  ['transporte', 'expense', 'Transporte', 'bus', 'blue'], ['vivienda', 'expense', 'Vivienda', 'home', 'violet'],
  ['servicios', 'expense', 'Servicios públicos', 'bulb', 'yellow'], ['telefono', 'expense', 'Teléfono e internet', 'phone', 'aqua'],
  ['salud', 'expense', 'Salud', 'health', 'red'], ['educacion', 'expense', 'Educación', 'school', 'blue'],
  ['ropa', 'expense', 'Ropa', 'shirt', 'magenta'], ['diversion', 'expense', 'Diversión', 'film', 'violet'],
  ['deudas', 'expense', 'Créditos y deudas', 'card', 'red'], ['otros-gastos', 'expense', 'Otros gastos', 'dots', 'gray'],
  ['salario', 'income', 'Salario', 'briefcase', 'green'], ['negocio', 'income', 'Negocio', 'building', 'blue'],
  ['otros-ingresos', 'income', 'Otros ingresos', 'dots', 'gray'],
].map(([id, kind, name, icon, color]) => ({ id, kind, name, icon, color, archived: false }))
/** Las listas cerradas de internal/finanzas/iniciales.go: lo que se pueda escoger tiene que tener dibujo, color y nombre. */
export const ICONOS = ['cart', 'restaurant', 'coffee', 'bus', 'fuel', 'car', 'home', 'key', 'bulb', 'phone', 'tools', 'health', 'school', 'shirt', 'scissors',
  'dumbbell', 'film', 'plane', 'paw', 'baby', 'people', 'gift', 'heart', 'shield', 'document', 'card', 'piggy', 'briefcase', 'laptop', 'building', 'tag',
  'coins', 'wallet', 'star', 'dots']
export const COLORES = ['blue', 'aqua', 'green', 'yellow', 'orange', 'red', 'magenta', 'violet', 'gray']

export class FinanzasFalsas {
  readonly hoy: string
  movimientos: Movimiento[] = []
  private readonly tablas: Record<string, Registro[]> = {
    accounts: [{ id: 'efectivo', name: 'Efectivo', kind: 'cash', openingBalance: 0, includeInBalance: true, isDefault: true, archived: false }],
    categories: CATEGORIAS,
    budgets: [],
    recurrences: [],
  }

  constructor(hoy = new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Bogota' }).format(new Date())) {
    this.hoy = hoy
  }

  poner(tabla: 'accounts' | 'budgets' | 'recurrences', filas: Registro[]) {
    this.tablas[tabla]?.push(...filas)
  }

  /** Movimientos de estos días: `dias` atrás desde hoy. */
  registrar(...filas: { dias: number; kind: string; amount: number; categoryId: string; note?: string }[]) {
    for (const [i, { dias, ...f }] of filas.entries()) {
      const d = new Date(`${this.hoy}T00:00:00Z`)
      d.setUTCDate(d.getUTCDate() - dias)
      this.movimientos.push({ id: `m${this.movimientos.length}-${i}`, accountId: 'efectivo', toAccountId: null, note: '', date: d.toISOString().slice(0, 10), ...f })
    }
  }

  /** La respuesta a una petición de `/finances/*`; `undefined` es 204 y nulo es que no la conoce. */
  atender(metodo: string, ruta: string, busca: URLSearchParams, cuerpo: Registro | null): object | undefined | null {
    const [, , tabla = '', id = ''] = ruta.split('/')
    const filas = this.tablas[tabla]
    if (metodo === 'GET') {
      if (tabla === 'catalog') {
        return { accounts: this.cuentas(), categories: this.tablas.categories, icons: ICONOS, colors: COLORES, today: this.hoy }
      }
      if (tabla === 'summary') return this.resumen(busca)
      if (tabla === 'entries') return { entries: this.lista(busca), cursor: '' }
      if (tabla === 'budgets') return { budgets: this.presupuestos() }
      if (tabla === 'recurrences') return { recurrences: filas }
      return null
    }
    if (tabla === 'entries') {
      this.movimientos = this.movimientos.filter((m) => m.id !== id)
      if (metodo === 'DELETE') return undefined
      this.movimientos.push({ ...(cuerpo as Movimiento), id })
      const pasados = this.presupuestos().filter((p) => p.spent * 100 >= p.amount * p.alertPercent && (p.categoryId === null || p.categoryId === cuerpo?.categoryId))
      return { budgetAlerts: pasados.map((p) => ({ budgetId: p.id, categoryId: p.categoryId, percent: Math.floor((p.spent * 100) / p.amount) })) }
    }
    if (!filas) return null
    const donde = filas.findIndex((f) => f.id === id)
    if (metodo === 'DELETE') {
      filas.splice(donde, 1)
      return undefined
    }
    const fila = tabla === 'recurrences' ? { ...cuerpo, id, nextOn: cuerpo?.startsOn } : { ...cuerpo, id }
    if (donde >= 0) filas[donde] = fila
    else filas.push(fila)
    return tabla === 'recurrences' ? { budgetAlerts: [] } : undefined
  }

  private cuentas() {
    return (this.tablas.accounts ?? []).map((c) => ({
      ...c,
      balance: this.movimientos.reduce((s, m) => {
        if (m.kind === 'transfer') return s + (m.toAccountId === c.id ? m.amount : 0) - (m.accountId === c.id ? m.amount : 0)
        return m.accountId === c.id ? s + (m.kind === 'income' ? m.amount : -m.amount) : s
      }, c.openingBalance as number),
    }))
  }

  private lista(busca: URLSearchParams) {
    const [desde, hasta, clase, cuenta, categoria, q] = ['from', 'to', 'kind', 'account', 'category', 'q'].map((n) => busca.get(n) ?? '')
    return this.movimientos
      .filter((m) => (!desde || m.date >= desde) && (!hasta || m.date <= hasta) && (!clase || m.kind === clase) && (!categoria || m.categoryId === categoria)
        && (!cuenta || m.accountId === cuenta || m.toAccountId === cuenta) && (!q || m.note.toLowerCase().includes(q.toLowerCase())))
      .map((m) => ({ recurrenceId: null, counts: m.kind !== 'transfer', ...m }))
      .sort((a, b) => b.date.localeCompare(a.date))
  }

  private resumen(busca: URLSearchParams) {
    const lista = this.lista(new URLSearchParams([...busca].filter(([n]) => n === 'from' || n === 'to')))
    const partes = new Map<string, { categoryId: string; kind: string; total: number; count: number }>()
    for (const m of lista) {
      if (m.categoryId === null) continue
      const p = partes.get(m.categoryId) ?? { categoryId: m.categoryId, kind: m.kind, total: 0, count: 0 }
      partes.set(m.categoryId, { ...p, total: p.total + m.amount, count: p.count + 1 })
    }
    const suma = (clase: string) => [...partes.values()].filter((p) => p.kind === clase).reduce((s, p) => s + p.total, 0)
    const [income, expense] = [suma('income'), suma('expense')]
    return {
      income, expense, balance: income - expense, categories: [...partes.values()], accountsBalance: this.cuentas().reduce((s, c) => s + c.balance, 0),
      recent: lista.slice(0, 10), budgets: this.presupuestos(),
    }
  }

  private presupuestos() {
    const mes = this.hoy.slice(0, 7)
    const [a = 0, m = 0] = mes.split('-').map(Number)
    const hasta = `${mes}-${new Date(Date.UTC(a, m, 0)).getUTCDate()}`
    return (this.tablas.budgets ?? []).map((p) => ({
      id: p.id as string, categoryId: p.categoryId as string | null, period: p.period, amount: p.amount as number, alertPercent: p.alertPercent as number,
      from: `${mes}-01`, to: hasta,
      spent: this.movimientos.filter((x) => x.kind === 'expense' && x.date.startsWith(mes) && (p.categoryId === null || x.categoryId === p.categoryId))
        .reduce((s, x) => s + x.amount, 0),
    }))
  }
}
