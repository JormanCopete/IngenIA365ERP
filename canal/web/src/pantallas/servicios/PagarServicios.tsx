import { useState } from 'react'
import { Link } from 'react-router'
import { Campo } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { pesos } from '../../servicios/conceptos'
import {
  claveDelRenglon,
  combosAplicados,
  descripcionDelRenglon,
  descuentoDelCombo,
  precioFijo,
  problemaDelRenglon,
  renglonesDelPago,
  SIN_PRECIO,
  sinPrecio,
  useServicios,
  valorDelRenglon,
  type RenglonElegido,
} from '../../servicios/servicios'
import { usePerfil } from '../../sesion/sesion'
import { NoDisponible } from '../conceptos/Conceptos'
import { Resumen } from '../pago/Resumen'
import '../conceptos/Conceptos.css'
import '../pago/Pago.css'

/** El prefijo de un combo en la lista de servicios. */
const COMBO = 'Combo:'

/**
 * Feature 033, I5: pagar servicios del vehículo (radio, app y los conceptos de recaudo que la cooperativa ofrezca). Se arma
 * un renglón por servicio —el vehículo y el valor, que en los facturables lo pone la cooperativa— y se confirma con el mismo resumen de los demás pagos. Va aparte de
 * créditos, aportes y facturas; el ERP registra un registro por renglón. Un combo agrega sus servicios de una vez; si se
 * agregan por separado para el mismo vehículo, el descuento se aplica solo.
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
  const delPago = renglonesDelPago(renglones)
  const items = delPago.map((r) => r.item)
  const total = items.reduce((s, i) => s + i.amount, 0)
  const aplicados = combosAplicados(renglones)

  // Un combo se ofrece en la misma lista; su precio es el del vehículo que se elija.
  const combos = [...new Map(vehiculos.flatMap((v) => (v.combos ?? []).map((c) => [c.codigo, c] as const))).values()]
  const codigoDeCombo = servicio.startsWith(COMBO) ? servicio.slice(COMBO.length) : null
  const comboElegido = delVehiculo?.combos?.find((c) => c.codigo === codigoDeCombo) ?? null

  const limpiar = () => {
    setServicio('')
    setVehiculo('')
    setValor('')
    setProblema(null)
  }

  const agregarCombo = () => {
    if (!delVehiculo || !comboElegido) {
      setProblema(delVehiculo ? 'Ese vehículo no tiene este combo.' : 'Elige el vehículo.')
      return
    }
    const ya = new Set(renglones.map(claveDelRenglon))
    const nuevos = comboElegido.codigos
      .flatMap((codigo) => ofrecidos.filter((s) => s.tipo === 'Facturacion' && s.codigo === codigo))
      .map((s): RenglonElegido => ({ servicio: s, vehiculo: delVehiculo, valor: '' }))
      .filter((r) => !ya.has(claveDelRenglon(r)))
    if (nuevos.length === 0) {
      setProblema('Ese combo ya está en el pago.')
      return
    }
    setRenglones([...renglones, ...nuevos])
    limpiar()
  }

  const agregar = () => {
    if (codigoDeCombo !== null) {
      agregarCombo()
      return
    }
    if (!borrador) {
      setProblema('Elige el servicio.')
      return
    }
    const p = problemaDelRenglon(borrador)
    if (p) {
      setProblema(p)
      return
    }
    const clave = claveDelRenglon(borrador)
    if (renglones.some((r) => claveDelRenglon(r) === clave)) {
      setProblema('Ese servicio ya está en el pago.')
      return
    }
    setRenglones([...renglones, borrador])
    limpiar()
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
                    {combos.map((c) => (
                      <option key={c.codigo} value={COMBO + c.codigo}>
                        {c.nombre}
                      </option>
                    ))}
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
              {codigoDeCombo !== null ? (
                comboElegido ? (
                  <p className="pago__modalidad">
                    Valor del combo: {pesos(comboElegido.precio)}. Por separado cuesta {pesos(comboElegido.precioNormal)}: ahorras{' '}
                    {pesos(descuentoDelCombo(comboElegido))}.
                  </p>
                ) : (
                  delVehiculo && <p className="pago__modalidad">Ese vehículo no tiene este combo.</p>
                )
              ) : fijo !== null ? (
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
                      <tr key={claveDelRenglon(r)}>
                        <td>{descripcionDelRenglon(r)}</td>
                        <td>{pesos(valorDelRenglon(r))}</td>
                        <td>
                          <button type="button" className="boton boton--enlace" onClick={() => setRenglones(renglones.filter((_, j) => j !== i))}>
                            Quitar
                          </button>
                        </td>
                      </tr>
                    ))}
                    {aplicados.map((a) => (
                      <tr key={`${a.vehiculo.placa}:${a.combo.codigo}`}>
                        <td>
                          Descuento {a.combo.nombre} · {a.vehiculo.placa}
                        </td>
                        <td>−{pesos(descuentoDelCombo(a.combo))}</td>
                        <td />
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
            conceptos={delPago.map((r) => ({ conceptKey: r.item.conceptKey, description: r.descripcion }))}
            destino={catalogo.destino}
            soporte={elegida?.support}
            alVolver={() => setPaso('armar')}
          />
        )}
      </IndicadorDeCarga>
    </section>
  )
}
