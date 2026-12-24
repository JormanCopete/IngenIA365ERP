import { useSyncExternalStore } from 'react'
import { onlineManager } from '@tanstack/react-query'

const escuchar = (avisar: () => void) => onlineManager.subscribe(avisar)

export function useHayConexion(): boolean {
  return useSyncExternalStore(escuchar, () => onlineManager.isOnline())
}

/** Sin señal: lo dice en toda la app. Lo pendiente se consulta solo cuando vuelve. */
export function AvisoDeConexion() {
  const hay = useHayConexion()
  return (
    <div role="status" aria-live="polite" className={hay ? 'solo-lectores' : 'armazon__sin-conexion'}>
      {!hay && 'Sin conexión a internet. Seguimos apenas vuelva.'}
    </div>
  )
}
