import { useState } from 'react'
import { useForm, useWatch } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router'
import { AvisoDeError, Campo, CamposDeIdentificacion, PasosDeCodigo } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { ErrorDelCanal } from '../../servicios/api'
import { alAbrirSesion, unirCuentas, type RespuestaDeInicio } from '../../servicios/identidad'
import { esquemaUnion, IDENTIFICACION_VACIA, identificacionDe, type DatosDeUnion } from '../../servicios/validaciones'
import { usePerfil } from '../../sesion/sesion'

type Paso = { tipo: 'cuenta' } | { tipo: 'codigo'; inicio: RespuestaDeInicio } | { tipo: 'listo' }

/** US2.5: quien tiene dos cuentas (una gratuita y otra con documento) las deja en una. Entra en la otra desde aquí, con clave y código. */
export function UnirCuentas() {
  const [paso, setPaso] = useState<Paso>({ tipo: 'cuenta' })
  const clienteDeConsultas = useQueryClient()
  return (
    <section className="pagina">
      <h1>Une tus cuentas</h1>
      {paso.tipo === 'cuenta' && <PasoCuenta alIniciar={(inicio) => setPaso({ tipo: 'codigo', inicio })} />}
      {paso.tipo === 'codigo' && (
        <>
          <p className="pagina__texto-suave">Para confirmar que la otra cuenta es tuya, te enviaremos un código a los datos de ella.</p>
          <PasosDeCodigo
            canales={paso.inicio.channels}
            enviar={(canal) => unirCuentas.enviar(paso.inicio.challengeId, canal)}
            verificar={async (codigo) => {
              await alAbrirSesion(await unirCuentas.verificar(paso.inicio.challengeId, codigo))
              setPaso({ tipo: 'listo' })
              // Cambian las entidades, los datos y las finanzas: se pide todo de nuevo.
              await clienteDeConsultas.invalidateQueries()
            }}
            textoDelBoton="Unir las dos"
          />
        </>
      )}
      {paso.tipo === 'listo' && (
        <div className="aviso aviso--exito" role="status">
          <p>Listo. Ahora tienes una sola cuenta, con lo que había en las dos.</p>
        </div>
      )}
      <p>
        <Link to="/perfil">Volver a mi perfil</Link>
      </p>
    </section>
  )
}

function PasoCuenta({ alIniciar }: { alIniciar: (r: RespuestaDeInicio) => void }) {
  const { data } = usePerfil()
  const [error, setError] = useState<unknown>(null)
  const { register, handleSubmit, control, formState, setError: marcar } = useForm<DatosDeUnion>({
    resolver: zodResolver(esquemaUnion),
    // La otra suele ser la de la otra clase.
    defaultValues: { ...IDENTIFICACION_VACIA, con: data?.account.hasDocument ? 'correo' : 'documento', password: '', currentPassword: '' },
  })
  const enviar = handleSubmit(async (datos) => {
    setError(null)
    try {
      alIniciar(await unirCuentas.iniciar(identificacionDe(datos), datos.password, datos.currentPassword))
    } catch (e) {
      // Hay dos claves en el formulario: se marca la que no era.
      if (e instanceof ErrorDelCanal && e.code === 'Canal.Clave.Incorrecta') marcar('currentPassword', { message: e.message }, { shouldFocus: true })
      else setError(e)
    }
  })
  return (
    <IndicadorDeCarga cargando={formState.isSubmitting} texto="Buscando la otra cuenta…">
      <form className="formulario" onSubmit={(e) => void enviar(e)} noValidate>
        <p className="pagina__texto-suave">
          Escribe los datos con los que entras a la otra. Quedan en una sola tus entidades y tus finanzas, y después sigues entrando con la clave
          de la cuenta que tiene tu documento.
        </p>
        <CamposDeIdentificacion
          con={useWatch({ control, name: 'con' })}
          campos={{ con: register('con'), documentType: register('documentType'), documentNumber: register('documentNumber'), email: register('email') }}
          errores={formState.errors}
        />
        <Campo etiqueta="Clave de esa cuenta" error={formState.errors.password}>
          {(p) => <input type="password" className="campo__entrada" autoComplete="off" {...p} {...register('password')} />}
        </Campo>
        <Campo etiqueta="Clave de la cuenta en la que estás" error={formState.errors.currentPassword}>
          {(p) => <input type="password" className="campo__entrada" autoComplete="current-password" {...p} {...register('currentPassword')} />}
        </Campo>
        <AvisoDeError error={error} />
        <div className="fila-de-botones">
          <button type="submit" className="boton boton--primario" disabled={formState.isSubmitting}>Continuar</button>
        </div>
      </form>
    </IndicadorDeCarga>
  )
}
