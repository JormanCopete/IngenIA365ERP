import { useMutation, useQueryClient } from '@tanstack/react-query'
import { AvisoDeError } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { fechaLargaDelInstante } from '../../servicios/conceptos'
import { descargarMisFinanzas } from '../../servicios/finanzas'
import { eliminacion } from '../../servicios/identidad'
import { CLAVE_PERFIL, useSalir } from '../../sesion/sesion'

/** Pidió eliminar su cuenta y volvió antes del plazo (US7): la recupera, se lleva lo suyo o sale. No hay nada más abierto. */
export function EnEliminacion({ hasta }: { hasta: string }) {
  const clienteDeConsultas = useQueryClient()
  const salir = useSalir()
  const conservar = useMutation({
    mutationFn: eliminacion.cancelar,
    onSuccess: () => clienteDeConsultas.invalidateQueries({ queryKey: CLAVE_PERFIL }),
  })
  const descargar = useMutation({ mutationFn: () => descargarMisFinanzas() })
  return (
    <section className="pagina">
      <h1>Tu cuenta se va a eliminar</h1>
      <p>
        Pediste eliminarla y se borra el <strong>{fechaLargaDelInstante(hasta)}</strong>. Hasta ese día puedes conservarla con todo lo que tenía.
      </p>
      <IndicadorDeCarga cargando={conservar.isPending || descargar.isPending} texto="Un momento…">
        <AvisoDeError error={conservar.error ?? descargar.error} />
        <p className="fila-de-botones">
          <button type="button" className="boton boton--primario" onClick={() => conservar.mutate()}>Conservar mi cuenta</button>
          <button type="button" className="boton boton--secundario" onClick={() => descargar.mutate()}>Descargar mis finanzas</button>
          <button type="button" className="boton boton--enlace" onClick={() => void salir('salida')}>Salir</button>
        </p>
      </IndicadorDeCarga>
    </section>
  )
}
