import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { Link, useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'
import { AvisoDeError, Campo, PasosDeCodigo } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { TextosLegales, useAceptaciones } from '../../componentes/TextosLegales'
import { activacion, alAbrirSesion, type RespuestaDeInicio, type Soporte, type TextoParaAceptar } from '../../servicios/identidad'
import { esquemaClaveNueva, type DatosDeClaveNueva } from '../../servicios/validaciones'
import { CLAVE_PERFIL } from '../../sesion/sesion'
import { PasoDocumento, SinDatos } from './PasosDelDocumento'

type Paso =
  | { tipo: 'documento' }
  | { tipo: 'codigo'; inicio: RespuestaDeInicio }
  | { tipo: 'sinDatos'; entidad: string; soporte?: Soporte | undefined }
  | { tipo: 'clave'; permiso: string; entidad: string; textos: TextoParaAceptar[] }
  | { tipo: 'yaActiva' }

/**
 * T073: activar la cuenta del canal (FR-016 a FR-020). La persona escribe su documento, recibe un código en el correo
 * o el celular que tiene su entidad validadora, crea su clave y acepta los textos.
 */
export function Activacion() {
  const [paso, setPaso] = useState<Paso>({ tipo: 'documento' })

  return (
    <section className="pagina">
      <h1>Activa tu cuenta</h1>
      {paso.tipo === 'documento' && <PasoDocumento iniciar={activacion.iniciar} alIniciar={(inicio) => setPaso(inicio.needsEntityUpdate
        ? { tipo: 'sinDatos', entidad: inicio.entityName ?? 'tu entidad', soporte: inicio.support }
        : { tipo: 'codigo', inicio })} />}
      {paso.tipo === 'codigo' && (
        <>
          <p className="pagina__texto-suave">
            Para confirmar que eres tú, te enviaremos un código a los datos que tiene registrados tu entidad.
          </p>
          <PasosDeCodigo
            canales={paso.inicio.channels}
            enviar={(canal) => activacion.enviar(paso.inicio.challengeId, canal)}
            verificar={async (codigo) => {
              const r = await activacion.verificar(paso.inicio.challengeId, codigo)
              if (r.alreadyActive) {
                setPaso({ tipo: 'yaActiva' })
                return
              }
              setPaso({ tipo: 'clave', permiso: r.activationToken ?? '', entidad: r.entityName ?? '', textos: r.legalTexts ?? [] })
            }}
          />
        </>
      )}
      {paso.tipo === 'sinDatos' && <SinDatos entidad={paso.entidad} soporte={paso.soporte} />}
      {paso.tipo === 'clave' && <PasoClave permiso={paso.permiso} entidad={paso.entidad} textos={paso.textos} />}
      {paso.tipo === 'yaActiva' && (
        <div className="aviso aviso--info" role="status">
          <p>Ya tienes una cuenta en Cuenta365.</p>
          <p className="fila-de-botones">
            <Link to="/ingreso" className="boton boton--primario">Ingresar</Link>
            <Link to="/recuperar">Recuperar mi clave</Link>
          </p>
        </div>
      )}
      <p>
        ¿Ya activaste tu cuenta? <Link to="/ingreso">Ingresa aquí</Link>
      </p>
    </section>
  )
}

function PasoClave({ permiso, entidad, textos }: { permiso: string; entidad: string; textos: TextoParaAceptar[] }) {
  const navegar = useNavigate()
  const clienteDeConsultas = useQueryClient()
  const [error, setError] = useState<unknown>(null)
  const legales = useAceptaciones(textos)
  const { register, handleSubmit, formState } = useForm<DatosDeClaveNueva>({
    resolver: zodResolver(esquemaClaveNueva),
    defaultValues: { password: '', confirmacion: '' },
  })

  const enviar = handleSubmit(async ({ password }) => {
    setError(null)
    try {
      const sesion = await activacion.completar(permiso, password, legales.aceptaciones)
      await alAbrirSesion(sesion)
      await clienteDeConsultas.invalidateQueries({ queryKey: CLAVE_PERFIL })
      void navegar('/cooperativas', { replace: true })
    } catch (e) {
      legales.revisarError(e)
      setError(e)
    }
  })

  return (
    <IndicadorDeCarga cargando={formState.isSubmitting} texto="Activando tu cuenta…">
      <form className="formulario" onSubmit={(e) => void enviar(e)} noValidate>
        <p className="aviso aviso--exito">Listo, confirmamos que eres tú{entidad ? ` (${entidad})` : ''}. Ahora crea tu clave.</p>
        <Campo etiqueta="Clave" error={formState.errors.password} ayuda="Al menos 8 caracteres, con letras y números.">
          {(p) => <input type="password" className="campo__entrada" autoComplete="new-password" {...p} {...register('password')} />}
        </Campo>
        <Campo etiqueta="Repite la clave" error={formState.errors.confirmacion}>
          {(p) => <input type="password" className="campo__entrada" autoComplete="new-password" {...p} {...register('confirmacion')} />}
        </Campo>
        <TextosLegales estado={legales} />
        <AvisoDeError error={error} />
        <div className="fila-de-botones">
          <button type="submit" className="boton boton--primario" disabled={formState.isSubmitting || !legales.completas}>
            Activar mi cuenta
          </button>
        </div>
      </form>
    </IndicadorDeCarga>
  )
}
