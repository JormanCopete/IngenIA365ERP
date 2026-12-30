import { useId, useState, type FormEvent } from 'react'
import { AvisoDeError, Campo } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { nuevoIdentificador } from '../../servicios/api'
import {
  errorDe, erroresDelServicio, finanzas, useCambio, type AlertaDePresupuesto, type Catalogo, type ErroresPorCampo, type Frecuencia, type Recurrente,
} from '../../servicios/finanzas'
import { BotonDeBorrar } from './BotonDeBorrar'
import { CamposDelMovimiento } from './CamposDelMovimiento'
import { borradorNuevo, datosDe, GASTO, revisarMovimiento, type BorradorDeMovimiento } from './movimiento'
import { FRECUENCIAS } from './nombres'
import { esDia } from './periodo'

interface Borrador extends BorradorDeMovimiento {
  frequency: Frecuencia
  mode: 'auto' | 'remind'
  startsOn: string
  /** Vacía: sigue hasta que la persona lo pare. */
  endsOn: string
  isActive: boolean
}

interface Props {
  catalogo: Catalogo
  actual: Recurrente | null
  alGuardar: (alertas: AlertaDePresupuesto[]) => void
  cerrar: () => void
}

function borradorDe(r: Recurrente): Borrador {
  const { kind, amount, accountId, toAccountId, categoryId, note, frequency, mode, startsOn, endsOn, isActive } = r
  return { kind, amount, accountId, toAccountId, categoryId, note, frequency, mode, startsOn, endsOn: endsOn ?? '', isActive }
}

export function FormularioDeRecurrente({ catalogo, actual, alGuardar, cerrar }: Props) {
  const grupo = useId()
  const [id] = useState(() => actual?.id ?? nuevoIdentificador())
  const [inicial] = useState<Borrador>(() => actual ? borradorDe(actual) : {
    ...borradorNuevo(GASTO, catalogo), frequency: 'monthly', mode: 'auto', startsOn: catalogo.today, endsOn: '', isActive: true,
  })
  const [b, setB] = useState(inicial)
  const [propios, setPropios] = useState<ErroresPorCampo>({})
  const guardar = useCambio(
    (x: Borrador) => finanzas.guardarRecurrente(id, {
      ...datosDe(x), frequency: x.frequency, mode: x.mode, startsOn: x.startsOn, endsOn: x.endsOn || null, isActive: x.isActive,
    }),
    (r) => {
      alGuardar(r.budgetAlerts)
      cerrar()
    },
  )
  const borrar = useCambio(() => finanzas.quitarRecurrente(id), cerrar)
  const delServicio = erroresDelServicio(guardar.error)
  const errores = { ...delServicio, ...propios }

  const enviar = (e: FormEvent) => {
    e.preventDefault()
    const revisados = revisarMovimiento(b)
    if (!esDia(b.startsOn)) revisados.startsOn = 'Escribe una fecha válida.'
    else if (b.startsOn !== actual?.startsOn && b.startsOn < catalogo.today) {
      revisados.startsOn = 'Empieza hoy o más adelante. Lo que ya pasó regístralo como un movimiento.'
    }
    if (b.endsOn && b.endsOn < b.startsOn) revisados.endsOn = 'La última fecha es anterior a la primera.'
    setPropios(revisados)
    if (Object.keys(revisados).length === 0) guardar.mutate(b)
  }

  return (
    <IndicadorDeCarga cargando={guardar.isPending || borrar.isPending} texto="Guardando…">
      <form className="formulario" onSubmit={enviar} noValidate>
        <CamposDelMovimiento borrador={b} cambiar={setB} antes={actual ? inicial : undefined} errores={errores} catalogo={catalogo}>
          <Campo etiqueta="Se repite" error={errorDe(errores, 'frequency')}>
            {(p) => (
              <select className="campo__entrada" {...p} value={b.frequency} onChange={(e) => setB({ ...b, frequency: e.target.value as Frecuencia })}>
                {Object.entries(FRECUENCIAS).map(([valor, nombre]) => <option key={valor} value={valor}>{nombre}</option>)}
              </select>
            )}
          </Campo>
          <Campo etiqueta="Desde" error={errorDe(errores, 'startsOn')}>
            {(p) => (
              <input type="date" className="campo__entrada" {...p} min={actual?.startsOn ?? catalogo.today} value={b.startsOn}
                onChange={(e) => setB({ ...b, startsOn: e.target.value })} />
            )}
          </Campo>
          <Campo etiqueta="Hasta (opcional)" error={errorDe(errores, 'endsOn')} ayuda="Vacía, sigue hasta que tú lo pares.">
            {(p) => (
              <input type="date" className="campo__entrada" {...p} min={b.startsOn} value={b.endsOn} onChange={(e) => setB({ ...b, endsOn: e.target.value })} />
            )}
          </Campo>
          <fieldset className="opciones-juntas">
            <legend className="solo-lectores">Al llegar la fecha</legend>
            {([['auto', 'Regístralo solo'], ['remind', 'Recuérdamelo']] as const).map(([mode, nombre]) => (
              <label key={mode}>
                <input type="radio" name={grupo} checked={b.mode === mode} onChange={() => setB({ ...b, mode })} />
                <span>{nombre}</span>
              </label>
            ))}
          </fieldset>
          {actual && (
            <label className="campo--casilla">
              <input type="checkbox" checked={!b.isActive} onChange={(e) => setB({ ...b, isActive: !e.target.checked })} />
              En pausa
            </label>
          )}
        </CamposDelMovimiento>
        {Object.keys(delServicio).length === 0 && <AvisoDeError error={guardar.error} />}
        <div className="fila-de-botones acciones-de-ventana">
          <button type="submit" className="boton boton--primario" disabled={guardar.isPending}>Guardar</button>
          <button type="button" className="boton boton--enlace" onClick={cerrar}>Cancelar</button>
        </div>
      </form>
      {actual && (
        <BotonDeBorrar que="lo programado" consecuencia="Lo que ya se registró no se borra." borrar={() => borrar.mutate(undefined)}
          ocupado={borrar.isPending} error={borrar.error} />
      )}
    </IndicadorDeCarga>
  )
}
