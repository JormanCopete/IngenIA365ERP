// Reglas de los formularios de identidad (zod), con los mensajes en español. El servicio vuelve a validar todo: aquí
// sólo se evita mandar lo que de seguro no pasa.
import { z } from 'zod'
import { TIPOS_DE_DOCUMENTO, type Identificacion } from './identidad'

const codigosDeTipo = TIPOS_DE_DOCUMENTO.map((t) => t.codigo) as [string, ...string[]]

export const esquemaDocumento = z.object({
  documentType: z.enum(codigosDeTipo, { error: 'Elige el tipo de documento.' }),
  documentNumber: z
    .string()
    .trim()
    .min(1, 'Escribe el número de documento.')
    .regex(/^[0-9A-Za-z.\s-]{3,25}$/, 'Escribe sólo números (y letras si es pasaporte).'),
})

export type DatosDeDocumento = z.infer<typeof esquemaDocumento>

const claveEscrita = z.object({ password: z.string().min(1, 'Escribe tu clave.') })

export const esquemaClaveEscrita = claveEscrita

const correoValido = z.email('Escribe un correo válido.')

/** Con qué se identifica la persona: su documento o su correo (feature 039). Sólo se revisa lo que escogió. */
export const esquemaIdentificacion = z
  .object({ con: z.enum(['documento', 'correo']), documentType: z.string(), documentNumber: z.string().trim(), email: z.string().trim() })
  .superRefine((d, contexto) => {
    const revisado = d.con === 'correo' ? z.object({ email: correoValido }).safeParse(d) : esquemaDocumento.safeParse(d)
    for (const p of revisado.error?.issues ?? []) contexto.addIssue({ code: 'custom', path: p.path, message: p.message })
  })

export type DatosDeIdentificacion = z.infer<typeof esquemaIdentificacion>

export const IDENTIFICACION_VACIA: DatosDeIdentificacion = { con: 'documento', documentType: 'CC', documentNumber: '', email: '' }

/** Lo que se manda al servicio: sólo lo que escogió. */
export function identificacionDe(d: DatosDeIdentificacion): Identificacion {
  return d.con === 'correo' ? { email: d.email } : { documentType: d.documentType, documentNumber: d.documentNumber }
}

export const esquemaIngreso = esquemaIdentificacion.and(claveEscrita)

/** Unir pide también la clave de la cuenta en la que está: una de las dos desaparece. */
export const esquemaUnion = esquemaIngreso.and(z.object({ currentPassword: z.string().min(1, 'Escribe tu clave.') }))

export type DatosDeUnion = z.infer<typeof esquemaUnion>

export type DatosDeIngreso = z.infer<typeof esquemaIngreso>

export const esquemaCodigo = z.object({
  code: z
    .string()
    .trim()
    .regex(/^\d{6}$/, 'El código tiene 6 dígitos.'),
})

/** La política del canal (R13): 8 a 72 caracteres, con letras y números. Las comunes las rechaza el servicio. */
export const esquemaClaveNueva = z
  .object({
    password: z
      .string()
      .min(8, 'La clave debe tener al menos 8 caracteres.')
      .max(72, 'Usa como máximo 72 caracteres.')
      .regex(/\p{L}/u, 'La clave debe combinar letras y números.')
      .regex(/\p{N}/u, 'La clave debe combinar letras y números.'),
    confirmacion: z.string(),
  })
  .refine((d) => d.password === d.confirmacion, { path: ['confirmacion'], message: 'Las dos claves no coinciden.' })

export type DatosDeClaveNueva = z.infer<typeof esquemaClaveNueva>

/** Registro gratuito: el nombre como la persona quiere que la saluden, y la clave. */
export const esquemaDeRegistro = z
  .object({
    firstNames: z.string().trim().min(1, 'Escribe tu nombre.').max(150, 'Usa como máximo 150 letras.'),
    lastNames: z.string().trim().max(150, 'Usa como máximo 150 letras.'),
  })
  .and(esquemaClaveNueva)

export type DatosDeRegistroNuevo = z.infer<typeof esquemaDeRegistro>

export const esquemaCorreo = z.object({
  value: z.string().trim().pipe(correoValido),
})

export const esquemaCelular = z.object({
  value: z
    .string()
    .transform((v) => v.replace(/\D/g, '').replace(/^57(?=3\d{9}$)/, ''))
    .pipe(z.string().regex(/^3\d{9}$/, 'Escribe un celular de 10 dígitos que empiece por 3.')),
})
