import { useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router'
import { AvisoDeError, PasosDeCodigo } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { TextosLegales, useAceptaciones } from '../../componentes/TextosLegales'
import { ligarDocumento, type RespuestaDeInicio, type Soporte, type TextoParaAceptar } from '../../servicios/identidad'
import { CLAVE_PERFIL } from '../../sesion/sesion'
import { PasoDocumento, SinDatos } from '../activacion/PasosDelDocumento'

type Paso =
  | { tipo: 'documento' }
  | { tipo: 'codigo'; inicio: RespuestaDeInicio }
  | { tipo: 'sinDatos'; entidad: string; soporte?: Soporte | undefined }
  | { tipo: 'textos'; permiso: string; entidad: string; textos: TextoParaAceptar[] }
  | { tipo: 'otraCuenta' }
  | { tipo: 'listo'; entidad: string }

/** US2.4: quien empezó con la cuenta gratuita y es asociado liga su documento y ve sus entidades, con la misma cuenta. */
export function LigarDocumento() {
  const [paso, setPaso] = useState<Paso>({ tipo: 'documento' })
  return (
    <section className="pagina">
      <h1>Agrega tu documento</h1>
      {paso.tipo === 'documento' && (
        <>
          <p className="pagina__texto-suave">Si eres asociado de una entidad que usa Cuenta365, verás aquí tus productos y podrás pagar.</p>
          <PasoDocumento iniciar={ligarDocumento.iniciar} alIniciar={(inicio) => setPaso(inicio.needsEntityUpdate
            ? { tipo: 'sinDatos', entidad: inicio.entityName ?? 'tu entidad', soporte: inicio.support }
            : { tipo: 'codigo', inicio })} />
        </>
      )}
      {paso.tipo === 'codigo' && (
        <>
          <p className="pagina__texto-suave">Para confirmar que eres tú, te enviaremos un código a los datos que tiene registrados tu entidad.</p>
          <PasosDeCodigo
            canales={paso.inicio.channels}
            enviar={(canal) => ligarDocumento.enviar(paso.inicio.challengeId, canal)}
            verificar={async (codigo) => {
              const r = await ligarDocumento.verificar(paso.inicio.challengeId, codigo)
              setPaso(r.alreadyActive || !r.linkToken
                ? { tipo: 'otraCuenta' }
                : { tipo: 'textos', permiso: r.linkToken, entidad: r.entityName ?? 'tu entidad', textos: r.legalTexts ?? [] })
            }}
          />
        </>
      )}
      {paso.tipo === 'sinDatos' && <SinDatos entidad={paso.entidad} soporte={paso.soporte} />}
      {paso.tipo === 'textos' && <PasoTextos {...paso} alTerminar={() => setPaso({ tipo: 'listo', entidad: paso.entidad })} />}
      {paso.tipo === 'otraCuenta' && (
        <div className="aviso aviso--info" role="status">
          <p>Ya hay una cuenta activada con ese documento. Si es tuya, une las dos y te queda una sola con todo.</p>
          <p>
            <Link to="/perfil/unir" className="boton boton--primario">Unir mis cuentas</Link>
          </p>
        </div>
      )}
      {paso.tipo === 'listo' && (
        <div className="aviso aviso--exito" role="status">
          <p>Listo. Ya puedes ver lo tuyo en {paso.entidad} con esta misma cuenta.</p>
          <p>
            <Link to="/cooperativas" className="boton boton--primario">Ver mis entidades</Link>
          </p>
        </div>
      )}
      <p>
        <Link to="/perfil">Volver a mi perfil</Link>
      </p>
    </section>
  )
}

function PasoTextos({ permiso, entidad, textos, alTerminar }: { permiso: string; entidad: string; textos: TextoParaAceptar[]; alTerminar: () => void }) {
  const clienteDeConsultas = useQueryClient()
  const legales = useAceptaciones(textos)
  const ligar = useMutation({
    mutationFn: () => ligarDocumento.completar(permiso, legales.aceptaciones),
    onSuccess: async () => {
      alTerminar()
      await clienteDeConsultas.invalidateQueries({ queryKey: CLAVE_PERFIL })
    },
    onError: legales.revisarError,
  })
  return (
    <IndicadorDeCarga cargando={ligar.isPending} texto="Guardando…">
      <div className="formulario">
        <p className="aviso aviso--exito">Listo, confirmamos que eres tú ({entidad}).</p>
        <TextosLegales estado={legales} />
        <AvisoDeError error={ligar.error} />
        <div className="fila-de-botones">
          <button type="button" className="boton boton--primario" disabled={ligar.isPending || !legales.completas} onClick={() => ligar.mutate()}>
            Agregar mi documento
          </button>
        </div>
      </div>
    </IndicadorDeCarga>
  )
}
