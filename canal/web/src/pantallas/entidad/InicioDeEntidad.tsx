import { CuadrosDeOpciones } from '../../opciones/ListasDeOpciones'
import { PRODUCTOS } from '../../opciones/opciones'
import { useOpciones } from '../../opciones/useOpciones'
import { usePerfil } from '../../sesion/sesion'
import { ListaDeProductos } from '../conceptos/Conceptos'

/**
 * El inicio dentro de la entidad elegida (US2.2): sus accesos rápidos y, si los ofrece, los productos de la persona, que es a lo que casi
 * siempre viene. Si la entidad no marcó accesos rápidos, se muestran todas sus opciones.
 */
export function InicioDeEntidad() {
  const { data: perfil } = usePerfil()
  const { entidad, opciones, ofrece, nombreDe } = useOpciones()
  // Los productos ya están abajo, a la vista: no se repiten como acceso.
  const accesos = opciones.filter((o) => o.code !== PRODUCTOS)
  const rapidos = accesos.filter((o) => o.quick)

  return (
    <section className="pagina">
      <h1>Hola, {perfil?.account.firstNames}</h1>
      <p className="pagina__texto-suave">Estás en {entidad?.displayName ?? 'tu entidad'}.</p>
      {opciones.length === 0 && (
        <div className="tarjeta">
          <p>{entidad?.displayName ?? 'Tu entidad'} todavía no tiene opciones encendidas en Cuenta365.</p>
        </div>
      )}
      {accesos.length > 0 && <CuadrosDeOpciones opciones={rapidos.length > 0 ? rapidos : accesos} zona="entidad" />}
      {ofrece(PRODUCTOS) && (
        <>
          <h2>{nombreDe(PRODUCTOS, 'Mis productos')}</h2>
          <ListaDeProductos nivel={3} />
        </>
      )}
    </section>
  )
}
