import { tieneDibujo } from '../../opciones/Icono'
import { COLORES, FinanzasFalsas, ICONOS } from '../../pruebas/finanzasFalsas'
import { ErrorDelCanal } from '../../servicios/api'
import { erroresDelServicio, type Catalogo } from '../../servicios/finanzas'
import { estadoDelPresupuesto } from './MedidorDePresupuesto'
import { borradorNuevo, cambiarClaseDe, datosDe, revisarFecha, revisarMovimiento } from './movimiento'
import { estiloDelColor, nombreDelColor, nombreDelIcono, textoDeLaAlerta } from './nombres'
import {
  cambiarClase, diaCorto, escribirPeriodo, leerPeriodo, nombreDelPeriodo, periodoQueContiene, periodoVecino, type Periodo,
} from './periodo'
import { escribirValor, leerValor, leerValorPegado, posicionDelCursor } from './valor'

const HOY = '2026-12-22' // martes
const leer = (texto: string) => leerPeriodo(new URLSearchParams(texto), HOY)
const fechas = (p: Periodo | null) => p && [p.desde, p.hasta]

describe('períodos', () => {
  it.each([
    ['dia', '2026-12-22', '2026-12-22'],
    ['semana', '2026-12-21', '2026-12-27'], // empieza el lunes
    ['mes', '2026-12-01', '2026-12-31'],
    ['ano', '2026-01-01', '2026-12-31'],
  ] as const)('%s que contiene el 22 de diciembre', (clase, desde, hasta) => {
    expect(periodoQueContiene(clase, HOY)).toEqual({ clase, desde, hasta })
  })

  it('el domingo es el último día de su semana y febrero termina cuando es', () => {
    expect(fechas(periodoQueContiene('semana', '2026-12-27'))).toEqual(['2026-12-21', '2026-12-27'])
    expect(fechas(periodoQueContiene('mes', '2028-02-10'))).toEqual(['2028-02-01', '2028-02-29'])
  })

  it('va al anterior cruzando el año y no pasa de hoy ni de antes del primer día', () => {
    const enero = periodoQueContiene('mes', '2026-01-15')
    expect(fechas(periodoVecino(enero, -1, HOY))).toEqual(['2025-12-01', '2025-12-31'])
    expect(periodoVecino(periodoQueContiene('mes', HOY), 1, HOY)).toBeNull()
    expect(periodoVecino(periodoQueContiene('ano', '2000-05-01'), -1, HOY)).toBeNull()
    expect(periodoVecino({ clase: 'todo' }, -1, HOY)).toBeNull()
  })

  it('lo que la dirección no dice bien es el mes de hoy', () => {
    const mes = periodoQueContiene('mes', HOY)
    expect(leer('')).toEqual(mes)
    expect(leer('ver=lustro&desde=2026-02-31')).toEqual(mes)
    expect(leer('ver=mes&desde=2027-05-01')).toEqual(mes)
    expect(leer('ver=rango&desde=x')).toEqual({ clase: 'rango', desde: '2026-12-01', hasta: HOY })
  })

  it('se lee lo mismo que se escribe', () => {
    for (const p of [leer('ver=semana&desde=2026-11-04'), leer('ver=todo'), leer('ver=rango&desde=2026-01-15&hasta=2026-03-10')]) {
      expect(leerPeriodo(new URLSearchParams(escribirPeriodo(p)), HOY)).toEqual(p)
    }
  })

  it('al cambiar de clase se sigue mirando lo mismo', () => {
    const noviembre = periodoQueContiene('mes', '2026-11-10')
    expect(fechas(cambiarClase(noviembre, 'rango', HOY))).toEqual(['2026-11-01', '2026-11-30'])
    expect(fechas(cambiarClase(periodoQueContiene('mes', HOY), 'rango', HOY))).toEqual(['2026-12-01', HOY])
    expect(fechas(cambiarClase(periodoQueContiene('mes', HOY), 'dia', HOY))).toEqual([HOY, HOY])
    expect(cambiarClase(noviembre, 'todo', HOY)).toEqual({ clase: 'todo' })
  })

  it('se nombran como los diría una persona', () => {
    const nombre = (desde: string, hasta: string) => nombreDelPeriodo({ clase: 'rango', desde, hasta }, HOY)
    expect(nombreDelPeriodo(periodoQueContiene('dia', '2026-12-21'), HOY)).toBe('Ayer')
    expect(nombreDelPeriodo(periodoQueContiene('mes', HOY), HOY)).toBe('diciembre de 2026')
    expect(nombre('2026-12-01', '2026-12-31')).toBe('1 al 31 de diciembre de 2026')
    expect(nombre('2026-11-30', '2026-12-06')).toBe('30 de noviembre al 6 de diciembre de 2026')
    expect(nombre('2025-12-29', '2026-01-04')).toBe('29 de diciembre de 2025 al 4 de enero de 2026')
    expect(nombre('2026-12-05', '2026-12-05')).toBe('5 de diciembre de 2026')
  })

  it('en un renglón la fecha va corta, y con el año si es otro', () => {
    expect(diaCorto(HOY, HOY)).toBe('Hoy')
    expect(diaCorto('2026-12-19', HOY)).toBe('19 dic')
    expect(diaCorto('2025-12-19', HOY)).toBe('19 dic 2025')
  })
})

