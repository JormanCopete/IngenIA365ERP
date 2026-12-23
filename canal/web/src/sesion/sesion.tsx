// Estado de la sesión del asociado: el perfil (GET /me), la cooperativa elegida con su marca y la salida. El perfil
// vive sólo en la caché en memoria de TanStack Query (FR-030); salir la limpia entera.
import { useCallback, useEffect, useRef } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Navigate, Outlet, useLocation, useNavigate } from 'react-router'
import { ErrorDelCanal } from '../servicios/api'
import { ingreso, perfil as apiPerfil, type Perfil } from '../servicios/identidad'
import { useMarca } from '../marca/ContextoDeMarca'
import { IndicadorDeCarga } from '../componentes/IndicadorDeCarga'
import { AvisoDeSesion } from '../componentes/AvisoDeSesion'
import { mensajeParaElUsuario } from '../servicios/consultas'

export const CLAVE_PERFIL = ['perfil'] as const

/** Motivo de una salida, para el mensaje en la pantalla de ingreso. */
export type MotivoDeSalida = 'inactividad' | 'maximo' | 'vencida' | 'salida'

export function usePerfil() {
  return useQuery<Perfil, ErrorDelCanal>({
    queryKey: CLAVE_PERFIL,
    queryFn: apiPerfil.leer,
    retry: (fallos, error) => error.esTransitorio && fallos < 1,
    staleTime: 30_000,
  })
}

/** El perfil que ya está en memoria, sin preguntarlo: para lo que rodea a todas las pantallas, también las que no piden ingreso. */
export function usePerfilSiHaySesion(): Perfil | undefined {
  return useQuery<Perfil, ErrorDelCanal>({ queryKey: CLAVE_PERFIL, queryFn: apiPerfil.leer, enabled: false }).data
}

/** La ruta actual, para volver a ella tras ingresar. */
export function rutaActual(ubicacion: { pathname: string; search: string }): string {
  return `${ubicacion.pathname}${ubicacion.search}`
}

/** Sólo rutas internas del canal: un `volver` que apunte afuera se ignora. */
export function rutaDeRegreso(valor: string | null, porDefecto = '/cooperativa'): string {
  if (!valor || !valor.startsWith('/') || valor.startsWith('//')) return porDefecto
  return valor
}

/** Cierra la sesión (en el servidor si todavía vive), limpia la memoria y lleva al ingreso. */
export function useSalir() {
  const clienteDeConsultas = useQueryClient()
  const navegar = useNavigate()
  const { establecerMarca } = useMarca()
  return useCallback(
    async (motivo: MotivoDeSalida, volver?: string) => {
      try {
        await ingreso.salir()
      } catch (error) {
        // La sesión puede haber terminado ya en el servidor; salir siempre sale.
        console.warn('[canal] El cierre de sesión en el servidor falló; se sale igual.', error)
      }
      clienteDeConsultas.clear()
      establecerMarca(null)
      const parametros = new URLSearchParams({ motivo })
      if (volver && motivo !== 'salida') parametros.set('volver', volver)
      void navegar(`/ingreso?${parametros.toString()}`, { replace: true })
    },
    [clienteDeConsultas, establecerMarca, navegar],
  )
}

/** Aplica la marca de la entidad elegida (o la de Cuenta365 si no hay). */
function useMarcaDeLaSesion(datos: Perfil | undefined) {
  const { establecerMarca } = useMarca()
  const elegida = datos?.tenants.find((t) => t.tenantPublicId === datos.tenant) ?? null
  const clave = elegida ? JSON.stringify([elegida.tenantPublicId, elegida.displayName, elegida.brand]) : ''
  useEffect(() => {
    establecerMarca(elegida ? { ...elegida.brand, displayName: elegida.displayName } : null)
    // Sólo cuando cambia la entidad elegida, su nombre, sus colores o su logo.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [clave, establecerMarca])
}

/** Con cuánta edad se vuelve a pedir el perfil al cambiar de pantalla: así un cambio de opciones se ve sin salir (FR-019). */
const PERFIL_VIEJO_MS = 5 * 60_000

/** Rutas que exigen sesión: sin ella, al ingreso con la ruta de regreso. Monta el aviso de vencimiento. */
export function RequiereSesion() {
  const ubicacion = useLocation()
  const { data, error, isPending, fetchStatus, dataUpdatedAt, refetch } = usePerfil()
  useMarcaDeLaSesion(data)

  // Al moverse, no por reloj: una consulta sola alargaría la sesión de quien ya no está.
  const actualizado = useRef(dataUpdatedAt)
  useEffect(() => {
    actualizado.current = dataUpdatedAt
  }, [dataUpdatedAt])
  useEffect(() => {
    if (actualizado.current > 0 && Date.now() - actualizado.current > PERFIL_VIEJO_MS) void refetch()
  }, [ubicacion.pathname, refetch])

  if (isPending && fetchStatus === 'paused') {
    return (
      <section className="pagina">
        <h1>No hay conexión</h1>
        <p className="pagina__texto-suave">Necesitamos internet para mostrarte tu información. Seguimos apenas vuelva.</p>
      </section>
    )
  }

  if (isPending) {
    return (
      <IndicadorDeCarga cargando texto="Cargando tu información…">
        <div className="pagina pagina--minima" />
      </IndicadorDeCarga>
    )
  }
  if (error) {
    if (error.status === 401) {
      return <Navigate to={`/ingreso?volver=${encodeURIComponent(rutaActual(ubicacion))}`} replace />
    }
    return (
      <section className="pagina">
        <p className="aviso aviso--error" role="alert">
          {mensajeParaElUsuario(error)}
        </p>
      </section>
    )
  }
  return (
    <>
      <Outlet />
      <AvisoDeSesion sesion={data.session} />
    </>
  )
}

/** Rutas de una entidad: sin entidad elegida, al selector. */
export function RequiereCooperativa() {
  const ubicacion = useLocation()
  const { data } = usePerfil()
  if (!data?.tenant) {
    return <Navigate to={`/cooperativas?volver=${encodeURIComponent(rutaActual(ubicacion))}`} replace />
  }
  return <Outlet />
}
