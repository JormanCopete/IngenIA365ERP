// Las zonas de la plataforma (pública y personal), que se ven sin ingresar, y el texto de las páginas informativas.
import { useQuery } from '@tanstack/react-query'
import type { Opcion, Zona } from '../opciones/opciones'
import { api } from './api'

export interface ZonasDeLaPlataforma {
  public: Opcion[]
  personal: Opcion[]
  /** Se puede crear una cuenta gratuita: la plataforma ofrece lo personal y publicó sus textos. */
  registrationOpen: boolean
}

export interface PaginaInformativa {
  code: string
  name: string
  content: string
}

/** Cambian poco: una vez por visita basta. */
const FRESCO_MS = 5 * 60_000

export function useZonas() {
  return useQuery({
    queryKey: ['plataforma'],
    queryFn: () => api.get<ZonasDeLaPlataforma>('/platform'),
    staleTime: FRESCO_MS,
    // Sin señal también se pregunta: la PWA instalada responde con lo último que vio.
    networkMode: 'offlineFirst',
  })
}

export function usePaginaInformativa(zona: Zona, codigo: string, entidad: string | null) {
  const raiz = zona === 'entidad' ? '/pages/' : '/platform/pages/'
  return useQuery({
    queryKey: ['pagina', zona === 'entidad' ? entidad : 'plataforma', codigo],
    queryFn: () => api.get<PaginaInformativa>(raiz + encodeURIComponent(codigo)),
    staleTime: FRESCO_MS,
    networkMode: zona === 'entidad' ? 'online' : 'offlineFirst',
  })
}
