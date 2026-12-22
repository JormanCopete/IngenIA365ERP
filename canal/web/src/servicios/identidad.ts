// Llamadas de identidad del canal (contracts/canal-api.md §A, «Identidad»). Las pantallas no arman rutas ni cuerpos:
// usan estas funciones. Ningún secreto queda en el navegador: en la PWA la sesión y la credencial de dispositivo
// viajan en cookies HttpOnly; en la app el token se queda en memoria y la credencial va al almacén seguro.
import { api, direccionDelServicio, ErrorDelCanal, establecerTokenDeSesion, leerTokenDeSesion } from './api'
import { obtenerPlataforma } from '../plataforma'
import type { Opcion } from '../opciones/opciones'

export type TipoDeCanal = 'email' | 'sms'

export interface CanalOfrecido {
  kind: TipoDeCanal
  masked: string
}

export interface Soporte {
  phone?: string | null
  email?: string | null
  hours?: string | null
}

export interface RespuestaDeInicio {
  challengeId: string
  channels: CanalOfrecido[]
  needsEntityUpdate?: boolean
  entityName?: string
  support?: Soporte
}

export interface RespuestaDeEnvio {
  sentTo: string
  expiresAt: string
}

export interface EstadoDeSesion {
  inactivityMinutes: number
  idleExpiresAt: string
  expiresAt: string
  tenantSelected: boolean
  /** `full`, o `personal` cuando pasó el tiempo y sólo queda abierto lo personal (feature 039): para lo demás se pide la clave. */
  level: 'full' | 'personal'
  /** Hasta cuándo queda abierto lo personal en este equipo, si la persona lo pidió. */
  personalExpiresAt?: string
}

export interface RespuestaDeSesion {
  session: EstadoDeSesion
  token?: string
  deviceCredential?: string
}

export interface TextoParaAceptar {
  kind: string
  version: number
  content: string
}

export interface MarcaDelServicio {
  primary?: string | null
  secondary?: string | null
  logoUrl?: string | null
}

export interface CooperativaDelAsociado {
  tenantPublicId: string
  displayName: string
  brand: MarcaDelServicio
  support: Soporte
  inactivityMinutes: number
  /** Lo que la entidad ofrece en la app, en el orden que puso (feature 039). */
  options: Opcion[]
}

export interface Perfil {
  account: {
    firstNames: string
    lastNames: string
    /** Falso en quien se registró gratis y no ha ligado su documento. */
    hasDocument: boolean
    documentType: string | null
    documentNumberMasked: string | null
    emailMasked: string | null
    mobileMasked: string | null
    /** El correo con el que puede ingresar, si lo confirmó. */
    loginEmailMasked: string | null
  }
  tenants: CooperativaDelAsociado[]
  tenant: string | null
  session: EstadoDeSesion
  passkeysAvailable: boolean
  /** Le falta aceptar los textos de Cuenta365 (los de la entidad van aparte). */
  platformLegalPending: boolean
  /** Dejar abierto lo personal en este equipo: si se puede, si ya está pedido y por cuántos días. */
  personal: { canKeep: boolean; kept: boolean; days: number }
  /** Pidió eliminar la cuenta y todavía se puede arrepentir. */
  deletion: { requestedAt: string; dueAt: string } | null
}

export interface Dispositivo {
  id: string
  kind: 'browser' | 'android' | 'ios'
  label: string
  createdAt: string
  lastSeenAt: string
  trusted: boolean
  passkey: boolean
  current: boolean
}

export interface SesionAbierta {
  id: string
  deviceId: string | null
  label: string
  createdAt: string
  lastActivityAt: string
  current: boolean
}

export interface Documento {
  documentType: string
  documentNumber: string
}

/** Con qué se identifica: el documento, o el correo que confirmó. */
export type Identificacion = Documento | { email: string }

/** Tipos de documento con los que se entra (el catálogo del ERP que sirve para entrar). */
export const TIPOS_DE_DOCUMENTO = [
  { codigo: 'CC', nombre: 'Cédula de ciudadanía' },
  { codigo: 'CE', nombre: 'Cédula de extranjería' },
  { codigo: 'TI', nombre: 'Tarjeta de identidad' },
  { codigo: 'PA', nombre: 'Pasaporte' },
  { codigo: 'PPT', nombre: 'Permiso por protección temporal' },
  { codigo: 'PEP', nombre: 'Permiso especial de permanencia' },
] as const

/** En la app, deja en el almacén seguro la sesión que la persona quiere conservar, y quita la que ya no. En el navegador no hace nada. */
async function conservarSesion(token: string | null): Promise<void> {
  const plataforma = obtenerPlataforma()
  try {
    await (token ? plataforma.guardarSesion(token) : plataforma.borrarSesion())
  } catch (error) {
    // Sin ella, al volver a abrir la app se pide la clave: incómodo, no grave.
    console.warn('[canal] No se pudo guardar la sesión en el teléfono.', error)
  }
}

