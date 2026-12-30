import { useState } from 'react'
import { Link, Outlet, useLocation } from 'react-router'
import { useMarca } from '../marca/ContextoDeMarca'
import { LEMA_DEL_PRODUCTO, NOMBRE_DEL_PRODUCTO } from '../marca/producto'
import { Simbolo } from '../marca/Simbolo'
import { BarraDeOpciones } from '../opciones/BarraDeOpciones'
import { Icono } from '../opciones/Icono'
import { visibles } from '../opciones/opciones'
import { BarraDeFinanzas } from '../pantallas/finanzas/BarraDeFinanzas'
import { esRutaPersonal, usePerfilSiHaySesion } from '../sesion/sesion'
import { AvisoDeConexion } from './AvisoDeConexion'
import './Armazon.css'

/** Nombre y logo de la entidad elegida; sin entidad, los de Cuenta365. */
function RanuraDeMarca() {
  const { marca } = useMarca()
  const [logoFallido, setLogoFallido] = useState<string | null>(null)
  const mostrarLogo = marca.logoUrl !== null && marca.logoUrl !== logoFallido

  return (
    <Link to="/" className="marca">
      {marca.nombre === null && <Simbolo />}
      {mostrarLogo && marca.logoUrl && (
        <img
          className="marca__logo"
          src={marca.logoUrl}
          alt=""
          onError={() => {
            console.warn(`[canal] No se pudo cargar el logo de la entidad (${marca.logoUrl}); se muestra el nombre.`)
            setLogoFallido(marca.logoUrl)
          }}
        />
      )}
      <span className="marca__nombre">{marca.nombre ?? NOMBRE_DEL_PRODUCTO}</span>
    </Link>
  )
}

/** Armazón de toda pantalla: encabezado con la marca, accesos rápidos de la entidad o de Mis finanzas, contenido y pie con la información legal. */
export function Armazon() {
  // Se vuelve a pintar con cada pantalla: al salir, la barra se va con la sesión.
  const { pathname } = useLocation()
  const perfil = usePerfilSiHaySesion()
  const enLoPersonal = esRutaPersonal(pathname)
  const entidad = enLoPersonal ? undefined : perfil?.tenants.find((t) => t.tenantPublicId === perfil.tenant)
  const enFinanzas = pathname.startsWith('/finanzas') && perfil !== undefined && !perfil.deletion && !perfil.platformLegalPending

  return (
    <div className={entidad || enFinanzas ? 'armazon armazon--con-barra' : 'armazon'}>
      <header className="armazon__encabezado">
        <RanuraDeMarca />
        {entidad && (perfil?.tenants.length ?? 0) > 1 && (
          <Link to="/cooperativas" className="armazon__cambiar">
            <Icono nombre="switch" />
            <span>Cambiar de entidad</span>
          </Link>
        )}
        {!entidad && perfil && !perfil.deletion && pathname !== '/menu' && (enLoPersonal && perfil.tenants.length > 0 ? (
          <Link to="/cooperativa" className="armazon__cambiar">
            <Icono nombre="building" />
            <span>Ir a mi entidad</span>
          </Link>
        ) : (
          <Link to="/menu" className="armazon__cambiar">
            <Icono nombre="menu" />
            <span>Menú</span>
          </Link>
        ))}
      </header>
      <AvisoDeConexion />
      {enFinanzas && <BarraDeFinanzas />}
      {entidad && <BarraDeOpciones opciones={visibles(entidad.options, 'entidad')} />}
      <main className="armazon__contenido">
        <Outlet />
      </main>
      <footer className="armazon__pie">
        <nav aria-label="Información legal y ayuda">
          <ul className="armazon__enlaces">
            <li>
              <Link to="/ayuda/terminos">Términos y condiciones</Link>
            </li>
            <li>
              <Link to="/ayuda/politica">Política de tratamiento de datos</Link>
            </li>
            <li>
              <Link to="/ayuda/preguntas">Preguntas frecuentes</Link>
            </li>
          </ul>
        </nav>
        <p className="armazon__lema">
          {NOMBRE_DEL_PRODUCTO} · {LEMA_DEL_PRODUCTO}
        </p>
      </footer>
    </div>
  )
}
