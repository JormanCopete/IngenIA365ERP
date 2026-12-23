import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { IndicadorDeCarga } from '../componentes/IndicadorDeCarga'
import { AvisoDeError } from '../componentes/Formulario'
import { nombreDelTexto } from '../componentes/TextosLegales'
import { fechaLarga } from '../servicios/conceptos'
import { textosDeCuenta365 } from '../servicios/identidad'
import { pagos } from '../servicios/pagos'
import { usePerfil } from '../sesion/sesion'

export type TipoDeTextoLegal = 'terminos' | 'politica' | 'preguntas'

const TEXTOS: Record<TipoDeTextoLegal, { titulo: string; descripcion: string; ruta: 'terms' | 'policy' | 'faq' }> = {
  terminos: {
    titulo: 'Términos y condiciones',
    ruta: 'terms',
    descripcion:
      'Los términos y condiciones de uso los publica tu entidad. Los verás aquí, en su versión vigente, cuando ingreses y elijas tu entidad.',
  },
  politica: {
    titulo: 'Política de tratamiento de datos',
    ruta: 'policy',
    descripcion:
      'La política de tratamiento de datos personales la publica tu entidad. La verás aquí, en su versión vigente, cuando ingreses y elijas tu entidad.',
  },
  preguntas: {
    titulo: 'Preguntas frecuentes',
    ruta: 'faq',
    descripcion:
      'Las preguntas frecuentes sobre Cuenta365 y los pagos en línea las publica tu entidad. Las verás aquí cuando ingreses y elijas tu entidad.',
  },
}

const SUBTITULOS: Record<string, string> = {
  Faq: 'Sobre Cuenta365 y tu entidad',
  GatewayFaq: 'Sobre los pagos en línea',
}

/** El texto de Cuenta365 misma, para lo que no es de ninguna entidad (cuenta gratuita y Mis finanzas). Si no se ha publicado, no se dice nada. */
function TextoDeCuenta365({ clase }: { clase: string }) {
  const { data, error } = useQuery({ queryKey: ['plataforma', 'textos'], queryFn: textosDeCuenta365.vigentes, staleTime: 5 * 60_000 })
  const texto = data?.legalTexts.find((t) => t.kind === clase)
  if (error) return <AvisoDeError error={error} />
  if (!texto) return null
  return (
    <article className="campo">
      <h2>De Cuenta365</h2>
      <p className="pagina__texto-suave">Para tu cuenta y «Mis finanzas». Versión {texto.version}.</p>
      <div className="texto-legal" tabIndex={0} aria-label={`${nombreDelTexto(clase)} de Cuenta365`}>{texto.content}</div>
    </article>
  )
}

/**
 * T099 (FR-057): términos, política y preguntas frecuentes —las de la cooperativa y las de la pasarela—, en la versión
 * vigente que publica la cooperativa elegida. Sin sesión o sin cooperativa elegida, dice dónde los verá. Se llega desde
 * el pie de página.
 */
export function PaginaLegal({ tipo }: { tipo: TipoDeTextoLegal }) {
  const { titulo, descripcion, ruta } = TEXTOS[tipo]
  const { data: perfil } = usePerfil()
  const tenant = perfil?.tenant ?? null
  const textos = useQuery({
    queryKey: ['legal', ruta, tenant],
    queryFn: () => pagos.textosLegales(ruta),
    enabled: tenant !== null,
  })
  const elegida = perfil?.tenants.find((t) => t.tenantPublicId === tenant)

  return (
    <section className="pagina">
      <h1>{titulo}</h1>
      {tenant === null ? (
        <p className="pagina__texto-suave">{descripcion}</p>
      ) : (
        <IndicadorDeCarga cargando={textos.isFetching} texto="Cargando…">
          {textos.isError ? (
            <AvisoDeError error={textos.error} />
          ) : textos.data && textos.data.texts.length === 0 ? (
            <p className="pagina__texto-suave">{elegida?.displayName ?? 'Tu entidad'} todavía no publica este texto.</p>
          ) : (
            textos.data?.texts.map((t) => (
              <article key={`${t.kind}:${t.version}`} className="campo">
                {tipo === 'preguntas' && <h2>{SUBTITULOS[t.kind] ?? t.kind}</h2>}
                <p className="pagina__texto-suave">
                  Versión {t.version}
                  {t.publishedAt ? `, publicada el ${fechaLarga(t.publishedAt.slice(0, 10))}` : ''}.
                </p>
                <div className="texto-legal" tabIndex={0} aria-label={tipo === 'preguntas' ? SUBTITULOS[t.kind] ?? titulo : titulo}>
                  {t.content}
                </div>
              </article>
            ))
          )}
        </IndicadorDeCarga>
      )}
      {(tipo === 'terminos' || tipo === 'politica') && <TextoDeCuenta365 clase={tipo === 'terminos' ? 'Terms' : 'DataPolicy'} />}
      <p>
        <Link to={tenant ? '/cooperativa' : '/'}>Volver al inicio</Link>
      </p>
    </section>
  )
}
