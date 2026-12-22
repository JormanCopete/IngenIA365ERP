import { Link, useParams } from 'react-router'
import { AvisoDeError } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import type { Zona } from '../../opciones/opciones'
import { usePaginaInformativa } from '../../servicios/opciones'
import { usePerfilSiHaySesion } from '../../sesion/sesion'
import { TextoConFormato } from './markdown'

/** Una página que escribió la entidad (o la plataforma, que se lee sin ingresar): la app sólo la dibuja. */
export function PaginaInformativa({ zona }: { zona: Zona }) {
  const { codigo = '' } = useParams()
  const entidad = usePerfilSiHaySesion()?.tenant ?? null
  const consulta = usePaginaInformativa(zona, codigo, entidad)

  return (
    <section className="pagina">
      <p>
        <Link to={zona === 'entidad' ? '/cooperativa' : '/'}>← Inicio</Link>
      </p>
      <IndicadorDeCarga cargando={consulta.isPending && consulta.fetchStatus === 'fetching'}>
        {consulta.isError ? (
          <>
            <h1>No pudimos mostrar esta página</h1>
            <AvisoDeError error={consulta.error} />
          </>
        ) : consulta.data ? (
          <>
            <h1>{consulta.data.name}</h1>
            <TextoConFormato contenido={consulta.data.content} />
          </>
        ) : (
          <div className="pagina--minima" />
        )}
      </IndicadorDeCarga>
    </section>
  )
}
