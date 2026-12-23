// Estado de la sesión del asociado: el perfil (GET /me), la cooperativa elegida con su marca y la salida. El perfil
// vive sólo en la caché en memoria de TanStack Query (FR-030); salir la limpia entera.
//
// La sesión tiene dos niveles (feature 039): la completa, con sus relojes de siempre, y la personal, que queda abierta más tiempo si la persona
// lo pidió en este equipo. Al vencer la completa se baja a la personal: «Mis finanzas» sigue y para lo demás se pide la clave.
import { useCallback, useEffect, useRef } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Navigate, Outlet, useLocation, useNavigate } from 'react-router'
import { ErrorDelCanal, escucharSesion } from '../servicios/api'
import { ingreso, perfil as apiPerfil, type Perfil } from '../servicios/identidad'
import { useMarca } from '../marca/ContextoDeMarca'
import { IndicadorDeCarga } from '../componentes/IndicadorDeCarga'
import { AvisoDeSesion } from '../componentes/AvisoDeSesion'
import { Desbloquear } from '../pantallas/cuenta/Desbloquear'
import { EnEliminacion } from '../pantallas/cuenta/EnEliminacion'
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

/** Rutas de lo personal: no son de ninguna entidad, llevan la marca de Cuenta365 y siguen abiertas cuando la sesión baja. */
export function esRutaPersonal(ruta: string): boolean {
  return /^\/(finanzas|personal|cuenta)(\/|\?|$)/.test(ruta)
}

/** A dónde seguir después de ingresar: lo personal abre de una vez; lo demás pasa por elegir la entidad. */
export function rutaTrasIngresar(volver: string): string {
  return esRutaPersonal(volver) ? volver : `/cooperativas?volver=${encodeURIComponent(volver)}`
}

/** Lo que no es de una entidad y se conserva al bajar a lo personal. */
const CONSULTAS_PERSONALES = new Set<unknown>([CLAVE_PERFIL[0], 'plataforma', 'finanzas'])

/** Baja la pantalla a lo personal cuando vence la sesión completa: borra lo de la entidad de la memoria sin sacar a la persona. */
function useBajarALoPersonal() {
  const clienteDeConsultas = useQueryClient()
  return useCallback(() => {
    clienteDeConsultas.removeQueries({ predicate: (q) => !CONSULTAS_PERSONALES.has(q.queryKey[0]) })
    clienteDeConsultas.setQueryData<Perfil>(CLAVE_PERFIL, (p) => p && {
      ...p,
      tenant: null,
      session: { ...p.session, level: 'personal', tenantSelected: false },
    })
  }, [clienteDeConsultas])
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

/** Aplica la marca de la entidad elegida (o la de Cuenta365 si no hay, o si está en lo personal). */
function useMarcaDeLaSesion(datos: Perfil | undefined, enLoPersonal: boolean) {
  const { establecerMarca } = useMarca()
  const elegida = enLoPersonal ? null : (datos?.tenants.find((t) => t.tenantPublicId === datos.tenant) ?? null)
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
  const enLoPersonal = esRutaPersonal(ubicacion.pathname)
  const { data, error, isPending, fetchStatus, dataUpdatedAt, refetch } = usePerfil()
  useMarcaDeLaSesion(data, enLoPersonal)
  const bajar = useBajarALoPersonal()

  // El servicio negó algo porque la sesión bajó, la cuenta se está eliminando o faltan textos por aceptar: el perfil dice cuál.
  useEffect(
    () =>
      escucharSesion((evento) => {
        if (evento === 'cambio') void refetch()
      }),
    [refetch],
  )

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
      {data.deletion ? <EnEliminacion hasta={data.deletion.dueAt} /> : <Outlet />}
      <AvisoDeSesion
        key={data.session.level}
        sesion={data.session}
        {...(data.session.personalExpiresAt ? { alVencer: bajar, callado: enLoPersonal } : {})}
      />
    </>
  )
}

/** Rutas que piden la sesión completa: si bajó a la personal, primero la clave. */
export function RequiereSesionCompleta() {
  const { data } = usePerfil()
  return data?.session.level === 'personal' ? <Desbloquear /> : <Outlet />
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
