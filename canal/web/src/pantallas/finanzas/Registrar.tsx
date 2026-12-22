import { useState } from 'react'
import { Ventana } from '../../componentes/Ventana'
import { Icono } from '../../opciones/Icono'
import type { AlertaDePresupuesto, Catalogo, Movimiento } from '../../servicios/finanzas'
import { FormularioDeMovimiento, type MovimientoPorEscribir } from './FormularioDeMovimiento'
import { borradorNuevo, GASTO, INGRESO } from './movimiento'
import { textoDeLaAlerta } from './nombres'

/** Lo que está abierto en la ventana: uno nuevo o uno ya registrado. */
export interface Abierto {
  id?: string | undefined
  inicial: MovimientoPorEscribir
}

export function editar(m: Movimiento): Abierto {
  const { id, kind, amount, accountId, toAccountId, categoryId, note, date } = m
  return { id, inicial: { kind, amount, accountId, toAccountId, categoryId, note, date } }
}

/** Abrir, guardar y avisar: lo que comparten el tablero, los movimientos y los recurrentes. */
export function useRegistro(catalogo: Catalogo | undefined) {
  const [abierto, setAbierto] = useState<Abierto | null>(null)
  const [alertas, setAlertas] = useState<AlertaDePresupuesto[]>([])
  return {
    abrir: (a: Abierto) => {
      setAlertas([])
      setAbierto(a)
    },
    avisar: setAlertas,
    ventana: abierto && catalogo && (
      <Ventana titulo={abierto.id ? 'Cambiar el movimiento' : 'Registrar'} alCerrar={() => setAbierto(null)}>
        {(cerrar) => <FormularioDeMovimiento catalogo={catalogo} inicial={abierto.inicial} id={abierto.id} alGuardar={setAlertas} cerrar={cerrar} />}
      </Ventana>
    ),
    avisos: catalogo && alertas.length > 0 && (
      <div className="aviso aviso--advertencia" role="status">
        {alertas.map((a) => <p key={a.budgetId}>{textoDeLaAlerta(a, catalogo)}</p>)}
      </div>
    ),
  }
}

/** Los dos de siempre; el traslado se escoge adentro. */
export function BotonesDeRegistro({ catalogo, abrir }: { catalogo: Catalogo; abrir: (a: Abierto) => void }) {
  const nuevo = (clase: typeof GASTO | typeof INGRESO) => abrir({ inicial: { ...borradorNuevo(clase, catalogo), date: catalogo.today } })
  return (
    <p className="registrar">
      <button type="button" className="boton boton--primario" onClick={() => nuevo(GASTO)}>
        <Icono nombre="minus" /> Gasto
      </button>
      <button type="button" className="boton boton--secundario" onClick={() => nuevo(INGRESO)}>
        <Icono nombre="plus" /> Ingreso
      </button>
    </p>
  )
}
