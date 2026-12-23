import { Link, Navigate } from 'react-router'
import { AvisoDeError } from '../componentes/Formulario'
import { LEMA_DEL_PRODUCTO } from '../marca/producto'
import { CuadrosDeOpciones } from '../opciones/ListasDeOpciones'
import { visibles } from '../opciones/opciones'
import { useZonas } from '../servicios/opciones'
import { usePerfil } from '../sesion/sesion'

/** La zona pública (US3.1): cómo entrar y lo que la plataforma ofrece sin ingresar. Con la sesión abierta, sigue a la entidad o a lo personal. */
export function Inicio() {
  const { data: perfil } = usePerfil()
  const zonas = useZonas()
  if (perfil) return <Navigate to={perfil.session.level === 'personal' ? '/personal' : '/cooperativa'} replace />
  const opciones = visibles(zonas.data?.public ?? [], 'plataforma')

  return (
    <section className="pagina">
      <h1>Te damos la bienvenida</h1>
      <p className="pagina__lema">{LEMA_DEL_PRODUCTO}</p>
      <p className="pagina__texto-suave">Consulta tus productos en las entidades donde eres asociado y paga en línea, con una sola cuenta.</p>
      <p className="fila-de-botones">
        <Link to="/ingreso" className="boton boton--primario">
          Ingresar
        </Link>
        <Link to="/activar" className="boton boton--secundario">
          Activa tu cuenta
        </Link>
      </p>
      {zonas.data?.registrationOpen && (
        <div className="tarjeta">
          <h2>¿No eres asociado?</h2>
          <p>Lleva tus ingresos, tus gastos y tu presupuesto con una cuenta gratuita.</p>
          <p>
            <Link to="/registro" className="boton boton--secundario">Crea tu cuenta gratis</Link>
          </p>
        </div>
      )}
      <AvisoDeError error={zonas.error} />
      {opciones.length > 0 && (
        <>
          <h2>Sin ingresar</h2>
          <CuadrosDeOpciones opciones={opciones} zona="plataforma" />
        </>
      )}
    </section>
  )
}
