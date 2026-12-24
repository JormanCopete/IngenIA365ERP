import { Fragment, useState, type ReactNode } from 'react'
import { AvisoDeSalida } from '../../componentes/AvisoDeSalida'
import { dominioDe } from '../../opciones/opciones'

// El texto de las páginas informativas: un Markdown corto (títulos, párrafos, listas, negrita, cursiva y enlaces https) que se convierte en
// elementos de React. Nunca se interpreta HTML: lo que no es una marca conocida sale escrito tal cual (contracts/opciones.md §D).

const EN_LINEA = /\*\*([^*]+)\*\*|\*([^*\s][^*]*)\*|\[([^\]]+)\]\((https:\/\/[^\s)]+)\)/g

function EnlaceDelTexto({ url, dominio, texto }: { url: string; dominio: string; texto: string }) {
  const [saliendo, setSaliendo] = useState(false)
  return (
    <>
      <button type="button" className="boton boton--enlace" aria-haspopup="dialog" onClick={() => setSaliendo(true)}>{texto}</button>
      {saliendo && <AvisoDeSalida url={url} dominio={dominio} alCerrar={() => setSaliendo(false)} />}
    </>
  )
}

function enLinea(texto: string): ReactNode[] {
  const partes: ReactNode[] = []
  let desde = 0
  for (const m of texto.matchAll(EN_LINEA)) {
    if (m.index > desde) partes.push(texto.slice(desde, m.index))
    const [todo, negrita, cursiva, nombre, url] = m
    const dominio = dominioDe(url)
    if (negrita) partes.push(<strong key={m.index}>{negrita}</strong>)
    else if (cursiva) partes.push(<em key={m.index}>{cursiva}</em>)
    else if (nombre && url && dominio) partes.push(<EnlaceDelTexto key={m.index} url={url} dominio={dominio} texto={nombre} />)
    else partes.push(todo)
    desde = m.index + todo.length
  }
  if (desde < texto.length) partes.push(texto.slice(desde))
  return partes
}

type Bloque =
  | { tipo: 'titulo'; nivel: 2 | 3; texto: string }
  | { tipo: 'lista'; numerada: boolean; renglones: string[] }
  | { tipo: 'parrafo'; renglones: string[] }

function bloquesDe(contenido: string): Bloque[] {
  const bloques: Bloque[] = []
  let abierto: Bloque | null = null
  for (const crudo of contenido.split(/\r?\n/)) {
    const renglon = crudo.trim()
    if (renglon === '') {
      abierto = null
      continue
    }
    const titulo = /^(#{1,6})\s+(.+)$/.exec(renglon)
    if (titulo?.[1] && titulo[2]) {
      // El título de la página ya es el de primer nivel.
      bloques.push({ tipo: 'titulo', nivel: titulo[1].length <= 2 ? 2 : 3, texto: titulo[2] })
      abierto = null
      continue
    }
    const vineta = /^[-*]\s+(.+)$/.exec(renglon)?.[1]
    const numero = /^\d{1,3}[.)]\s+(.+)$/.exec(renglon)?.[1]
    const item = vineta ?? numero
    if (item) {
      const numerada = vineta === undefined
      if (abierto?.tipo !== 'lista' || abierto.numerada !== numerada) {
        abierto = { tipo: 'lista', numerada, renglones: [] }
        bloques.push(abierto)
      }
      abierto.renglones.push(item)
      continue
    }
    if (abierto?.tipo !== 'parrafo') {
      abierto = { tipo: 'parrafo', renglones: [] }
      bloques.push(abierto)
    }
    abierto.renglones.push(renglon)
  }
  return bloques
}

function dibujar(b: Bloque): ReactNode {
  if (b.tipo === 'titulo') return b.nivel === 2 ? <h2>{enLinea(b.texto)}</h2> : <h3>{enLinea(b.texto)}</h3>
  if (b.tipo === 'lista') {
    const items = b.renglones.map((r, i) => <li key={i}>{enLinea(r)}</li>)
    return b.numerada ? <ol>{items}</ol> : <ul>{items}</ul>
  }
  return (
    <p>
      {b.renglones.map((r, i) => (
        <Fragment key={i}>
          {i > 0 && <br />}
          {enLinea(r)}
        </Fragment>
      ))}
    </p>
  )
}

export function TextoConFormato({ contenido }: { contenido: string }) {
  return <div className="texto-con-formato">{bloquesDe(contenido).map((b, i) => <Fragment key={i}>{dibujar(b)}</Fragment>)}</div>
}
