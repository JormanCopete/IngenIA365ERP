import { useId, useState, type FormEvent } from 'react'
import { AvisoDeError, Campo } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { Icono } from '../../opciones/Icono'
import { nuevoIdentificador } from '../../servicios/api'
import { errorDe, erroresDelServicio, finanzas, useCambio, type Catalogo, type Categoria, type ErroresPorCampo } from '../../servicios/finanzas'
import { BotonDeBorrar } from './BotonDeBorrar'
import { Casilla } from './FormularioDeCuenta'
import { estiloDelColor, nombreDelColor, nombreDelIcono } from './nombres'

const LARGO_DEL_NOMBRE = 40

export function FormularioDeCategoria({ catalogo, actual, cerrar }: { catalogo: Catalogo; actual: Categoria | null; cerrar: () => void }) {
  const grupo = useId()
  const [id] = useState(() => actual?.id ?? nuevoIdentificador())
  const [name, setName] = useState(actual?.name ?? '')
  const [kind, setKind] = useState(actual?.kind ?? 'expense')
  const [icon, setIcon] = useState(actual?.icon ?? 'tag')
  const [color, setColor] = useState(actual?.color ?? 'blue')
  const [archivada, setArchivada] = useState(actual?.archived ?? false)
  const [propios, setPropios] = useState<ErroresPorCampo>({})
  const guardar = useCambio(() => finanzas.guardarCategoria(id, { name: name.trim(), kind, icon, color, archived: archivada }), cerrar)
  const borrar = useCambio(() => finanzas.quitarCategoria(id), cerrar)
  const delServicio = erroresDelServicio(guardar.error)
  const errores = { ...delServicio, ...propios }

  const enviar = (e: FormEvent) => {
    e.preventDefault()
    const revisados: ErroresPorCampo = name.trim() ? {} : { name: 'Escribe un nombre.' }
    setPropios(revisados)
    if (!revisados.name) guardar.mutate(undefined)
  }

  return (
    <IndicadorDeCarga cargando={guardar.isPending || borrar.isPending} texto="Guardando…">
      <form className="formulario" onSubmit={enviar} noValidate>
        <Campo etiqueta="Nombre" error={errorDe(errores, 'name')}>
          {(p) => <input className="campo__entrada" data-foco="" {...p} maxLength={LARGO_DEL_NOMBRE} value={name} onChange={(e) => setName(e.target.value)} />}
        </Campo>
        {!actual && (
          <fieldset className="opciones-juntas">
            <legend className="solo-lectores">Es de</legend>
            {([['expense', 'Gastos'], ['income', 'Ingresos']] as const).map(([valor, nombre]) => (
              <label key={valor}>
                <input type="radio" name={`${grupo}-clase`} checked={kind === valor} onChange={() => setKind(valor)} />
                <span>{nombre}</span>
              </label>
            ))}
          </fieldset>
        )}
        <fieldset className="campo escoger" style={estiloDelColor(color)}>
          <legend className="campo__etiqueta">Ícono</legend>
          <div className="escoger__lista escoger__lista--fichas">
            {catalogo.icons.map((i) => (
              <label key={i} className="escoger__opcion">
                <input type="radio" name={`${grupo}-icono`} checked={icon === i} onChange={() => setIcon(i)} />
                <span className="ficha"><Icono nombre={i} /></span>
                <span className="solo-lectores">{nombreDelIcono(i)}</span>
              </label>
            ))}
          </div>
        </fieldset>
        <fieldset className="campo escoger">
          <legend className="campo__etiqueta">Color: {nombreDelColor(color).toLowerCase()}</legend>
          <div className="escoger__lista escoger__lista--fichas">
            {catalogo.colors.map((c) => (
              <label key={c} className="escoger__opcion" style={estiloDelColor(c)}>
                <input type="radio" name={`${grupo}-color`} checked={color === c} onChange={() => setColor(c)} />
                <span className="ficha ficha--llena" />
                <span className="solo-lectores">{nombreDelColor(c)}</span>
              </label>
            ))}
          </div>
        </fieldset>
        {actual && <Casilla marcada={archivada} alCambiar={setArchivada} texto="Archivada: ya no la uso, pero conservo lo registrado" />}
        {!('name' in delServicio) && <AvisoDeError error={guardar.error} />}
        <div className="fila-de-botones acciones-de-ventana">
          <button type="submit" className="boton boton--primario" disabled={guardar.isPending}>Guardar</button>
          <button type="button" className="boton boton--enlace" onClick={cerrar}>Cancelar</button>
        </div>
      </form>
      {actual && <BotonDeBorrar que="esta categoría" borrar={() => borrar.mutate(undefined)} ocupado={borrar.isPending} error={borrar.error} />}
    </IndicadorDeCarga>
  )
}
