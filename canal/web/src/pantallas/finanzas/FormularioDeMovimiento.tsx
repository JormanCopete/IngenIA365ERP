import { useState, type FormEvent } from 'react'
import { AvisoDeError, Campo } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { nuevoIdentificador } from '../../servicios/api'
import {
  errorDe, erroresDelServicio, finanzas, PRIMER_DIA, useCambio, type AlertaDePresupuesto, type Catalogo, type ErroresPorCampo,
} from '../../servicios/finanzas'
import { BotonDeBorrar } from './BotonDeBorrar'
import { CamposDelMovimiento } from './CamposDelMovimiento'
import { datosDe, revisarFecha, revisarMovimiento, type BorradorDeMovimiento } from './movimiento'

export interface MovimientoPorEscribir extends BorradorDeMovimiento {
  date: string
}

interface Props {
  catalogo: Catalogo
  inicial: MovimientoPorEscribir
  /** El que se está cambiando; sin él, es nuevo. */
  id?: string | undefined
  alGuardar: (alertas: AlertaDePresupuesto[]) => void
  cerrar: () => void
}

/** US4 (FR-021): registrar o corregir un movimiento. Uno nuevo se guarda con cuatro toques: la clase, el valor, la categoría y Guardar. */
export function FormularioDeMovimiento({ catalogo, inicial, id, alGuardar, cerrar }: Props) {
  // El identificador nace con el formulario: tocar Guardar dos veces, o reintentar sin señal, no registra dos gastos.
  const [propio] = useState(() => id ?? nuevoIdentificador())
  const [borrador, setBorrador] = useState(inicial)
  const [propios, setPropios] = useState<ErroresPorCampo>({})
  const guardar = useCambio(
    (b: MovimientoPorEscribir) => finanzas.guardarMovimiento(propio, { ...datosDe(b), date: b.date }),
    (r) => {
      alGuardar(r.budgetAlerts)
      cerrar()
    },
  )
  const borrar = useCambio(() => finanzas.quitarMovimiento(propio), cerrar)
  const delServicio = erroresDelServicio(guardar.error)
  const errores = { ...delServicio, ...propios }

  const enviar = (e: FormEvent) => {
    e.preventDefault()
    const revisados = { ...revisarMovimiento(borrador), ...revisarFecha(borrador.date, catalogo.today) }
    setPropios(revisados)
    if (Object.keys(revisados).length === 0) guardar.mutate(borrador)
  }

  return (
    <IndicadorDeCarga cargando={guardar.isPending || borrar.isPending} texto="Guardando…">
      <form className="formulario" onSubmit={enviar} noValidate>
        <CamposDelMovimiento borrador={borrador} cambiar={setBorrador} antes={id ? inicial : undefined} errores={errores} catalogo={catalogo}>
          <Campo etiqueta="Fecha" error={errorDe(errores, 'date')}>
            {(p) => (
              <input type="date" className="campo__entrada" {...p} min={PRIMER_DIA} max={catalogo.today} value={borrador.date}
                onChange={(e) => setBorrador({ ...borrador, date: e.target.value })} />
            )}
          </Campo>
        </CamposDelMovimiento>
        {Object.keys(delServicio).length === 0 && <AvisoDeError error={guardar.error} />}
        <div className="fila-de-botones acciones-de-ventana">
          <button type="submit" className="boton boton--primario" disabled={guardar.isPending}>Guardar</button>
          <button type="button" className="boton boton--enlace" onClick={cerrar}>Cancelar</button>
        </div>
      </form>
      {id && <BotonDeBorrar que="este movimiento" borrar={() => borrar.mutate(undefined)} ocupado={borrar.isPending} error={borrar.error} />}
    </IndicadorDeCarga>
  )
}
