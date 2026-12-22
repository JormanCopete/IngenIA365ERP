import { Link, Outlet } from 'react-router'
import { useOpciones } from './useOpciones'

/**
 * Guarda de ruta: la pantalla sólo se abre si la entidad ofrece alguna de esas opciones (FR-015). El servicio también la niega; esto evita
 * mostrar una pantalla que no va a cargar.
 */
export function RequiereOpcion({ opciones }: { opciones: string[] }) {
  const { ofrece, entidad } = useOpciones()
  return ofrece(...opciones) ? <Outlet /> : <OpcionNoDisponible entidad={entidad?.displayName ?? null} />
}

export function OpcionNoDisponible({ entidad }: { entidad: string | null }) {
  return (
    <section className="pagina">
      <h1>Esta opción no está disponible</h1>
      <p className="pagina__texto-suave">{entidad ?? 'Tu entidad'} no la ofrece en este momento. En el menú ves las que sí.</p>
      <p className="fila-de-botones">
        <Link to="/cooperativa" className="boton boton--primario">Ir al inicio</Link>
        <Link to="/menu">Ver el menú</Link>
      </p>
    </section>
  )
}
