import { useEffect, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { AvisoDeError } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { Ventana } from '../../componentes/Ventana'
import { Icono } from '../../opciones/Icono'
import { fechaLarga } from '../../servicios/conceptos'
import { CLAVE_FINANZAS, finanzas, useCatalogo, type Catalogo, type Recurrente } from '../../servicios/finanzas'
import { valorConSigno } from './FilaDeMovimiento'
import { FormularioDeRecurrente } from './FormularioDeRecurrente'
import { estiloDelColor, FRECUENCIAS, retratoDe } from './nombres'
import { esDia } from './periodo'
import { useRegistro } from './Registrar'

/** US6 (FR-027): lo que se repite, registrado solo o con un recordatorio. */
export function Recurrentes() {
  const catalogo = useCatalogo()
  const consulta = useQuery({ queryKey: [CLAVE_FINANZAS, 'recurrentes'], queryFn: finanzas.recurrentes })
  const registro = useRegistro(catalogo.data)
  const [abierto, setAbierto] = useState<Recurrente | 'nuevo' | null>(null)
  usePorRegistrar(catalogo.data, consulta.data?.recurrences, registro.abrir)
  const lista = consulta.data?.recurrences ?? []

  return (
    <section className="pagina">
      <h1>Recurrentes</h1>
      <p className="pagina__texto-suave">El arriendo, el salario, los servicios: prográmalos una vez. Se registran solos o te recordamos hacerlo.</p>
      {registro.avisos}
      <IndicadorDeCarga cargando={catalogo.isPending || consulta.isPending}>
        <AvisoDeError error={catalogo.error ?? consulta.error} />
        {catalogo.data && consulta.data && (
          <>
            {lista.length === 0 ? <p className="tarjeta">Todavía no has programado ninguno.</p> : (
              <ul className="renglones">
                {lista.map((r) => (
                  <li key={r.id}>
                    <Fila recurrente={r} catalogo={catalogo.data} alTocar={() => setAbierto(r)} />
                  </li>
                ))}
              </ul>
            )}
            <p>
              <button type="button" className="boton boton--primario" onClick={() => setAbierto('nuevo')}>Programar uno</button>
            </p>
          </>
        )}
      </IndicadorDeCarga>
      {abierto && catalogo.data && (
        <Ventana titulo={abierto === 'nuevo' ? 'Programar un movimiento' : 'Cambiar lo programado'} alCerrar={() => setAbierto(null)}>
          {(cerrar) => (
            <FormularioDeRecurrente catalogo={catalogo.data} actual={abierto === 'nuevo' ? null : abierto} alGuardar={registro.avisar} cerrar={cerrar} />
          )}
        </Ventana>
      )}
      {registro.ventana}
    </section>
  )
}

/** El recordatorio trae a `?registrar=<cuál>&fecha=<día>`: abre el formulario con todo puesto y limpia la dirección para no abrirlo otra vez. */
function usePorRegistrar(catalogo: Catalogo | undefined, lista: Recurrente[] | undefined, abrir: ReturnType<typeof useRegistro>['abrir']) {
  const [parametros, setParametros] = useSearchParams()
  const atendido = useRef(false)
  const cual = parametros.get('registrar')
  const dia = parametros.get('fecha')
  useEffect(() => {
    if (!cual || !catalogo || !lista || atendido.current) return
    atendido.current = true
    const r = lista.find((x) => x.id === cual)
    if (r) {
      const { kind, amount, accountId, toAccountId, categoryId, note } = r
      abrir({ inicial: { kind, amount, accountId, toAccountId, categoryId, note, date: esDia(dia) && dia <= catalogo.today ? dia : catalogo.today } })
    }
    setParametros({}, { replace: true })
  }, [cual, dia, catalogo, lista, abrir, setParametros])
}

function Fila({ recurrente: r, catalogo, alTocar }: { recurrente: Recurrente; catalogo: Catalogo; alTocar: () => void }) {
  const { nombre, icono, color, cuenta } = retratoDe(r, catalogo)
  const cuando = !r.isActive ? 'En pausa' : r.nextOn ? `Sigue el ${fechaLarga(r.nextOn)}` : 'Ya terminó'
  return (
    <button type="button" className="renglon movimiento" onClick={alTocar}>
      <span className="ficha" style={estiloDelColor(color)}><Icono nombre={icono} /></span>
      <span className="renglon__nombre">
        {r.note || nombre}
        <span className="movimiento__detalle">
          {[FRECUENCIAS[r.frequency], cuando, r.mode === 'auto' ? 'Se registra solo' : 'Te lo recordamos', cuenta].join(' · ')}
        </span>
      </span>
      <strong className="movimiento__valor">{valorConSigno(r)}</strong>
    </button>
  )
}
