import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from 'react-router'
import { ConfirmarConClave } from '../../componentes/ConfirmarConClave'
import { useMarca } from '../../marca/ContextoDeMarca'
import { fechaLargaDelInstante } from '../../servicios/conceptos'
import { eliminacion, olvidarSesion } from '../../servicios/identidad'
import { usePerfil } from '../../sesion/sesion'

/**
 * US7 (FR-035): eliminar la cuenta. La dirección es pública —las tiendas la piden— y dice qué se borra y qué no; con la sesión abierta, además
 * lo hace. No borra nada de las entidades: esos registros son de ellas.
 */
export function EliminarCuenta() {
  const { data } = usePerfil()
  const clienteDeConsultas = useQueryClient()
  const { establecerMarca } = useMarca()
  const navegar = useNavigate()
  const [hasta, setHasta] = useState<string | null>(null)

  if (hasta) {
    return (
      <section className="pagina">
        <h1>Recibimos tu solicitud</h1>
        <p role="status">
          Tu cuenta se elimina el <strong>{fechaLargaDelInstante(hasta)}</strong>. Cerramos todas tus sesiones. Si cambias de idea, ingresa antes de
          ese día y consérvala.
        </p>
        <p>
          <Link to="/">Volver al inicio</Link>
        </p>
      </section>
    )
  }

  return (
    <section className="pagina">
      <h1>Eliminar mi cuenta de Cuenta365</h1>
      <div className="tarjeta">
        <h2>Qué se borra</h2>
        <ul>
          <li>Tu ingreso a Cuenta365: tu correo, tu celular, tu clave y tus dispositivos.</li>
          <li>Todo lo que registraste en «Mis finanzas».</li>
          <li>Tus preferencias de avisos.</li>
        </ul>
        <h2>Qué no se borra</h2>
        <ul>
          <li>Tu vínculo con tus entidades, ni los registros que ellas tienen de ti. Para eso, comunícate con cada una.</li>
          <li>Los pagos que hiciste y la constancia de lo que aceptaste: la ley obliga a conservarlos un tiempo.</li>
        </ul>
        <p>Tienes unos días para arrepentirte: al confirmar te decimos la fecha exacta. Después no se puede deshacer.</p>
      </div>
      {!data ? (
        <p className="fila-de-botones">
          <Link to="/ingreso?volver=/cuenta/eliminar" className="boton boton--primario">Ingresar para eliminarla</Link>
          <Link to="/">Volver al inicio</Link>
        </p>
      ) : data.deletion ? (
        <p>
          Ya lo pediste: se elimina el {fechaLargaDelInstante(data.deletion.dueAt)}. <Link to="/personal">Ver qué puedo hacer</Link>
        </p>
      ) : (
        <>
          <p>Si quieres quedarte con tus finanzas, <Link to="/finanzas/ajustes">descárgalas antes</Link>. Para eliminar la cuenta, escribe tu clave.</p>
          <ConfirmarConClave
            boton="Eliminar mi cuenta"
            haciendo="Eliminando…"
            alEnviar={async (password) => {
              const { dueAt } = await eliminacion.pedir(password)
              // El servicio ya cerró la sesión: aquí no queda nada de la persona.
              await olvidarSesion()
              setHasta(dueAt)
              clienteDeConsultas.clear()
              establecerMarca(null)
              // Vaciar la memoria no avisa a lo que rodea la pantalla: al volver a la misma dirección, el encabezado ve que ya no hay sesión.
              void navegar('/cuenta/eliminar', { replace: true })
            }}
          >
            <Link to="/perfil">Mejor no</Link>
          </ConfirmarConClave>
        </>
      )}
    </section>
  )
}
