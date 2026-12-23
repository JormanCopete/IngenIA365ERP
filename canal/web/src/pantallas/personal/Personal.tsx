import { Link } from 'react-router'
import { AvisoDeError } from '../../componentes/Formulario'
import { CuadrosDeOpciones } from '../../opciones/ListasDeOpciones'
import { visibles } from '../../opciones/opciones'
import { useZonas } from '../../servicios/opciones'
import { usePerfil, useSalir } from '../../sesion/sesion'

/**
 * La zona personal (US1.6): lo que tiene cualquier persona con cuenta, esté o no en una entidad. Quien no tiene ninguna llega aquí, no a un
 * mensaje de error. Sigue abierta cuando la sesión baja a lo personal (feature 039).
 */
export function Personal() {
  const { data } = usePerfil()
  const salir = useSalir()
  const zonas = useZonas()
  if (!data) return null
  const opciones = visibles(zonas.data?.personal ?? [], 'plataforma')

  return (
    <section className="pagina">
      <h1>Hola, {data.account.firstNames}</h1>
      {data.tenants.length === 0 && (data.account.hasDocument ? (
        <div className="tarjeta">
          <h2>No tienes entidades activas</h2>
          <p>
            Cuando una entidad te registre como asociado, aparecerá aquí sin que hagas nada. Si ya lo eres y no la ves, comunícate con ella.
          </p>
        </div>
      ) : (
        <div className="tarjeta">
          <h2>¿Eres asociado de una entidad?</h2>
          <p>Agrega tu documento y verás aquí tus productos, con esta misma cuenta.</p>
          <p>
            <Link to="/perfil/documento" className="boton boton--secundario">Agregar mi documento</Link>
          </p>
        </div>
      ))}
      <AvisoDeError error={zonas.error} />
      {opciones.length > 0 && <CuadrosDeOpciones opciones={opciones} zona="plataforma" />}
      <p className="fila-de-botones">
        {data.tenants.length > 0 && <Link to="/cooperativa" className="boton boton--primario">Volver a mi entidad</Link>}
        <Link to="/perfil">Mi perfil</Link>
        <button type="button" className="boton boton--secundario" onClick={() => void salir('salida')}>Salir</button>
      </p>
    </section>
  )
}
