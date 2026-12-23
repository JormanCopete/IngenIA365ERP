import { createBrowserRouter, createHashRouter, type RouteObject } from 'react-router'
import { Armazon } from './componentes/Armazon'
import { EliminarCuenta } from './pantallas/cuenta/EliminarCuenta'
import { LigarDocumento } from './pantallas/cuenta/LigarDocumento'
import { Registro } from './pantallas/cuenta/Registro'
import { UnirCuentas } from './pantallas/cuenta/UnirCuentas'
import { Ajustes } from './pantallas/finanzas/Ajustes'
import { Movimientos } from './pantallas/finanzas/Movimientos'
import { Presupuestos } from './pantallas/finanzas/Presupuestos'
import { Recurrentes } from './pantallas/finanzas/Recurrentes'
import { RequiereFinanzas } from './pantallas/finanzas/RequiereFinanzas'
import { Tablero } from './pantallas/finanzas/Tablero'
import { Inicio } from './pantallas/Inicio'
import { Activacion } from './pantallas/activacion/Activacion'
import { InicioDeEntidad } from './pantallas/entidad/InicioDeEntidad'
import { Conceptos } from './pantallas/conceptos/Conceptos'
import { DetalleDeConcepto } from './pantallas/conceptos/DetalleDeConcepto'
import { Historial } from './pantallas/historial/Historial'
import { Documentos } from './pantallas/documentos/Documentos'
import { Credito } from './pantallas/credito/Credito'
import { Pagar } from './pantallas/pago/Pagar'
import { PagarServicios } from './pantallas/servicios/PagarServicios'
import { Retorno } from './pantallas/pago/Retorno'
import { Ingreso } from './pantallas/ingreso/Ingreso'
import { Recuperar } from './pantallas/ingreso/Recuperar'
import { Menu } from './pantallas/menu/Menu'
import { PaginaInformativa } from './pantallas/informacion/PaginaInformativa'
import { Perfil } from './pantallas/perfil/Perfil'
import { Personal } from './pantallas/personal/Personal'
import { Selector } from './pantallas/selector/Selector'
import { CREDITO, DOCUMENTOS, PAGAR, PAGOS, PRODUCTOS, SERVICIOS_DEL_VEHICULO } from './opciones/opciones'
import { RequiereOpcion } from './opciones/RequiereOpcion'
import { RequiereCooperativa, RequiereSesion, RequiereSesionCompleta } from './sesion/sesion'
import { PaginaLegal } from './pantallas/PaginaLegal'
import { PaginaNoEncontrada } from './pantallas/PaginaNoEncontrada'
import { PantallaDeError } from './pantallas/PantallaDeError'
import { detectarPlataforma, type NombreDePlataforma } from './plataforma'

/** Pantallas que sólo se abren si la entidad ofrece alguna de esas opciones (las mismas parejas que exige el servicio). */
const con = (opciones: string[], ...children: RouteObject[]): RouteObject => ({ element: <RequiereOpcion opciones={opciones} />, children })

/**
 * Rutas del canal. Las pantallas van en una ruta sin camino con su propio `errorElement`, para que un error en una
 * de ellas deje el encabezado y el pie; el del armazón atiende lo que falle en el armazón mismo.
 */
export const rutas: RouteObject[] = [
  {
    path: '/',
    element: <Armazon />,
    errorElement: <PantallaDeError />,
    children: [
      {
        errorElement: <PantallaDeError />,
        children: [
          { index: true, element: <Inicio /> },
          { path: 'ingreso', element: <Ingreso /> },
          { path: 'activar', element: <Activacion /> },
          { path: 'recuperar', element: <Recuperar /> },
          { path: 'registro', element: <Registro /> },
          // Pública: la piden las tiendas y la abre quien ya no tiene la app.
          { path: 'cuenta/eliminar', element: <EliminarCuenta /> },
          {
            element: <RequiereSesion />,
            children: [
              // Lo personal: abierto también cuando la sesión baja (feature 039).
              { path: 'menu', element: <Menu /> },
              { path: 'personal', element: <Personal /> },
              {
                path: 'finanzas',
                element: <RequiereFinanzas />,
                children: [
                  { index: true, element: <Tablero /> },
                  { path: 'movimientos', element: <Movimientos /> },
                  { path: 'presupuestos', element: <Presupuestos /> },
                  { path: 'recurrentes', element: <Recurrentes /> },
                  { path: 'ajustes', element: <Ajustes /> },
                ],
              },
              {
                element: <RequiereSesionCompleta />,
                children: [
                  { path: 'cooperativas', element: <Selector /> },
                  { path: 'perfil', element: <Perfil /> },
                  { path: 'perfil/documento', element: <LigarDocumento /> },
                  { path: 'perfil/unir', element: <UnirCuentas /> },
                  {
                    element: <RequiereCooperativa />,
                    children: [
                      { path: 'cooperativa', element: <InicioDeEntidad /> },
                      con(
                        [PRODUCTOS],
                        { path: 'cooperativa/productos', element: <Conceptos /> },
                        { path: 'cooperativa/conceptos/:clave', element: <DetalleDeConcepto /> },
                      ),
                      con([PAGAR], { path: 'cooperativa/pagar', element: <Pagar /> }),
                      con([SERVICIOS_DEL_VEHICULO], { path: 'cooperativa/servicios', element: <PagarServicios /> }),
                      con([PAGOS, PAGAR, SERVICIOS_DEL_VEHICULO], { path: 'cooperativa/pagos', element: <Historial /> }),
                      con([DOCUMENTOS], { path: 'cooperativa/documentos', element: <Documentos /> }),
                      con([CREDITO], { path: 'cooperativa/credito', element: <Credito /> }),
                      { path: 'cooperativa/informacion/:codigo', element: <PaginaInformativa zona="entidad" /> },
                      // Retorno de la pasarela (contracts/canal-api.md): en la app es la misma URL por App Link.
                      { path: 'pagos/:id/retorno', element: <Retorno /> },
                    ],
                  },
                ],
              },
            ],
          },
          { path: 'informacion/:codigo', element: <PaginaInformativa zona="plataforma" /> },
          { path: 'ayuda/terminos', element: <PaginaLegal tipo="terminos" /> },
          { path: 'ayuda/politica', element: <PaginaLegal tipo="politica" /> },
          { path: 'ayuda/preguntas', element: <PaginaLegal tipo="preguntas" /> },
          { path: '*', element: <PaginaNoEncontrada /> },
        ],
      },
    ],
  },
]

/**
 * En la PWA, rutas de navegador (`/pagos/…/retorno` es una URL real a la que vuelve la pasarela); en la app, que
 * sirve archivos locales, rutas de hash.
 */
export function crearEnrutador(plataforma: NombreDePlataforma = detectarPlataforma()) {
  return plataforma === 'app' ? createHashRouter(rutas) : createBrowserRouter(rutas)
}

export type Enrutador = ReturnType<typeof crearEnrutador>

let enrutadorUnico: Enrutador | undefined

/** El enrutador se crea una sola vez, fuera del árbol de React. */
export function obtenerEnrutador(): Enrutador {
  enrutadorUnico ??= crearEnrutador()
  return enrutadorUnico
}
