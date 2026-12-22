import { useEffect, useState } from 'react'
import { useInfiniteQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { AvisoDeError } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { CLAVE_FINANZAS, finanzas, useCatalogo, type Catalogo, type Movimiento } from '../../servicios/finanzas'
import { FilaDeMovimiento } from './FilaDeMovimiento'
import { CLASES } from './movimiento'
import { nombreDelDia } from './periodo'
import { BotonesDeRegistro, editar, useRegistro } from './Registrar'
import { SelectorDePeriodo, usePeriodo } from './SelectorDePeriodo'

/** Cuánto se espera a que la persona termine de escribir lo que busca. */
const PAUSA_AL_ESCRIBIR_MS = 350

/** Los movimientos por día, del más nuevo al más viejo; tocar uno lo abre para cambiarlo o borrarlo. */
export function Movimientos() {
  const catalogo = useCatalogo()
  const { periodo, cambiar } = usePeriodo(catalogo.data?.today)
  const registro = useRegistro(catalogo.data)
  const [parametros, setParametros] = useSearchParams()
  const [busca, setBusca] = useState('')
  const [q, setQ] = useState('')
  useEffect(() => {
    const espera = window.setTimeout(() => setQ(busca.trim()), PAUSA_AL_ESCRIBIR_MS)
    return () => window.clearTimeout(espera)
  }, [busca])

  const [clase, cuenta, categoria] = [parametros.get('clase') ?? '', parametros.get('cuenta') ?? '', parametros.get('categoria') ?? '']
  const filtrar = (nombre: string, valor: string) =>
    setParametros((actuales) => {
      const nuevos = new URLSearchParams(actuales)
      if (valor) nuevos.set(nombre, valor)
      else nuevos.delete(nombre)
      return nuevos
    }, { replace: true })

  const filtros = { from: periodo?.desde, to: periodo?.hasta, kind: clase, account: cuenta, category: categoria, q }
  const consulta = useInfiniteQuery({
    queryKey: [CLAVE_FINANZAS, 'movimientos', filtros],
    queryFn: ({ pageParam }) => finanzas.movimientos({ ...filtros, cursor: pageParam }),
    initialPageParam: '',
    getNextPageParam: (ultima) => ultima.cursor || undefined,
    enabled: periodo !== null,
  })
  const lista = consulta.data?.pages.flatMap((p) => p.entries) ?? []
  const conFiltro = clase !== '' || cuenta !== '' || categoria !== '' || q !== ''

  return (
    <section className="pagina">
      <h1>Movimientos</h1>
      {registro.avisos}
      <AvisoDeError error={catalogo.error} />
      {catalogo.data && periodo && (
        <>
          <BotonesDeRegistro catalogo={catalogo.data} abrir={registro.abrir} />
          <SelectorDePeriodo periodo={periodo} hoy={catalogo.data.today} cambiar={cambiar} />
          <div className="filtros" role="search">
            <Filtro nombre="Clase" todos="Todo" valor={clase} alCambiar={(v) => filtrar('clase', v)}
              opciones={CLASES.map((c) => ({ id: c.clase, name: `${c.nombre}s` }))} />
            <Filtro nombre="Cuenta" todos="Todas las cuentas" valor={cuenta} alCambiar={(v) => filtrar('cuenta', v)} opciones={catalogo.data.accounts} />
            <Filtro nombre="Categoría" todos="Todas las categorías" valor={categoria} alCambiar={(v) => filtrar('categoria', v)}
              opciones={catalogo.data.categories} />
            <input type="search" className="campo__entrada" aria-label="Buscar en las notas" placeholder="Buscar en las notas" value={busca}
              maxLength={100} onChange={(e) => setBusca(e.target.value)} />
          </div>
        </>
      )}
      <IndicadorDeCarga cargando={consulta.isPending} texto="Buscando…">
        <AvisoDeError error={consulta.error} />
        {catalogo.data && consulta.data && (lista.length === 0
          ? <p className="tarjeta">{conFiltro ? 'Nada coincide con lo que buscas en este período.' : 'No hay nada registrado en este período.'}</p>
          : <PorDias lista={lista} catalogo={catalogo.data} alTocar={(m) => registro.abrir(editar(m))} />)}
        {consulta.hasNextPage && (
          <p>
            <button type="button" className="boton boton--secundario" disabled={consulta.isFetchingNextPage} onClick={() => void consulta.fetchNextPage()}>
              {consulta.isFetchingNextPage ? 'Buscando…' : 'Ver más'}
            </button>
          </p>
        )}
      </IndicadorDeCarga>
      {registro.ventana}
    </section>
  )
}

interface PropsDeFiltro {
  nombre: string
  todos: string
  valor: string
  opciones: { id: string; name: string }[]
  alCambiar: (valor: string) => void
}

function Filtro({ nombre, todos, valor, opciones, alCambiar }: PropsDeFiltro) {
  return (
    <select className="campo__entrada" aria-label={nombre} value={valor} onChange={(e) => alCambiar(e.target.value)}>
      <option value="">{todos}</option>
      {opciones.map((o) => <option key={o.id} value={o.id}>{o.name}</option>)}
    </select>
  )
}

function PorDias({ lista, catalogo, alTocar }: { lista: Movimiento[]; catalogo: Catalogo; alTocar: (m: Movimiento) => void }) {
  const dias = new Map<string, Movimiento[]>()
  for (const m of lista) dias.set(m.date, [...(dias.get(m.date) ?? []), m])
  return [...dias].map(([dia, deEseDia]) => (
    <section key={dia} className="dia">
      <h2>{nombreDelDia(dia, catalogo.today)}</h2>
      <ul className="renglones">
        {deEseDia.map((m) => (
          <li key={m.id}>
            <FilaDeMovimiento movimiento={m} catalogo={catalogo} alTocar={() => alTocar(m)} />
          </li>
        ))}
      </ul>
    </section>
  ))
}
