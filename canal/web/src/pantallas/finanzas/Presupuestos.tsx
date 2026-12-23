import { useState, type FormEvent } from 'react'
import { useQuery } from '@tanstack/react-query'
import { AvisoDeError, Campo } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { Ventana } from '../../componentes/Ventana'
import { nuevoIdentificador } from '../../servicios/api'
import {
  CLAVE_FINANZAS, errorDe, erroresDelServicio, finanzas, useCambio, useCatalogo, type Catalogo, type ErroresPorCampo, type PeriodoDePresupuesto,
  type Presupuesto,
} from '../../servicios/finanzas'
import { BotonDeBorrar } from './BotonDeBorrar'
import { CampoDeValor } from './CampoDeValor'
import { MedidorDePresupuesto } from './MedidorDePresupuesto'
import { GASTO } from './movimiento'
import { nombreDelPresupuesto, PERIODOS_DE_PRESUPUESTO } from './nombres'
import { nombreDelPeriodo } from './periodo'

const AVISO_DE_SIEMPRE = 80

/** US5 (FR-026): cuánto quiere gastar como máximo, por categoría o en todo, y cuánto va. */
export function Presupuestos() {
  const catalogo = useCatalogo()
  const consulta = useQuery({ queryKey: [CLAVE_FINANZAS, 'presupuestos'], queryFn: finanzas.presupuestos })
  const [abierto, setAbierto] = useState<Presupuesto | 'nuevo' | null>(null)
  const lista = consulta.data?.budgets ?? []
  return (
    <section className="pagina">
      <h1>Presupuestos</h1>
      <p className="pagina__texto-suave">Pon un tope a lo que gastas y te avisamos antes de llegar.</p>
      <IndicadorDeCarga cargando={catalogo.isPending || consulta.isPending}>
        <AvisoDeError error={catalogo.error ?? consulta.error} />
        {catalogo.data && consulta.data && (
          <>
            {lista.length === 0 ? <p className="tarjeta">Todavía no tienes presupuestos.</p> : (
              <ul className="medidores">
                {lista.map((p) => (
                  <li key={p.id}>
                    <button type="button" className="tarjeta tarjeta--boton" onClick={() => setAbierto(p)}>
                      <MedidorDePresupuesto nombre={nombreDelPresupuesto(p.categoryId, catalogo.data)} presupuesto={p} />
                      <span className="movimiento__detalle">
                        {PERIODOS_DE_PRESUPUESTO[p.period]} · {nombreDelPeriodo({ clase: 'rango', desde: p.from, hasta: p.to }, catalogo.data.today)}
                      </span>
                    </button>
                  </li>
                ))}
              </ul>
            )}
            <p>
              <button type="button" className="boton boton--primario" onClick={() => setAbierto('nuevo')}>Crear un presupuesto</button>
            </p>
          </>
        )}
      </IndicadorDeCarga>
      {abierto && catalogo.data && (
        <Ventana titulo={abierto === 'nuevo' ? 'Nuevo presupuesto' : 'Cambiar el presupuesto'} alCerrar={() => setAbierto(null)}>
          {(cerrar) => <Formulario catalogo={catalogo.data} actual={abierto === 'nuevo' ? null : abierto} cerrar={cerrar} />}
        </Ventana>
      )}
    </section>
  )
}

function Formulario({ catalogo, actual, cerrar }: { catalogo: Catalogo; actual: Presupuesto | null; cerrar: () => void }) {
  const [id] = useState(() => actual?.id ?? nuevoIdentificador())
  const [categoria, setCategoria] = useState(actual?.categoryId ?? '')
  const [period, setPeriod] = useState<PeriodoDePresupuesto>(actual?.period ?? 'monthly')
  const [amount, setAmount] = useState<number | null>(actual?.amount ?? null)
  const [aviso, setAviso] = useState(String(actual?.alertPercent ?? AVISO_DE_SIEMPRE))
  const [propios, setPropios] = useState<ErroresPorCampo>({})
  const guardar = useCambio(() => finanzas.guardarPresupuesto(id, {
    categoryId: categoria || null, period, amount: amount ?? 0, alertPercent: Number(aviso),
  }), cerrar)
  const borrar = useCambio(() => finanzas.quitarPresupuesto(id), cerrar)
  const delServicio = erroresDelServicio(guardar.error)
  const errores = { ...delServicio, ...propios }

  const enviar = (e: FormEvent) => {
    e.preventDefault()
    const revisados: ErroresPorCampo = {}
    if (amount === null || amount < 1) revisados.amount = 'Escribe un valor mayor que cero.'
    if (!/^\d{1,3}$/.test(aviso) || Number(aviso) < 1 || Number(aviso) > 100) revisados.alertPercent = 'El aviso va entre 1 % y 100 %.'
    setPropios(revisados)
    if (Object.keys(revisados).length === 0) guardar.mutate(undefined)
  }

  return (
    <IndicadorDeCarga cargando={guardar.isPending || borrar.isPending} texto="Guardando…">
      <form className="formulario" onSubmit={enviar} noValidate>
        <CampoDeValor etiqueta="Tope" principal valor={amount} alCambiar={setAmount} error={errorDe(errores, 'amount')} />
        <Campo etiqueta="De qué" error={errorDe(errores, 'categoryId')}>
          {(p) => (
            <select className="campo__entrada" {...p} value={categoria} onChange={(e) => setCategoria(e.target.value)}>
              <option value="">Todos mis gastos</option>
              {catalogo.categories.filter((c) => c.kind === GASTO && (!c.archived || c.id === actual?.categoryId)).map((c) => (
                <option key={c.id} value={c.id}>{c.name}</option>
              ))}
            </select>
          )}
        </Campo>
        <Campo etiqueta="Se renueva" error={errorDe(errores, 'period')}>
          {(p) => (
            <select className="campo__entrada" {...p} value={period} onChange={(e) => setPeriod(e.target.value as PeriodoDePresupuesto)}>
              {Object.entries(PERIODOS_DE_PRESUPUESTO).map(([valor, nombre]) => <option key={valor} value={valor}>{nombre}</option>)}
            </select>
          )}
        </Campo>
        <Campo etiqueta="Avísame al llegar a (%)" error={errorDe(errores, 'alertPercent')}>
          {(p) => <input className="campo__entrada" inputMode="numeric" maxLength={3} {...p} value={aviso} onChange={(e) => setAviso(e.target.value.trim())} />}
        </Campo>
        {Object.keys(delServicio).length === 0 && <AvisoDeError error={guardar.error} />}
        <div className="fila-de-botones acciones-de-ventana">
          <button type="submit" className="boton boton--primario" disabled={guardar.isPending}>Guardar</button>
          <button type="button" className="boton boton--enlace" onClick={cerrar}>Cancelar</button>
        </div>
      </form>
      {actual && (
        <BotonDeBorrar que="este presupuesto" consecuencia="Tus gastos no se borran." borrar={() => borrar.mutate(undefined)} ocupado={borrar.isPending}
          error={borrar.error} />
      )}
    </IndicadorDeCarga>
  )
}
