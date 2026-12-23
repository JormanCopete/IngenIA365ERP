import { Link } from 'react-router'
import { AvisoDeError } from '../../componentes/Formulario'
import { NOMBRE_DEL_PRODUCTO } from '../../marca/producto'
import { Icono } from '../../opciones/Icono'
import { RenglonesDeOpciones } from '../../opciones/ListasDeOpciones'
import { visibles } from '../../opciones/opciones'
import { useOpciones } from '../../opciones/useOpciones'
import { useZonas } from '../../servicios/opciones'
import { usePerfil, useSalir } from '../../sesion/sesion'
import '../../opciones/Opciones.css'

/** Todo lo que se puede hacer: lo de la entidad en el orden que ella puso, lo de Cuenta365 y la cuenta de la persona. */
export function Menu() {
  const { data } = usePerfil()
  const { entidad, opciones } = useOpciones()
  const zonas = useZonas()
  const salir = useSalir()
  const personales = visibles(zonas.data?.personal ?? [], 'plataforma')

  return (
    <section className="pagina">
      <h1>Menú</h1>
      {entidad && opciones.length > 0 && (
        <>
          <h2>{entidad.displayName}</h2>
          <RenglonesDeOpciones opciones={opciones} zona="entidad" />
        </>
      )}
      <AvisoDeError error={zonas.error} />
      {personales.length > 0 && (
        <>
          <h2>{NOMBRE_DEL_PRODUCTO}</h2>
          <RenglonesDeOpciones opciones={personales} zona="plataforma" />
        </>
      )}
      <h2>Tu cuenta</h2>
      <ul className="renglones">
        {!entidad && (data?.tenants.length ?? 0) > 0 && (
          <li>
            <Link to="/cooperativa" className="renglon">
              <Icono nombre="building" />
              <span className="renglon__nombre">Ir a mi entidad</span>
            </Link>
          </li>
        )}
        <li>
          <Link to="/perfil" className="renglon">
            <Icono nombre="person" />
            <span className="renglon__nombre">Mi perfil</span>
          </Link>
        </li>
        {(data?.tenants.length ?? 0) > 1 && (
          <li>
            <Link to="/cooperativas" className="renglon">
              <Icono nombre="switch" />
              <span className="renglon__nombre">Elegir otra entidad</span>
            </Link>
          </li>
        )}
        <li>
          <button type="button" className="renglon" onClick={() => void salir('salida')}>
            <Icono nombre="exit" />
            <span className="renglon__nombre">Salir</span>
          </button>
        </li>
      </ul>
    </section>
  )
}
