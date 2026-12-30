import { useState } from 'react'
import type { Aceptacion, TextoParaAceptar } from '../servicios/identidad'

const NOMBRE_DEL_TEXTO: Record<string, string> = {
  Terms: 'Términos y condiciones',
  DataPolicy: 'Política de tratamiento de datos',
}

export const nombreDelTexto = (tipo: string) => NOMBRE_DEL_TEXTO[tipo] ?? tipo

const claveDe = (t: Aceptacion) => `${t.kind}:${t.version}`

/** Los textos por aceptar y cuáles lleva marcados. Todos se aceptan uno por uno: ninguno viene marcado. */
export function useAceptaciones(textos: TextoParaAceptar[]) {
  const [vigentes, setVigentes] = useState(textos)
  const [aceptados, setAceptados] = useState<Record<string, boolean>>({})
  return {
    vigentes,
    aceptados,
    marcar: (t: TextoParaAceptar, si: boolean) => setAceptados((a) => ({ ...a, [claveDe(t)]: si })),
    completas: vigentes.every((t) => aceptados[claveDe(t)]),
    aceptaciones: vigentes.map((t): Aceptacion => ({ kind: t.kind, version: t.version })),
    /** Si los textos cambiaron mientras tanto, el servicio manda los vigentes: se muestran para aceptarlos de nuevo. */
    revisarError: (error: unknown) => {
      const datos = (error as { data?: { legalTexts?: TextoParaAceptar[] } | null }).data
      if (!datos?.legalTexts) return
      setVigentes(datos.legalTexts)
      setAceptados({})
    },
  }
}

export function TextosLegales({ estado }: { estado: ReturnType<typeof useAceptaciones> }) {
  return estado.vigentes.map((t) => {
    const nombre = nombreDelTexto(t.kind)
    return (
      <div key={claveDe(t)} className="campo">
        <span className="campo__etiqueta">{nombre}</span>
        <div className="texto-legal" tabIndex={0} aria-label={nombre}>{t.content}</div>
        <label className="campo--casilla">
          <input type="checkbox" checked={Boolean(estado.aceptados[claveDe(t)])} onChange={(e) => estado.marcar(t, e.target.checked)} />
          Leí y acepto {nombre.toLowerCase()} (versión {t.version}).
        </label>
      </div>
    )
  })
}
