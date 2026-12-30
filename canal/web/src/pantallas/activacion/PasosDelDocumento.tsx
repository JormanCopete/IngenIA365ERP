import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { AvisoDeError, CamposDeDocumento } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import type { Documento, RespuestaDeInicio, Soporte } from '../../servicios/identidad'
import { esquemaDocumento, type DatosDeDocumento } from '../../servicios/validaciones'

// Lo que comparten activar la cuenta y ligar el documento a una cuenta gratuita: escribirlo y saber qué hacer si la entidad no tiene contacto.

interface PropsDelDocumento {
  iniciar: (doc: Documento) => Promise<RespuestaDeInicio>
  alIniciar: (r: RespuestaDeInicio) => void
}

export function PasoDocumento({ iniciar, alIniciar }: PropsDelDocumento) {
  const [error, setError] = useState<unknown>(null)
  const { register, handleSubmit, formState } = useForm<DatosDeDocumento>({
    resolver: zodResolver(esquemaDocumento),
    defaultValues: { documentType: 'CC', documentNumber: '' },
  })
  const enviar = handleSubmit(async (datos) => {
    setError(null)
    try {
      alIniciar(await iniciar(datos))
    } catch (e) {
      setError(e)
    }
  })
  return (
    <IndicadorDeCarga cargando={formState.isSubmitting} texto="Buscando tus datos…">
      <form className="formulario" onSubmit={(e) => void enviar(e)} noValidate>
        <CamposDeDocumento tipo={register('documentType')} numero={register('documentNumber')} errores={formState.errors} />
        <AvisoDeError error={error} />
        <div className="fila-de-botones">
          <button type="submit" className="boton boton--primario" disabled={formState.isSubmitting}>Continuar</button>
        </div>
      </form>
    </IndicadorDeCarga>
  )
}

/** FR-019 de la 021: la entidad validadora no tiene a dónde enviar el código; no hay otro camino que acercarse a ella. */
export function SinDatos({ entidad, soporte }: { entidad: string; soporte?: Soporte | undefined }) {
  return (
    <div className="tarjeta" role="status">
      <p>
        {entidad} no tiene registrado un correo o un celular donde enviarte el código. Acércate o comunícate con ella para
        actualizar tus datos y vuelve a intentarlo.
      </p>
      {soporte && (soporte.phone || soporte.email || soporte.hours) && (
        <ul className="lista-simple">
          {soporte.phone && <li>Teléfono: {soporte.phone}</li>}
          {soporte.email && <li>Correo: {soporte.email}</li>}
          {soporte.hours && <li>Horario: {soporte.hours}</li>}
        </ul>
      )}
    </div>
  )
}
