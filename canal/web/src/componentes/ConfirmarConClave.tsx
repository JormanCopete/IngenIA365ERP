import { useState, type ReactNode } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { AvisoDeError, Campo } from './Formulario'
import { IndicadorDeCarga } from './IndicadorDeCarga'
import { esquemaClaveEscrita } from '../servicios/validaciones'

interface Props {
  boton: string
  /** Lo que se ve mientras se hace. */
  haciendo: string
  alEnviar: (password: string) => Promise<void>
  /** Más botones al lado del principal. */
  children?: ReactNode
}

/** Confirmar con la clave algo que ya se explicó arriba: seguir después de una pausa, eliminar la cuenta. */
export function ConfirmarConClave({ boton, haciendo, alEnviar, children }: Props) {
  const [error, setError] = useState<unknown>(null)
  const { register, handleSubmit, formState, resetField } = useForm<{ password: string }>({
    resolver: zodResolver(esquemaClaveEscrita),
    defaultValues: { password: '' },
  })
  const enviar = handleSubmit(async ({ password }) => {
    setError(null)
    try {
      await alEnviar(password)
    } catch (e) {
      setError(e)
      resetField('password')
    }
  })
  return (
    <IndicadorDeCarga cargando={formState.isSubmitting} texto={haciendo}>
      <form className="formulario" onSubmit={(e) => void enviar(e)} noValidate>
        <Campo etiqueta="Clave" error={formState.errors.password}>
          {(p) => <input type="password" className="campo__entrada" autoComplete="current-password" {...p} {...register('password')} />}
        </Campo>
        <AvisoDeError error={error} />
        <div className="fila-de-botones">
          <button type="submit" className="boton boton--primario" disabled={formState.isSubmitting}>{boton}</button>
          {children}
        </div>
      </form>
    </IndicadorDeCarga>
  )
}