describe('el valor mientras se escribe', () => {
  it('sólo cuentan los dígitos, y hasta el máximo del servicio', () => {
    expect(leerValor('1.250.000')).toBe(1_250_000)
    expect(leerValor('$ 12a')).toBe(12)
    expect(leerValor('')).toBeNull()
    expect(leerValor('9999999999999999')).toBe(999_999_999_999)
    expect(escribirValor(1250000)).toBe('1.250.000')
  })

  it.each([['$1.250.000,50', 1_250_000], ['1,250,000.50', 1_250_000], ['1250000', 1_250_000], ['48.500', 48_500], ['nada', null]])(
    'pegar %s da %s',
    (texto, valor) => {
      expect(leerValorPegado(texto)).toBe(valor)
    },
  )

  it('el cursor queda con los mismos dígitos a su derecha', () => {
    expect(posicionDelCursor('1.250.000', 0)).toBe(9)
    expect(posicionDelCursor('1.250.000', 3)).toBe(6)
    expect(posicionDelCursor('1.250.000', 7)).toBe(0)
  })
})

describe('un movimiento', () => {
  const catalogo = new FinanzasFalsas(HOY).atender('GET', '/finances/catalog', new URLSearchParams(), null) as Catalogo
  const gasto = { ...borradorNuevo('expense', catalogo), amount: 48_500, categoryId: 'mercado' }

  it('uno nuevo sale de la cuenta predeterminada y sólo le faltan el valor y la categoría', () => {
    const nuevo = borradorNuevo('expense', catalogo)
    expect(nuevo.accountId).toBe('efectivo')
    expect(Object.keys(revisarMovimiento(nuevo))).toEqual(['amount', 'categoryId'])
    expect(revisarMovimiento(gasto)).toEqual({})
  })

  it('al pasarlo a ingreso no queda la categoría del gasto', () => {
    expect(cambiarClaseDe(gasto, 'income')).toMatchObject({ kind: 'income', categoryId: null, amount: 48_500 })
  })

  it('un traslado va a otra cuenta y no lleva categoría', () => {
    const traslado = { ...gasto, kind: 'transfer' as const, toAccountId: 'efectivo' }
    expect(Object.keys(revisarMovimiento(traslado))).toEqual(['toAccountId'])
    expect(datosDe({ ...traslado, toAccountId: 'banco', note: '  ahorro ' })).toMatchObject({ toAccountId: 'banco', categoryId: null, note: 'ahorro' })
  })

  it('no se registra en el futuro ni en una fecha que no existe', () => {
    expect(revisarFecha(HOY, HOY)).toEqual({})
    expect(revisarFecha('2026-12-23', HOY).date).toMatch(/Recurrentes/)
    expect(revisarFecha('2026-02-30', HOY).date).toBe('Escribe una fecha válida.')
    expect(revisarFecha('1999-12-31', HOY).date).toBe('Escribe una fecha válida.')
  })

  it('el problema que diga el servicio va al campo que nombra', () => {
    const e = new ErrorDelCanal({ status: 422, code: 'Canal.Finanzas.Invalido', message: 'La nota es demasiado larga.', data: { campo: 'note' } })
    expect(erroresDelServicio(e)).toEqual({ note: 'La nota es demasiado larga.' })
    expect(erroresDelServicio(new ErrorDelCanal({ status: 500, code: 'X', message: 'Algo falló.' }))).toEqual({})
  })

  it('avisa cómo va el presupuesto', () => {
    expect(textoDeLaAlerta({ budgetId: 'p', categoryId: 'mercado', percent: 82 }, catalogo)).toBe('Vas en 82 % del presupuesto de «Mercado».')
    expect(textoDeLaAlerta({ budgetId: 'p', categoryId: null, percent: 104 }, catalogo)).toBe('Te pasaste del presupuesto de «Todos mis gastos»: vas en 104 %.')
  })
})

it.each([[799, 'bien'], [800, 'cerca'], [1000, 'cerca'], [1001, 'pasado']] as const)('con %i de 1000 y aviso al 80 %% el presupuesto va %s', (spent, estado) => {
  expect(estadoDelPresupuesto({ spent, amount: 1000, alertPercent: 80 })).toBe(estado)
})

describe('lo que se puede escoger', () => {
  it.each(ICONOS)('el ícono %s tiene dibujo y nombre', (icono) => {
    expect(tieneDibujo(icono)).toBe(true)
    expect(nombreDelIcono(icono)).not.toBe(icono)
  })
  it.each(COLORES)('el color %s tiene nombre y estilo', (color) => {
    expect(nombreDelColor(color)).not.toBe(color)
    expect(estiloDelColor(color)).toEqual({ '--color-categoria': `var(--categoria-${color})` })
  })
  it('un color que esta versión no conoce se ve gris', () => {
    expect(estiloDelColor('turquesa')).toEqual({ '--color-categoria': 'var(--categoria-gray)' })
  })
})
