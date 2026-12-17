import { useState } from 'react'
import { Link } from 'react-router'
import { Campo } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { pesos } from '../../servicios/conceptos'
import {
  claveDeServicio,
  descripcionDelRenglon,
  itemsDeServicios,
  precioFijo,
  problemaDelRenglon,
  SIN_PRECIO,
  sinPrecio,
  useServicios,
  type RenglonElegido,
} from '../../servicios/servicios'
import { usePerfil } from '../../sesion/sesion'
import { NoDisponible } from '../conceptos/Conceptos'
import { Resumen } from '../pago/Resumen'
import '../conceptos/Conceptos.css'
import '../pago/Pago.css'

/**
 * Feature 033, I5: pagar servicios del vehículo (radio, app y los conceptos de recaudo que la cooperativa ofrezca). Se arma
 * un renglón por servicio —el vehículo y el valor, que en los facturables lo pone la cooperativa— y se confirma con el mismo resumen de los demás pagos. Va aparte de
 * créditos, aportes y facturas; el ERP registra un registro por renglón.
 */
export function PagarServicios() {
  const { data: perfil } = usePerfil()
  const tenant = perfil?.tenant ?? null
  const elegida = perfil?.tenants.find((t) => t.tenantPublicId === tenant)
  const consulta = useServicios(tenant)

  const [renglones, setRenglones] = useState<RenglonElegido[]>([])
  const [servicio, setServicio] = useState('')
  const [vehiculo, setVehiculo] = useState('')
  const [valor, setValor] = useState('')
  const [problema, setProblema] = useState<string | null>(null)
  const [paso, setPaso] = useState<'armar' | 'resumen'>('armar')

  const catalogo = consulta.data
  const vehiculos = catalogo?.vehiculos ?? []
  const ofrecidos = catalogo?.servicios ?? []
  const elegido = ofrecidos.find((s) => `${s.tipo}:${s.codigo}` === servicio) ?? null
  const delVehiculo = vehiculos.find((v) => v.placa === vehiculo) ?? null
  const borrador: RenglonElegido | null = elegido ? { servicio: elegido, vehiculo: delVehiculo, valor } : null
  const fijo = borrador ? precioFijo(borrador) : null
  const items = itemsDeServicios(renglones)
  const total = items.reduce((s, i) => s + i.amount, 0)

  const agregar = () => {
    if (!borrador) {
      setProblema('Elige el servicio.')
      return
    }
    const p = problemaDelRenglon(borrador)
    if (p) {
      setProblema(p)
      return
    }
    const clave = claveDeServicio(borrador.servicio.tipo, borrador.servicio.codigo, borrador.vehiculo?.placa ?? null)
    if (items.some((i) => i.conceptKey === clave)) {
      setProblema('Ese servicio ya está en el pago.')
      return
    }
    setRenglones([...renglones, borrador])
    setServicio('')
    setVehiculo('')
    setValor('')
    setProblema(null)
  }

  return (
    <section className="pagina">
      <p>
        <Link to="/cooperativa">← Mis productos</Link>
      </p>
      <h1>{paso === 'armar' ? 'Pagar servicios del vehículo' : 'Confirma tu pago'}</h1>
      <IndicadorDeCarga cargando={consulta.isFetching} texto="Consultando los servicios…">
        {consulta.isError ? (
          <NoDisponible error={consulta.error} reintentar={() => void consulta.refetch()} />
        ) : !catalogo ? null : ofrecidos.length === 0 || !catalogo.destino ? (
          <div className="tarjeta">
            <p>{elegida?.displayName ?? 'Tu cooperativa'} no tiene servicios del vehículo para pagar en línea.</p>
          </div>
        ) : paso === 'armar' ? (
          <>
            <div className="tarjeta pago__concepto">
              <Campo etiqueta="Servicio">
                {(p) => (
                  <select
                    className="campo__entrada"
                    {...p}
                    value={servicio}
                    onChange={(e) => {
                      setServicio(e.target.value)
                      setValor('')
                      setProblema(null)
                    }}
                  >
                    <option value="">Elige el servicio</option>
                    {ofrecidos.map((s) => (
                      <option key={`${s.tipo}:${s.codigo}`} value={`${s.tipo}:${s.codigo}`}>
                        {s.nombre}
                      </option>
                    ))}
                  </select>
                )}
              </Campo>
              <Campo
                etiqueta={elegido?.tipo === 'Recaudo' ? 'Vehículo (opcional)' : 'Vehículo'}
                ayuda={vehiculos.length === 0 ? 'No tienes vehículos a tu nombre en la cooperativa.' : undefined}
              >
                {(p) => (
                  <select className="campo__entrada" {...p} value={vehiculo} onChange={(e) => setVehiculo(e.target.value)}>
                    <option value="">{elegido?.tipo === 'Recaudo' ? 'Sin vehículo' : 'Elige el vehículo'}</option>
                    {vehiculos.map((v) => (
                      <option key={v.placa} value={v.placa}>
                        {v.placa} · {v.numeroInterno}
                      </option>
                    ))}
                  </select>
                )}
              </Campo>
              {fijo !== null ? (
                <p className="pago__modalidad">Valor del servicio: {pesos(fijo)}</p>
              ) : elegido?.tipo === 'Facturacion' ? (
                borrador && sinPrecio(borrador) && <p className="pago__modalidad">{SIN_PRECIO}</p>
              ) : (
                <Campo
                  etiqueta="Valor"
                  ayuda={elegido?.valorMaximo ? `Hasta ${pesos(Math.floor(elegido.valorMaximo))}.` : 'En pesos, sin decimales.'}
                >
                  {(p) => <input className="campo__entrada" inputMode="numeric" {...p} value={valor} onChange={(e) => setValor(e.target.value)} />}
                </Campo>
              )}
              {problema && (
                <p className="campo__error" role="alert">
                  {problema}
                </p>
              )}
              <div className="fila-de-botones">
                <button type="button" className="boton" onClick={agregar}>
                  Agregar al pago
                </button>
              </div>
            </div>

            {renglones.length > 0 && (
              <div className="tarjeta">
                <table className="pago__tabla">
                  <caption>Lo que vas a pagar</caption>
                  <tbody>
                    {renglones.map((r, i) => (
                      <tr key={items[i]?.conceptKey}>
                        <td>{descripcionDelRenglon(r)}</td>
                        <td>{pesos(items[i]?.amount ?? 0)}</td>
                        <td>
                          <button type="button" className="boton boton--enlace" onClick={() => setRenglones(renglones.filter((_, j) => j !== i))}>
                            Quitar
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot>
                    <tr>
                      <th scope="row">Total</th>
                      <td>{pesos(total)}</td>
                      <td />
                    </tr>
                  </tfoot>
                </table>
              </div>
            )}
            <div className="fila-de-botones">
              <button type="button" className="boton boton--primario" onClick={() => setPaso('resumen')} disabled={renglones.length === 0}>
                Continuar
              </button>
            </div>
          </>
        ) : (
          <Resumen
            items={items}
            conceptos={renglones.map((r, i) => ({ conceptKey: items[i]?.conceptKey ?? '', description: descripcionDelRenglon(r) }))}
            destino={catalogo.destino}
            soporte={elegida?.support}
            alVolver={() => setPaso('armar')}
          />
        )}
      </IndicadorDeCarga>
    </section>
  )
}