/** Al abrir una sesión: en la app guarda el token en memoria y la credencial de dispositivo en el almacén seguro. */
export async function alAbrirSesion(respuesta: RespuestaDeSesion): Promise<void> {
  if (respuesta.token) {
    establecerTokenDeSesion(respuesta.token)
    await conservarSesion(respuesta.session.personalExpiresAt ? respuesta.token : null)
  }
  if (respuesta.deviceCredential) {
    try {
      await obtenerPlataforma().guardarCredencial(respuesta.deviceCredential)
    } catch (error) {
      // Sin la credencial guardada, el próximo ingreso pide código: incómodo, no grave.
      console.warn('[canal] No se pudo guardar la credencial del dispositivo.', error)
    }
  }
}

// ------------------------------------------------------------------------------------------------- activación --

export const activacion = {
  iniciar: (doc: Documento) => api.post<RespuestaDeInicio>('/activation/start', doc),
  enviar: (challengeId: string, channel: TipoDeCanal) =>
    api.post<RespuestaDeEnvio>('/activation/send', { challengeId, channel }),
  verificar: (challengeId: string, code: string) =>
    api.post<{ activationToken?: string; entityName?: string; legalTexts?: TextoParaAceptar[]; alreadyActive?: boolean }>(
      '/activation/verify',
      { challengeId, code },
    ),
  completar: (activationToken: string, password: string, acceptances: { kind: string; version: number }[]) =>
    api.post<RespuestaDeSesion>('/activation/complete', { activationToken, password, acceptances }),
}

// ---------------------------------------------------------------------------------------------------- ingreso --

/** El ingreso abre sesión (dispositivo de confianza) o pide un código (dispositivo nuevo). */
export type RespuestaDeIngreso = RespuestaDeSesion | RespuestaDeInicio

export function pideCodigo(r: RespuestaDeIngreso): r is RespuestaDeInicio {
  return 'challengeId' in r
}

export const ingreso = {
  entrar: (quien: Identificacion, password: string, deviceCredential?: string) =>
    api.post<RespuestaDeIngreso>('/auth/login', { ...quien, password, ...(deviceCredential ? { deviceCredential } : {}) }),
  enviar: (challengeId: string, channel: TipoDeCanal) =>
    api.post<RespuestaDeEnvio>('/auth/login/send', { challengeId, channel }),
  verificar: (challengeId: string, code: string, trustDevice: boolean) =>
    api.post<RespuestaDeSesion>('/auth/login/verify', { challengeId, code, trustDevice }),
  salir: async () => {
    try {
      await api.post<undefined>('/auth/logout')
    } finally {
      await olvidarSesion()
    }
  },
}

/** Saca de este equipo lo que queda de la sesión (la cookie del navegador la quita el servicio). */
export async function olvidarSesion(): Promise<void> {
  establecerTokenDeSesion(null)
  await conservarSesion(null)
}

export const recuperacion = {
  iniciar: (quien: Identificacion) => api.post<RespuestaDeInicio>('/auth/recovery/start', quien),
  enviar: (challengeId: string, channel: TipoDeCanal) =>
    api.post<RespuestaDeEnvio>('/auth/recovery/send', { challengeId, channel }),
  verificar: (challengeId: string, code: string) =>
    api.post<{ recoveryToken: string }>('/auth/recovery/verify', { challengeId, code }),
  completar: (recoveryToken: string, password: string) =>
    api.post<undefined>('/auth/recovery/complete', { recoveryToken, password }),
}

// ---------------------------------------------------------------- cuenta gratuita y textos de Cuenta365 (039) --

/** Lo que se acepta: el tipo y la versión que se mostró. */
export interface Aceptacion {
  kind: string
  version: number
}

export interface DatosDeRegistro {
  registrationToken: string
  firstNames: string
  lastNames: string
  password: string
  adult: boolean
  acceptances: Aceptacion[]
}

export const registro = {
  iniciar: (email: string) => api.post<RespuestaDeEnvio & { challengeId: string }>('/register/start', { email }),
  enviar: (challengeId: string) => api.post<RespuestaDeEnvio>('/register/send', { challengeId, channel: 'email' }),
  verificar: (challengeId: string, code: string) =>
    api.post<{ registrationToken: string; legalTexts: TextoParaAceptar[]; hasDocumentAccount: boolean }>('/register/verify', { challengeId, code }),
  completar: (datos: DatosDeRegistro) => api.post<RespuestaDeSesion>('/register/complete', datos),
}

export interface EstadoDeLosTextos {
  pending: TextoParaAceptar[]
  adultDeclared: boolean
}

export const textosDeCuenta365 = {
  vigentes: () => api.get<{ legalTexts: TextoParaAceptar[] }>('/platform/legal'),
  pendientes: () => api.get<EstadoDeLosTextos>('/me/legal'),
  aceptar: (acceptances: Aceptacion[], adult: boolean) => api.post<EstadoDeLosTextos>('/me/legal', { acceptances, adult }),
}

