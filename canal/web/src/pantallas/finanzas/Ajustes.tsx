import { useState } from 'react'
import { useMutation } from '@tanstack/react-query'
import { AvisoDeError } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { Ventana } from '../../componentes/Ventana'
import { Icono } from '../../opciones/Icono'
import { pesos } from '../../servicios/conceptos'
import { descargarMisFinanzas, useCatalogo, type Categoria, type CuentaPropia } from '../../servicios/finanzas'
import { FormularioDeCategoria } from './FormularioDeCategoria'
import { FormularioDeCuenta } from './FormularioDeCuenta'
import { CLASES_DE_CUENTA, estiloDelColor, ICONO_DE_LA_CUENTA } from './nombres'

type Abierto = { que: 'cuenta'; actual: CuentaPropia | null } | { que: 'categoria'; actual: Categoria | null } | null

/** Las cuentas y categorías de la persona, y llevarse todo en Excel (FR-022 a FR-024, FR-028). */
export function Ajustes() {
  const catalogo = useCatalogo()
  const [abierto, setAbierto] = useState<Abierto>(null)
  const descargar = useMutation({ mutationFn: () => descargarMisFinanzas() })
  return (
    <section className="pagina">
      <h1>Ajustes de Mis finanzas</h1>
      <IndicadorDeCarga cargando={catalogo.isPending}>
        <AvisoDeError error={catalogo.error} />
        {catalogo.data && (
          <>
            <h2>Cuentas</h2>
            <ul className="renglones">
              {catalogo.data.accounts.map((c) => (
                <li key={c.id}>
                  <button type="button" className="renglon movimiento" onClick={() => setAbierto({ que: 'cuenta', actual: c })}>
                    <Icono nombre={ICONO_DE_LA_CUENTA[c.kind] ?? 'wallet'} />
                    <span className="renglon__nombre">
                      {c.name}
                      <span className="movimiento__detalle">
                        {[CLASES_DE_CUENTA[c.kind], c.isDefault && 'Predeterminada', !c.includeInBalance && 'No suma en el balance', c.archived && 'Archivada']
                          .filter(Boolean).join(' · ')}
                      </span>
                    </span>
                    <strong className="movimiento__valor">{pesos(c.balance)}</strong>
                  </button>
                </li>
              ))}
            </ul>
            <p>
              <button type="button" className="boton boton--secundario" onClick={() => setAbierto({ que: 'cuenta', actual: null })}>Agregar una cuenta</button>
            </p>
            <ListaDeCategorias titulo="Categorías de gastos" lista={catalogo.data.categories.filter((c) => c.kind === 'expense')}
              alTocar={(actual) => setAbierto({ que: 'categoria', actual })} />
            <ListaDeCategorias titulo="Categorías de ingresos" lista={catalogo.data.categories.filter((c) => c.kind === 'income')}
              alTocar={(actual) => setAbierto({ que: 'categoria', actual })} />
            <p>
              <button type="button" className="boton boton--secundario" onClick={() => setAbierto({ que: 'categoria', actual: null })}>
                Agregar una categoría
              </button>
            </p>
          </>
        )}
      </IndicadorDeCarga>
      <h2>Llévate tus datos</h2>
      <IndicadorDeCarga cargando={descargar.isPending} texto="Armando el archivo…">
        <p className="pagina__texto-suave">Un archivo de Excel con todos tus movimientos y tus cuentas.</p>
        <AvisoDeError error={descargar.error} />
        <p>
          <button type="button" className="boton boton--secundario" onClick={() => descargar.mutate()}>
            <Icono nombre="download" /> Descargar en Excel
          </button>
        </p>
      </IndicadorDeCarga>
      {abierto && catalogo.data && (
        <Ventana titulo={tituloDe(abierto)} alCerrar={() => setAbierto(null)}>
          {(cerrar) => abierto.que === 'cuenta'
            ? <FormularioDeCuenta actual={abierto.actual} cerrar={cerrar} />
            : <FormularioDeCategoria catalogo={catalogo.data} actual={abierto.actual} cerrar={cerrar} />}
        </Ventana>
      )}
    </section>
  )
}

function tituloDe(a: NonNullable<Abierto>): string {
  if (a.actual) return `Cambiar «${a.actual.name}»`
  return a.que === 'cuenta' ? 'Nueva cuenta' : 'Nueva categoría'
}

function ListaDeCategorias({ titulo, lista, alTocar }: { titulo: string; lista: Categoria[]; alTocar: (c: Categoria) => void }) {
  return (
    <>
      <h2>{titulo}</h2>
      <ul className="etiquetas">
        {lista.map((c) => (
          <li key={c.id}>
            <button type="button" className="etiqueta" style={estiloDelColor(c.color)} onClick={() => alTocar(c)}>
              <span className="ficha"><Icono nombre={c.icon} /></span>
              {c.name}
              {c.archived && <span className="pagina__texto-suave">(archivada)</span>}
            </button>
          </li>
        ))}
      </ul>
    </>
  )
}
