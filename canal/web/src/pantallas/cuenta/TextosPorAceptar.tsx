import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router'
import { AvisoDeError } from '../../componentes/Formulario'
import { IndicadorDeCarga } from '../../componentes/IndicadorDeCarga'
import { TextosLegales, useAceptaciones } from '../../componentes/TextosLegales'
import { textosDeCuenta365, type EstadoDeLosTextos } from '../../servicios/identidad'
import { CLAVE_PERFIL } from '../../sesion/sesion'
import { CasillaDeMayorDeEdad } from './Registro'

/** Antes de guardar algo suyo en Cuenta365, la persona acepta los textos de la plataforma; también cuando salen nuevos (FR-034). */
export function TextosPorAceptar() {
  const consulta = useQuery({ queryKey: ['textos-pendientes'], queryFn: textosDeCuenta365.pendientes, staleTime: 0, gcTime: 0 })
  return (
    <section className="pagina">
      <h1>Antes de seguir</h1>
      <p className="pagina__texto-suave">
        Lo que registras aquí es tuyo y lo guarda Cuenta365, no tu entidad. Léelo y acéptalo para empezar.
      </p>
      <IndicadorDeCarga cargando={consulta.isPending} texto="Cargando…">
        <AvisoDeError error={consulta.error} />
        {consulta.data && <Aceptar estado={consulta.data} />}
      </IndicadorDeCarga>
      <p>
        <Link to="/personal">Ahora no</Link>
      </p>
    </section>
  )
}

function Aceptar({ estado }: { estado: EstadoDeLosTextos }) {
  const clienteDeConsultas = useQueryClient()
  const legales = useAceptaciones(estado.pending)
  const [mayor, setMayor] = useState(estado.adultDeclared)
  const aceptar = useMutation({
    mutationFn: () => textosDeCuenta365.aceptar(legales.aceptaciones, mayor),
    onSuccess: () => clienteDeConsultas.invalidateQueries({ queryKey: CLAVE_PERFIL }),
    onError: legales.revisarError,
  })
  return (
    <IndicadorDeCarga cargando={aceptar.isPending} texto="Guardando…">
      <div className="formulario">
        <TextosLegales estado={legales} />
        {!estado.adultDeclared && <CasillaDeMayorDeEdad marcada={mayor} alCambiar={setMayor} />}
        <AvisoDeError error={aceptar.error} />
        <div className="fila-de-botones">
          <button type="button" className="boton boton--primario" disabled={aceptar.isPending || !legales.completas || !mayor} onClick={() => aceptar.mutate()}>
            Aceptar y seguir
          </button>
        </div>
      </div>
    </IndicadorDeCarga>
  )
}
