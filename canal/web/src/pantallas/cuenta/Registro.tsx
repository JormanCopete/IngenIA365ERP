import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { Link, useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'
import { AvisoDeError, Campo, PasosDeCodigo } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { TextosLegales, useAceptaciones } from '../../componentes/TextosLegales'
import { MIS_FINANZAS } from '../../opciones/opciones'
import { alAbrirSesion, registro, type TextoParaAceptar } from '../../servicios/identidad'
import { useZonas } from '../../servicios/opciones'
import { esquemaCorreo, esquemaDeRegistro, type DatosDeRegistroNuevo } from '../../servicios/validaciones'
import { CLAVE_PERFIL } from '../../sesion/sesion'

type Paso =
  | { tipo: 'correo' }
  | { tipo: 'codigo'; desafio: string; enviadoA: string }
  | { tipo: 'datos'; permiso: string; textos: TextoParaAceptar[]; tieneCuentaConDocumento: boolean }

/** US2 de la 039: la cuenta gratuita, sin entidad ni documento. Correo, código, nombre y clave. */
export function Registro() {
  const zonas = useZonas()
  const [paso, setPaso] = useState<Paso>({ tipo: 'correo' })
  const cerrado = zonas.data !== undefined && !zonas.data.registrationOpen

  return (
    <section className="pagina">
      <h1>Crea tu cuenta gratis</h1>
      {cerrado ? (
        <p className="aviso aviso--info" role="status">
          Todavía no estamos creando cuentas gratuitas. Si eres asociado de una entidad que usa Cuenta365, activa tu cuenta con tu documento.
        </p>
      ) : (
        <>
          <AvisoDeError error={zonas.error} />
          {paso.tipo === 'correo' && <PasoCorreo alIniciar={(desafio, enviadoA) => setPaso({ tipo: 'codigo', desafio, enviadoA })} />}
          {paso.tipo === 'codigo' && (
            <>
              <PasosDeCodigo
                canales={[{ kind: 'email', masked: paso.enviadoA }]}
                enviadoA={paso.enviadoA}
                enviar={() => registro.enviar(paso.desafio)}
                verificar={async (codigo) => {
                  const r = await registro.verificar(paso.desafio, codigo)
                  setPaso({ tipo: 'datos', permiso: r.registrationToken, textos: r.legalTexts, tieneCuentaConDocumento: r.hasDocumentAccount })
                }}
              />
              <p>
                <button type="button" className="boton boton--enlace" onClick={() => setPaso({ tipo: 'correo' })}>Usar otro correo</button>
              </p>
            </>
          )}
          {paso.tipo === 'datos' && <PasoDatos {...paso} ofreceFinanzas={zonas.data?.personal.some((o) => o.code === MIS_FINANZAS) ?? false} />}
        </>
      )}
      <p>
        ¿Ya tienes cuenta? <Link to="/ingreso">Ingresa aquí</Link>
      </p>
      <p>
        ¿Eres asociado de una entidad? <Link to="/activar">Activa tu cuenta con tu documento</Link>
      </p>
    </section>
  )
}

function PasoCorreo({ alIniciar }: { alIniciar: (desafio: string, enviadoA: string) => void }) {
  const [error, setError] = useState<unknown>(null)
  const { register, handleSubmit, formState } = useForm<{ value: string }>({ resolver: zodResolver(esquemaCorreo), defaultValues: { value: '' } })
  const enviar = handleSubmit(async ({ value }) => {
    setError(null)
    try {
      const r = await registro.iniciar(value)
      alIniciar(r.challengeId, r.sentTo)
    } catch (e) {
      setError(e)
    }
  })
  return (
    <IndicadorDeCarga cargando={formState.isSubmitting} texto="Enviando el código…">
      <form className="formulario" onSubmit={(e) => void enviar(e)} noValidate>
        <p className="pagina__texto-suave">Lleva tus ingresos y tus gastos en un solo lugar. No necesitas ser asociado de ninguna entidad.</p>
        <Campo etiqueta="Correo" error={formState.errors.value} ayuda="Con él ingresarás. Te enviamos un código para confirmar que es tuyo.">
          {(p) => <input className="campo__entrada" type="email" autoComplete="email" autoCapitalize="none" {...p} {...register('value')} />}
        </Campo>
        <AvisoDeError error={error} />
        <div className="fila-de-botones">
          <button type="submit" className="boton boton--primario" disabled={formState.isSubmitting}>Continuar</button>
        </div>
      </form>
    </IndicadorDeCarga>
  )
}

interface PropsDeDatos {
  permiso: string
  textos: TextoParaAceptar[]
  tieneCuentaConDocumento: boolean
  ofreceFinanzas: boolean
}

function PasoDatos({ permiso, textos, tieneCuentaConDocumento, ofreceFinanzas }: PropsDeDatos) {
  const navegar = useNavigate()
  const clienteDeConsultas = useQueryClient()
  const legales = useAceptaciones(textos)
  const [mayor, setMayor] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const { register, handleSubmit, formState } = useForm<DatosDeRegistroNuevo>({
    resolver: zodResolver(esquemaDeRegistro),
    defaultValues: { firstNames: '', lastNames: '', password: '', confirmacion: '' },
  })
  const enviar = handleSubmit(async ({ firstNames, lastNames, password }) => {
    setError(null)
    try {
      const abierta = await registro.completar({
        registrationToken: permiso, firstNames, lastNames, password, adult: mayor, acceptances: legales.aceptaciones,
      })
      await alAbrirSesion(abierta)
      await clienteDeConsultas.invalidateQueries({ queryKey: CLAVE_PERFIL })
      void navegar(ofreceFinanzas ? '/finanzas' : '/personal', { replace: true })
    } catch (e) {
      legales.revisarError(e)
      setError(e)
    }
  })
  return (
    <IndicadorDeCarga cargando={formState.isSubmitting} texto="Creando tu cuenta…">
      <form className="formulario" onSubmit={(e) => void enviar(e)} noValidate>
        <p className="aviso aviso--exito">Listo, confirmamos tu correo.</p>
        {tieneCuentaConDocumento && (
          <p className="aviso aviso--info">
            Ya hay una cuenta activada con documento que usa este correo. Si es la tuya, <Link to="/ingreso">ingresa con tu documento</Link>: no
            necesitas otra.
          </p>
        )}
        <Campo etiqueta="Nombres" error={formState.errors.firstNames}>
          {(p) => <input className="campo__entrada" autoComplete="given-name" {...p} {...register('firstNames')} />}
        </Campo>
        <Campo etiqueta="Apellidos (opcional)" error={formState.errors.lastNames}>
          {(p) => <input className="campo__entrada" autoComplete="family-name" {...p} {...register('lastNames')} />}
        </Campo>
        <Campo etiqueta="Clave" error={formState.errors.password} ayuda="Al menos 8 caracteres, con letras y números.">
          {(p) => <input type="password" className="campo__entrada" autoComplete="new-password" {...p} {...register('password')} />}
        </Campo>
        <Campo etiqueta="Repite la clave" error={formState.errors.confirmacion}>
          {(p) => <input type="password" className="campo__entrada" autoComplete="new-password" {...p} {...register('confirmacion')} />}
        </Campo>
        <TextosLegales estado={legales} />
        <CasillaDeMayorDeEdad marcada={mayor} alCambiar={setMayor} />
        <AvisoDeError error={error} />
        <div className="fila-de-botones">
          <button type="submit" className="boton boton--primario" disabled={formState.isSubmitting || !legales.completas || !mayor}>
            Crear mi cuenta
          </button>
        </div>
      </form>
    </IndicadorDeCarga>
  )
}

export function CasillaDeMayorDeEdad({ marcada, alCambiar }: { marcada: boolean; alCambiar: (si: boolean) => void }) {
  return (
    <label className="campo--casilla">
      <input type="checkbox" checked={marcada} onChange={(e) => alCambiar(e.target.checked)} />
      Soy mayor de 18 años.
    </label>
  )
}
