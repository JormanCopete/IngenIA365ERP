import { useState } from 'react'
import { Link } from 'react-router'
import { Icono } from '../../opciones/Icono'
import { pesos } from '../../servicios/conceptos'
import { conFiltros, type Catalogo, type ParteDelResumen } from '../../servicios/finanzas'
import { estiloDelColor } from './nombres'
import { escribirPeriodo, type Periodo } from './periodo'

/** Cuántas se ven sin tocar «Ver todas». */
const PRIMERAS = 6

function porcentaje(parte: number, total: number): string {
  const p = (parte / total) * 100
  return p > 0 && p < 1 ? 'menos de 1 %' : `${Math.round(p)} %`
}

interface Props {
  titulo: string
  partes: ParteDelResumen[]
  total: number
  catalogo: Catalogo
  periodo: Periodo
}

/**
 * En qué se fue (o de dónde entró) el dinero: de mayor a menor, con nombre, valor y porcentaje escritos. Barras y no torta: con más de cinco
 * partes una torta no se puede comparar, y el color de la categoría se repite.
 */
export function BarrasDeCategorias({ titulo, partes, total, catalogo, periodo }: Props) {
  const [todas, setTodas] = useState(false)
  if (partes.length === 0) return null
  const ordenadas = [...partes].sort((a, b) => b.total - a.total)
  const visibles = todas ? ordenadas : ordenadas.slice(0, PRIMERAS)
  return (
    <section className="tarjeta">
      <h2>{titulo}</h2>
      <ul className="barras">
        {visibles.map((p) => {
          const c = catalogo.categories.find((x) => x.id === p.categoryId)
          return (
            <li key={p.categoryId} style={estiloDelColor(c?.color)}>
              <Link to={conFiltros('/finanzas/movimientos', { ...escribirPeriodo(periodo), categoria: p.categoryId })} className="barras__fila">
                <span className="ficha"><Icono nombre={c?.icon ?? 'dots'} /></span>
                <span className="barras__texto">
                  <span>{c?.name ?? 'Sin categoría'}</span>
                  <span className="barras__cifras">
                    <strong>{pesos(p.total)}</strong> <span className="pagina__texto-suave">{porcentaje(p.total, total)}</span>
                  </span>
                </span>
                <span className="barras__riel" aria-hidden="true">
                  <span className="barras__barra" style={{ inlineSize: `${(p.total / total) * 100}%` }} />
                </span>
              </Link>
            </li>
          )
        })}
      </ul>
      {ordenadas.length > PRIMERAS && (
        <button type="button" className="boton boton--enlace" aria-expanded={todas} onClick={() => setTodas(!todas)}>
          {todas ? 'Ver menos' : `Ver las ${ordenadas.length}`}
        </button>
      )}
    </section>
  )
}
