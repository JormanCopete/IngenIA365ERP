import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { AvisoDeError } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { pesos } from '../../servicios/conceptos'
import { CLAVE_FINANZAS, conFiltros, finanzas, useCatalogo, type Catalogo, type Resumen } from '../../servicios/finanzas'
import { BarrasDeCategorias } from './BarrasDeCategorias'
import { FilaDeMovimiento } from './FilaDeMovimiento'
import { MedidorDePresupuesto } from './MedidorDePresupuesto'
import { GASTO, INGRESO } from './movimiento'
import { nombreDelPresupuesto } from './nombres'
import { diaCorto, escribirPeriodo, type Periodo } from './periodo'
import { BotonesDeRegistro, editar, useRegistro, type Abierto } from './Registrar'
import { SelectorDePeriodo, usePeriodo } from './SelectorDePeriodo'

/** US4 (FR-025): cómo va la persona en el período que escoja, y registrar de una vez. */
export function Tablero() {
  const catalogo = useCatalogo()
  const { periodo, cambiar } = usePeriodo(catalogo.data?.today)
  const registro = useRegistro(catalogo.data)
  const resumen = useQuery({
    queryKey: [CLAVE_FINANZAS, 'resumen', periodo?.desde ?? null, periodo?.hasta ?? null],
    queryFn: () => finanzas.resumen(periodo?.desde, periodo?.hasta),
    enabled: periodo !== null,
    placeholderData: keepPreviousData,
  })

  return (
    <section className="pagina">
      <h1>Mis finanzas</h1>
      {registro.avisos}
      {periodo && catalogo.data && <SelectorDePeriodo periodo={periodo} hoy={catalogo.data.today} cambiar={cambiar} />}
      <IndicadorDeCarga cargando={catalogo.isPending || resumen.isPending || resumen.isPlaceholderData} texto="Sumando…">
        <AvisoDeError error={catalogo.error ?? resumen.error} />
        {catalogo.data && resumen.data && periodo && (
          <Cifras resumen={resumen.data} catalogo={catalogo.data} periodo={periodo} abrir={registro.abrir} />
        )}
      </IndicadorDeCarga>
      {registro.ventana}
    </section>
  )
}

interface Props {
  resumen: Resumen
  catalogo: Catalogo
  periodo: Periodo
  abrir: (a: Abierto) => void
}

function Cifras({ resumen: r, catalogo, periodo, abrir }: Props) {
  const de = (clase: string) => r.categories.filter((c) => c.kind === clase)
  return (
    <div className="tablero">
      <section className="tarjeta balance" aria-label="Balance del período">
        <p className="balance__titulo">{r.balance < 0 ? 'Gastaste más de lo que entró' : 'Te queda en el período'}</p>
        <p className="balance__valor">{pesos(r.balance)}</p>
        <dl className="balance__partes">
          <div>
            <dt>Ingresos</dt>
            <dd>{pesos(r.income)}</dd>
          </div>
          <div>
            <dt>Gastos</dt>
            <dd>{pesos(r.expense)}</dd>
          </div>
          <div>
            <dt>Hoy en tus cuentas</dt>
            <dd>{pesos(r.accountsBalance)}</dd>
          </div>
        </dl>
        <BotonesDeRegistro catalogo={catalogo} abrir={abrir} />
      </section>

      {r.recent.length === 0 && (
        <p className="tarjeta">No hay nada registrado en este período. Empieza con tu último gasto: toma unos segundos.</p>
      )}

      <BarrasDeCategorias titulo="En qué se fue" partes={de(GASTO)} total={r.expense} catalogo={catalogo} periodo={periodo} />

      {r.budgets.length > 0 && (
        <section className="tarjeta">
          <h2>Tus presupuestos de hoy</h2>
          <ul className="medidores">
            {r.budgets.map((p) => (
              <li key={p.id}>
                <MedidorDePresupuesto nombre={nombreDelPresupuesto(p.categoryId, catalogo)} presupuesto={p} />
              </li>
            ))}
          </ul>
          <p>
            <Link to="/finanzas/presupuestos">Ver mis presupuestos</Link>
          </p>
        </section>
      )}

      <BarrasDeCategorias titulo="De dónde entró" partes={de(INGRESO)} total={r.income} catalogo={catalogo} periodo={periodo} />

      {r.recent.length > 0 && (
        <section>
          <h2>Lo último</h2>
          <ul className="renglones">
            {r.recent.map((m) => (
              <li key={m.id}>
                <FilaDeMovimiento movimiento={m} catalogo={catalogo} cuando={diaCorto(m.date, catalogo.today)} alTocar={() => abrir(editar(m))} />
              </li>
            ))}
          </ul>
          <p>
            <Link to={conFiltros('/finanzas/movimientos', escribirPeriodo(periodo))}>Ver todos los movimientos</Link>
          </p>
        </section>
      )}
    </div>
  )
}
