import { Link } from 'react-router'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { ErrorDelCanal } from '../../servicios/api'
import { mensajeParaElUsuario } from '../../servicios/consultas'
import {
  CODIGO_ENTIDAD_NO_DISPONIBLE,
  fechaLarga,
  GRUPOS,
  pesos,
  rutaDelConcepto,
  useConceptos,
  type Concepto,
} from '../../servicios/conceptos'
import { PAGAR, PRODUCTOS } from '../../opciones/opciones'
import { useOpciones } from '../../opciones/useOpciones'
import { usePerfil } from '../../sesion/sesion'
import './Conceptos.css'

/** La opción «Mis productos» en su propia pantalla. En el inicio de la entidad va la misma lista. */
export function Conceptos() {
  const { nombreDe } = useOpciones()
  return (
    <section className="pagina">
      <p>
        <Link to="/cooperativa">← Inicio</Link>
      </p>
      <h1>{nombreDe(PRODUCTOS, 'Mis productos')}</h1>
      <ListaDeProductos nivel={2} />
    </section>
  )
}

/**
 * T083 (US3; FR-029 a FR-031): créditos, aportes y ahorros de la persona en la entidad elegida, por tipo y con la fecha a la que el ERP los
 * calculó. Si el ERP no responde, lo dice y no muestra nada viejo. `nivel` es el de sus títulos dentro de la pantalla que la usa.
 */
export function ListaDeProductos({ nivel }: { nivel: 2 | 3 }) {
  const { data: perfil } = usePerfil()
  const { entidad, ofrece } = useOpciones()
  const consulta = useConceptos(perfil?.tenant ?? null)
  const Titulo = nivel === 2 ? 'h2' : 'h3'

  return (
    <>
      <IndicadorDeCarga cargando={consulta.isFetching} texto="Consultando tus productos…">
        {consulta.isError ? (
          <NoDisponible error={consulta.error} reintentar={() => void consulta.refetch()} />
        ) : consulta.data ? (
          <>
            <p className="pagina__texto-suave">Valores calculados al {fechaLarga(consulta.data.asOf)}.</p>
            {consulta.data.notices.map((aviso) => (
              <p key={aviso} className="aviso aviso--advertencia">{aviso}</p>
            ))}
            {consulta.data.items.length === 0 ? (
              <div className="tarjeta">
                <p>No tienes productos para consultar en {entidad?.displayName ?? 'tu entidad'}.</p>
              </div>
            ) : (
              GRUPOS.map((grupo) => {
                const items = consulta.data.items.filter((i) => grupo.tipos.includes(i.kind))
                if (items.length === 0) return null
                return (
                  <section key={grupo.titulo} aria-labelledby={`grupo-${grupo.titulo}`} className="conceptos__grupo">
                    <Titulo id={`grupo-${grupo.titulo}`}>{grupo.titulo}</Titulo>
                    <ul className="lista-simple">
                      {items.map((c) => (
                        <li key={c.conceptKey}>
                          <TarjetaDeConcepto concepto={c} />
                        </li>
                      ))}
                    </ul>
                  </section>
                )
              })
            )}
          </>
        ) : null}
      </IndicadorDeCarga>
      {ofrece(PAGAR) && consulta.data?.items.some((i) => i.payable) && (
        <p>
          <Link to="/cooperativa/pagar" className="boton boton--primario">Pagar en línea</Link>
        </p>
      )}
    </>
  )
}

function TarjetaDeConcepto({ concepto: c }: { concepto: Concepto }) {
  const vencido = c.daysPastDue > 0 || c.pastDue > 0
  return (
    <Link to={rutaDelConcepto(c)} className="tarjeta conceptos__tarjeta">
      <span className="conceptos__titulo">{c.description}</span>
      <span className="conceptos__cifra">
        <span className="conceptos__etiqueta">Para pagar hoy</span>
        <strong>{pesos(c.dueToday)}</strong>
      </span>
      <span className="conceptos__detalle">
        {vencido && <span className="conceptos__mora">{c.daysPastDue > 0 ? `${c.daysPastDue} días de mora` : 'Tiene valores vencidos'}</span>}
        {c.nextDueDate && <span>Próxima fecha: {fechaLarga(c.nextDueDate)}</span>}
        {c.advance ? <span>Abonado a tus próximas cuotas: {pesos(c.advance)}</span> : null}
        {!c.payable && <span>Sólo consulta</span>}
      </span>
    </Link>
  )
}

/** FR-031: el ERP de la entidad no respondió. Nunca se muestran valores guardados. */
export function NoDisponible({ error, reintentar }: { error: unknown; reintentar: () => void }) {
  const caido = error instanceof ErrorDelCanal && (error.code === CODIGO_ENTIDAD_NO_DISPONIBLE || error.esTransitorio)
  return (
    <div className="tarjeta" role="alert">
      <h2>Información no disponible</h2>
      <p>
        {caido
          ? 'En este momento no podemos consultar la información de tu entidad. Intenta de nuevo en unos minutos.'
          : mensajeParaElUsuario(error)}
      </p>
      <p>
        <button type="button" className="boton boton--secundario" onClick={reintentar}>Intentar de nuevo</button>
      </p>
    </div>
  )
}
