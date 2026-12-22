import { useState, type FormEvent } from 'react'
import { AvisoDeError, Campo } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { nuevoIdentificador } from '../../servicios/api'
import { errorDe, erroresDelServicio, finanzas, useCambio, type ClaseDeCuenta, type CuentaPropia, type ErroresPorCampo } from '../../servicios/finanzas'
import { BotonDeBorrar } from './BotonDeBorrar'
import { CampoDeValor } from './CampoDeValor'
import { CLASES_DE_CUENTA } from './nombres'

const LARGO_DEL_NOMBRE = 60

/** El saldo inicial se escribe siempre en positivo: si es lo que se debe, se marca. El saldo de hoy lo calcula el servicio. */
export function FormularioDeCuenta({ actual, cerrar }: { actual: CuentaPropia | null; cerrar: () => void }) {
  const [id] = useState(() => actual?.id ?? nuevoIdentificador())
  const [name, setName] = useState(actual?.name ?? '')
  const [kind, setKind] = useState<ClaseDeCuenta>(actual?.kind ?? 'bank')
  const [saldo, setSaldo] = useState<number | null>(actual ? Math.abs(actual.openingBalance) : null)
  const [debe, setDebe] = useState((actual?.openingBalance ?? 0) < 0)
  const [suma, setSuma] = useState(actual?.includeInBalance ?? true)
  const [predeterminada, setPredeterminada] = useState(actual?.isDefault ?? false)
  const [archivada, setArchivada] = useState(actual?.archived ?? false)
  const [propios, setPropios] = useState<ErroresPorCampo>({})
  const guardar = useCambio(() => finanzas.guardarCuenta(id, {
    name: name.trim(), kind, openingBalance: saldo ? (debe ? -saldo : saldo) : 0, includeInBalance: suma, isDefault: predeterminada, archived: archivada,
  }), cerrar)
  const borrar = useCambio(() => finanzas.quitarCuenta(id), cerrar)
  const delServicio = erroresDelServicio(guardar.error)
  const errores = { ...delServicio, ...propios }
  // Los de una casilla no tienen dónde ir: se dicen arriba de los botones.
  const enUnCampo = ['name', 'kind', 'openingBalance'].some((c) => c in delServicio)

  const enviar = (e: FormEvent) => {
    e.preventDefault()
    const revisados: ErroresPorCampo = name.trim() ? {} : { name: 'Escribe un nombre.' }
    setPropios(revisados)
    if (!revisados.name) guardar.mutate(undefined)
  }

  return (
    <IndicadorDeCarga cargando={guardar.isPending || borrar.isPending} texto="Guardando…">
      <form className="formulario" onSubmit={enviar} noValidate>
        <Campo etiqueta="Nombre" error={errorDe(errores, 'name')} ayuda="No escribas el número de la cuenta ni el de la tarjeta: aquí no hacen falta.">
          {(p) => <input className="campo__entrada" data-foco="" {...p} maxLength={LARGO_DEL_NOMBRE} value={name} onChange={(e) => setName(e.target.value)} />}
        </Campo>
        <Campo etiqueta="Clase" error={errorDe(errores, 'kind')}>
          {(p) => (
            <select className="campo__entrada" {...p} value={kind} onChange={(e) => setKind(e.target.value as ClaseDeCuenta)}>
              {Object.entries(CLASES_DE_CUENTA).map(([valor, nombre]) => <option key={valor} value={valor}>{nombre}</option>)}
            </select>
          )}
        </Campo>
        <CampoDeValor etiqueta="Saldo al empezar" valor={saldo} alCambiar={setSaldo} error={errorDe(errores, 'openingBalance')}
          ayuda="Lo que había antes del primer movimiento que registres." />
        <Casilla marcada={debe} alCambiar={setDebe} texto="Es lo que debo (por ejemplo, en una tarjeta de crédito)" />
        <Casilla marcada={suma} alCambiar={setSuma} texto="Suma en el balance" />
        <Casilla marcada={predeterminada} alCambiar={setPredeterminada} texto="Usarla al registrar, si no digo otra" />
        {actual && <Casilla marcada={archivada} alCambiar={setArchivada} texto="Archivada: ya no la uso, pero conservo lo registrado" />}
        {!enUnCampo && <AvisoDeError error={guardar.error} />}
        <div className="fila-de-botones acciones-de-ventana">
          <button type="submit" className="boton boton--primario" disabled={guardar.isPending}>Guardar</button>
          <button type="button" className="boton boton--enlace" onClick={cerrar}>Cancelar</button>
        </div>
      </form>
      {actual && <BotonDeBorrar que="esta cuenta" borrar={() => borrar.mutate(undefined)} ocupado={borrar.isPending} error={borrar.error} />}
    </IndicadorDeCarga>
  )
}

export function Casilla({ marcada, alCambiar, texto }: { marcada: boolean; alCambiar: (si: boolean) => void; texto: string }) {
  return (
    <label className="campo--casilla">
      <input type="checkbox" checked={marcada} onChange={(e) => alCambiar(e.target.checked)} />
      {texto}
    </label>
  )
}
