import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router'
import { AvisoDeError } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { sesion, type Perfil } from '../../servicios/identidad'
import { CLAVE_PERFIL } from '../../sesion/sesion'

/** Dejar abierto lo personal en este equipo (feature 039). Sólo en uno de confianza; lo de las entidades sigue cerrándose como siempre. */
export function MantenerPersonal({ personal }: { personal: Perfil['personal'] }) {
  const clienteDeConsultas = useQueryClient()
  const cambiar = useMutation({
    mutationFn: sesion.mantenerPersonal,
    onSuccess: () => clienteDeConsultas.invalidateQueries({ queryKey: CLAVE_PERFIL }),
  })
  if (personal.days === 0) return null
  return (
    <div className="tarjeta">
      <h2>Tus finanzas en este equipo</h2>
      <IndicadorDeCarga cargando={cambiar.isPending} texto="Guardando…">
        {personal.canKeep || personal.kept ? (
          <label className="campo--casilla">
            <input type="checkbox" checked={personal.kept} onChange={(e) => cambiar.mutate(e.target.checked)} />
            Mantener abiertas «Mis finanzas» aquí por {personal.days} días
          </label>
        ) : (
          <p>
            Para dejar abiertas «Mis finanzas» aquí, marca «Confiar en este dispositivo» la próxima vez que ingreses.
          </p>
        )}
        <p className="pagina__texto-suave">
          Así registras un gasto sin escribir la clave. Para ver tus entidades o pagar, siempre la pedimos. No lo hagas en un equipo compartido.
        </p>
        <AvisoDeError error={cambiar.error} />
      </IndicadorDeCarga>
    </div>
  )
}

/** Lo que cambia la cuenta entera. */
export function OpcionesDeLaCuenta({ tieneDocumento }: { tieneDocumento: boolean }) {
  return (
    <div className="tarjeta">
      <h2>Tu cuenta</h2>
      <ul className="lista-simple">
        {!tieneDocumento && (
          <li><Link to="/perfil/documento">Agregar mi documento</Link>, si eres asociado de una entidad</li>
        )}
        <li><Link to="/perfil/unir">Unir otra cuenta mía</Link>, si tienes dos</li>
        <li><Link to="/cuenta/eliminar">Eliminar mi cuenta</Link></li>
      </ul>
    </div>
  )
}
