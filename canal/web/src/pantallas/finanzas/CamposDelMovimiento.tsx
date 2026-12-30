import { useId, type ReactNode } from 'react'
import { Campo } from '../../componentes/Formulario'
import { Icono } from '../../opciones/Icono'
import { errorDe, type Catalogo, type Categoria, type ErroresPorCampo } from '../../servicios/finanzas'
import { CampoDeValor } from './CampoDeValor'
import { CLASES, cambiarClaseDe, LARGO_DE_NOTA, TRASLADO, type BorradorDeMovimiento } from './movimiento'
import { estiloDelColor } from './nombres'

interface Props<T extends BorradorDeMovimiento> {
  borrador: T
  cambiar: (b: T) => void
  /** La cuenta, el destino y la categoría que ya tenía: siguen en la lista aunque estén archivadas. */
  antes?: BorradorDeMovimiento | undefined
  errores: ErroresPorCampo
  catalogo: Catalogo
  /** Lo propio de cada formulario: la fecha de un movimiento, o cada cuánto se repite. */
  children: ReactNode
}

/** Lo que comparten registrar un movimiento y programar uno que se repite. El valor y la categoría van primero: lo demás ya viene puesto. */
export function CamposDelMovimiento<T extends BorradorDeMovimiento>({ borrador: b, cambiar, antes, errores, catalogo, children }: Props<T>) {
  const grupo = useId()
  const cuentas = catalogo.accounts.filter((c) => !c.archived || c.id === antes?.accountId || c.id === antes?.toAccountId)
  const traslado = b.kind === TRASLADO
  return (
    <>
      <fieldset className="opciones-juntas">
        <legend className="solo-lectores">Qué vas a registrar</legend>
        {CLASES.map((c) => (
          <label key={c.clase}>
            <input type="radio" name={grupo} checked={b.kind === c.clase} onChange={() => cambiar(cambiarClaseDe(b, c.clase))} />
            <span>{c.nombre}</span>
          </label>
        ))}
      </fieldset>
      <CampoDeValor etiqueta="Valor" principal valor={b.amount} alCambiar={(amount) => cambiar({ ...b, amount })} error={errorDe(errores, 'amount')} />
      {!traslado && (
        <EscogerCategoria
          categorias={catalogo.categories.filter((c) => c.kind === b.kind && (!c.archived || c.id === antes?.categoryId))}
          elegida={b.categoryId}
          alElegir={(categoryId) => cambiar({ ...b, categoryId })}
          error={errores.categoryId}
        />
      )}
      <Campo etiqueta={traslado ? 'Sale de' : 'Cuenta'} error={errorDe(errores, 'accountId')}>
        {(p) => (
          <select className="campo__entrada" {...p} value={b.accountId} onChange={(e) => cambiar({ ...b, accountId: e.target.value })}>
            {cuentas.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </select>
        )}
      </Campo>
      {traslado && (
        <Campo etiqueta="Pasa a" error={errorDe(errores, 'toAccountId')}
          ayuda={cuentas.length < 2 ? 'Primero crea la otra cuenta en Ajustes.' : undefined}>
          {(p) => (
            <select className="campo__entrada" {...p} value={b.toAccountId ?? ''} onChange={(e) => cambiar({ ...b, toAccountId: e.target.value || null })}>
              <option value="">Escoge la cuenta</option>
              {cuentas.filter((c) => c.id !== b.accountId).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
          )}
        </Campo>
      )}
      {children}
      <Campo etiqueta="Nota (opcional)" error={errorDe(errores, 'note')}>
        {(p) => (
          <input className="campo__entrada" {...p} maxLength={LARGO_DE_NOTA} value={b.note} onChange={(e) => cambiar({ ...b, note: e.target.value })} />
        )}
      </Campo>
    </>
  )
}

interface PropsDeCategoria {
  categorias: Categoria[]
  elegida: string | null
  alElegir: (id: string) => void
  error?: string | undefined
}

/** Las categorías a la vista, con su ícono y su nombre: se escoge con un toque. */
function EscogerCategoria({ categorias, elegida, alElegir, error }: PropsDeCategoria) {
  const grupo = useId()
  return (
    <fieldset className="campo escoger" aria-describedby={error ? `${grupo}-error` : undefined}>
      <legend className="campo__etiqueta">Categoría</legend>
      <div className="escoger__lista">
        {categorias.map((c) => (
          <label key={c.id} className="escoger__opcion" style={estiloDelColor(c.color)}>
            <input type="radio" name={grupo} checked={elegida === c.id} onChange={() => alElegir(c.id)} />
            <span className="ficha"><Icono nombre={c.icon} /></span>
            <span className="escoger__nombre">{c.name}</span>
          </label>
        ))}
      </div>
      {error && <span className="campo__error" id={`${grupo}-error`}>{error}</span>}
    </fieldset>
  )
}
