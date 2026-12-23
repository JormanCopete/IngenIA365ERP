import { usePerfil } from '../sesion/sesion'
import { visibles, type Opcion } from './opciones'

/** Las opciones de la entidad elegida que esta versión sabe abrir, en su orden, y si ofrece una en particular. */
export function useOpciones() {
  const { data } = usePerfil()
  const entidad = data?.tenants.find((t) => t.tenantPublicId === data.tenant) ?? null
  const opciones: Opcion[] = entidad ? visibles(entidad.options, 'entidad') : []
  return {
    entidad,
    opciones,
    ofrece: (...codigos: string[]) => opciones.some((o) => codigos.includes(o.code)),
    /** El nombre que la entidad le puso a la opción; si no la ofrece, el de siempre. */
    nombreDe: (codigo: string, deSiempre: string) => opciones.find((o) => o.code === codigo)?.name ?? deSiempre,
  }
}