/** Ligar el documento a la cuenta gratuita: los pasos de la activación, sin clave nueva. */
export const ligarDocumento = {
  iniciar: (doc: Documento) => api.post<RespuestaDeInicio>('/me/document/start', doc),
  enviar: (challengeId: string, channel: TipoDeCanal) => api.post<RespuestaDeEnvio>('/me/document/send', { challengeId, channel }),
  verificar: (challengeId: string, code: string) =>
    api.post<{ linkToken?: string; entityName?: string; legalTexts?: TextoParaAceptar[]; alreadyActive?: boolean }>('/me/document/verify', { challengeId, code }),
  completar: (linkToken: string, acceptances: Aceptacion[]) => api.post<undefined>('/me/document/complete', { linkToken, acceptances }),
}

/** Unir otra cuenta de la misma persona: se comprueba como si ingresara en ella. */
export const unirCuentas = {
  /** password es la de la otra cuenta; currentPassword, la de ésta. */
  iniciar: (quien: Identificacion, password: string, currentPassword: string) =>
    api.post<RespuestaDeInicio>('/me/merge/start', { ...quien, password, currentPassword }),
  enviar: (challengeId: string, channel: TipoDeCanal) => api.post<RespuestaDeEnvio>('/me/merge/send', { challengeId, channel }),
  verificar: (challengeId: string, code: string) => api.post<RespuestaDeSesion>('/me/merge/verify', { challengeId, code }),
}

export const eliminacion = {
  pedir: (password: string) => api.post<{ dueAt: string }>('/me/deletion', { password }),
  cancelar: () => api.post<undefined>('/me/deletion/cancel'),
}

// ------------------------------------------------------------------------------------------- sesión y perfil --

export const sesion = {
  estado: () => api.get<EstadoDeSesion>('/session'),
  seguir: () => api.post<EstadoDeSesion>('/session/keepalive'),
  elegirCooperativa: (tenantPublicId: string) =>
    api.post<{ tenant: CooperativaDelAsociado; session: EstadoDeSesion }>('/session/tenant', { tenantPublicId }),
  /** Con la clave, la sesión que había bajado a lo personal vuelve a ser completa. */
  desbloquear: (password: string) => api.post<RespuestaDeSesion>('/session/unlock', { password }),
  mantenerPersonal: async (keep: boolean) => {
    const estado = await api.put<EstadoDeSesion>('/session/personal', { keep })
    const token = leerTokenDeSesion()
    if (token) await conservarSesion(keep ? token : null)
    return estado
  },
}

/** La sesión guardada en el teléfono se busca una sola vez por apertura: si la persona cancela la huella, entra con su clave. */
let sesionGuardadaBuscada = false

async function abrirSesionGuardada(): Promise<void> {
  if (sesionGuardadaBuscada || leerTokenDeSesion() !== null) return
  sesionGuardadaBuscada = true
  try {
    const token = await obtenerPlataforma().leerSesion('Abre tu Cuenta365')
    if (token) establecerTokenDeSesion(token)
  } catch (error) {
    console.warn('[canal] No se pudo abrir la sesión guardada en el teléfono; se ingresa con la clave.', error)
  }
}

/** El logo viene como ruta del servicio: en la app, que corre desde archivos locales, hay que completarla con su host. */
async function leerPerfil(): Promise<Perfil> {
  await abrirSesionGuardada()
  let p: Perfil
  try {
    p = await api.get<Perfil>('/me')
  } catch (error) {
    if (error instanceof ErrorDelCanal && error.status === 401 && leerTokenDeSesion() !== null) await olvidarSesion()
    throw error
  }
  return { ...p, tenants: p.tenants.map((t) => ({ ...t, brand: { ...t.brand, logoUrl: direccionDelServicio(t.brand.logoUrl) } })) }
}

export const perfil = {
  leer: leerPerfil,
  pedirCambioDeContacto: (field: 'email' | 'mobile', value: string) =>
    api.post<{ challengeId: string; sentTo: string; expiresAt: string }>('/me/contact', { field, value }),
  reenviarCodigoDeContacto: (challengeId: string, channel: TipoDeCanal) =>
    api.post<RespuestaDeEnvio>('/me/contact/send', { challengeId, channel }),
  confirmarCambioDeContacto: (challengeId: string, code: string) =>
    api.post<{ field: string; masked: string }>('/me/contact/verify', { challengeId, code }),
  cambiarClave: (currentPassword: string, newPassword: string) =>
    api.post<undefined>('/me/password', { currentPassword, newPassword }),
  dispositivos: () => api.get<{ devices: Dispositivo[]; sessions: SesionAbierta[] }>('/me/devices'),
  revocarDispositivo: (id: string) => api.delete<undefined>(`/me/devices/${encodeURIComponent(id)}`),
  cerrarSesion: (id: string) => api.delete<undefined>(`/me/sessions/${encodeURIComponent(id)}`),
}
