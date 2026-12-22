import { useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router'
import { ConfirmarConClave } from '../../componentes/ConfirmarConClave'
import { alAbrirSesion, sesion } from '../../servicios/identidad'
import { CLAVE_PERFIL, usePerfil, useSalir } from '../../sesion/sesion'

/** La sesión bajó a lo personal (feature 039): para ver una entidad o el perfil se escribe la clave, sin volver a ingresar ni pedir código. */
export function Desbloquear() {
  const { data } = usePerfil()
  const salir = useSalir()
  const clienteDeConsultas = useQueryClient()
  return (
    <section className="pagina">
      <h1>Escribe tu clave para seguir</h1>
      <p className="pagina__texto-suave">
        Hola, {data?.account.firstNames}. Pasó un tiempo sin usar esta parte y la cerramos para cuidar tu información.
      </p>
      <ConfirmarConClave
        boton="Seguir"
        haciendo="Abriendo…"
        alEnviar={async (password) => {
          await alAbrirSesion(await sesion.desbloquear(password))
          await clienteDeConsultas.invalidateQueries({ queryKey: CLAVE_PERFIL })
        }}
      />
      <p>
        <Link to="/personal">Seguir en lo personal</Link>
      </p>
      <p>
        <button type="button" className="boton boton--enlace" onClick={() => void salir('salida')}>Entrar con otra cuenta</button>
      </p>
    </section>
  )
}
