import { Link, Outlet } from 'react-router'
import { AvisoDeError } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { MIS_FINANZAS } from '../../opciones/opciones'
import { useZonas } from '../../servicios/opciones'
import { usePerfil } from '../../sesion/sesion'
import { TextosPorAceptar } from '../cuenta/TextosPorAceptar'
import './Finanzas.css'

/** Mis finanzas se abre si la plataforma la ofrece y la persona aceptó los textos de Cuenta365. El servicio exige lo mismo. */
export function RequiereFinanzas() {
  const { data } = usePerfil()
  const zonas = useZonas()
  if (!data) return null
  if (!zonas.data) {
    return (
      <section className="pagina">
        <IndicadorDeCarga cargando={zonas.isPending}>
          <AvisoDeError error={zonas.error} />
        </IndicadorDeCarga>
      </section>
    )
  }
  if (!zonas.data.personal.some((o) => o.code === MIS_FINANZAS)) {
    return (
      <section className="pagina">
        <h1>Mis finanzas no está disponible</h1>
        <p className="pagina__texto-suave">Por ahora no la estamos ofreciendo. Lo que hayas registrado sigue guardado.</p>
        <p>
          <Link to="/personal">Volver</Link>
        </p>
      </section>
    )
  }
  return data.platformLegalPending ? <TextosPorAceptar /> : <Outlet />
}
