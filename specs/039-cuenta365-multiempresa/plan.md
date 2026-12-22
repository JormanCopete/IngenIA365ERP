# Implementation Plan: Cuenta365, app y web multiempresa del asociado

**Branch**: `039-cuenta365-multiempresa` | **Date**: 2026-12-21 | **Spec**: [spec.md](spec.md)

## Summary

El canal digital de la 021 pasa a ser **Cuenta365**: la misma cuenta y el mismo código para móvil y web, con un **catálogo de opciones**
que la plataforma pone a disposición y cada empresa enciende, ordena y renombra. El catálogo es el esqueleto: M2 a M6 (finanzas,
contenidos, campañas, medios de pago, votaciones, eventos) se enchufan como opciones nuevas.

Se construye **sobre lo que existe**: el ERP decide y guarda la configuración; el canal la copia cada cinco minutos (o al instante si el
ERP avisa), la hace cumplir en el servidor y la muestra. La app de ejemplo sirvió de guía funcional; no se reutiliza su código.

Este plan detalla **M1** y deja diseñadas M2 a M6. Cada entrega es un PR y se muestra al dueño antes de la siguiente.

## Technical Context

**Language/Version**: C# / .NET 10 (ERP), Go 1.26 (canal), TypeScript 5.9 + React 19 (web y app), MAUI 10 (envoltura)
**Primary Dependencies**: las que ya hay (MediatR, Carter, EF Core; pgx, River, sqlc, goose; TanStack Query, react-router, vite-plugin-pwa). Ninguna nueva en M1
**Storage**: base de cada cooperativa y base administrativa del ERP (PostgreSQL o SQL Server); PostgreSQL propio del canal
**Testing**: xUnit (Application, Architecture, integración), `go test` con testcontainers, Vitest, Playwright
**Target Platform**: Android 7+, iOS 15+, navegadores actuales (PWA instalable)
**Project Type**: módulo del ERP + sistema satélite con interfaz web y móvil
**Performance Goals**: un cambio de opciones se ve en ≤ 15 minutos (SC de la spec); comprobar una opción no suma consultas al ERP
**Constraints**: el canal nunca abre bases del ERP; nada de datos de cooperativas en el repositorio; una versión vieja de la app no se rompe con una opción nueva; ERP y canal se despliegan en cualquier orden
**Scale/Scope**: decenas de empresas, decenas de miles de personas; M1: 3 tablas en el ERP, 2 cambios en el canal, 2 pantallas del ERP, 6 de la app

## Constitution Check

| # | Principio | Estado | Nota |
|---|---|---|---|
| I | Spec-First | PASS | Spec aprobada el 2026-12-21; decisiones en Clarifications |
| II | Clean Architecture | PASS | Catálogo en Domain, puro; reglas en Application |
| III | CQRS + MediatR | PASS | Comandos con validador; las rutas sólo reenvían |
| IV | Una base por cooperativa | PASS | Lo de la empresa, en su base; lo de la plataforma, en la administrativa; el directorio abre cada base como hoy |
| V | Persona maestra | PASS | El canal sigue guardando sólo documento y PublicId. M2: la cuenta personal no es una persona del ERP |
| VI | PublicId | PASS | Las opciones del catálogo viajan por código; las propias, por PublicId |
| VII | Baja lógica y auditoría | PASS* | M1 sin excepciones. M2: ver Complexity Tracking |
| VIII | Validación dual | PASS | Validador, pantalla y, en el canal, comprobación en cada petición |
| IX | Errores visibles | PASS | Una opción apagada responde 403 con mensaje; el ERP dice qué requisito falta |
| X | Trazabilidad | PASS | `AuditBehavior` + evento con antes y después (FR-019) |
| XI | Inmutabilidad contable | N/A | M1 no toca libros. M4: el código de caja termina en un recibo normal |
| XII | Migraciones | PASS | En par, aditivas y reversibles; goose con Down |
| UI | Estándar de interfaz | PASS | Pantallas nuevas con el kit y su plantilla |
| Satélite | Reglas 1–9 | PASS | Todo por `/api/canal/v1`; sin saldos ni movimientos |

**Después del diseño**: sin cambios.

## Decisiones (el porqué está en [research.md](research.md))

| # | Decisión |
|---|---|
| D1 | El catálogo vive en el código del ERP; agregar una opción es una versión, encenderla es un dato |
| D2 | Tres capas: disponible (plataforma) → encendida (empresa) → cumple requisitos (sistema). Se muestra sólo si las tres dicen sí |
| D3 | Lo que hay hoy nace disponible y encendido; lo nuevo nace **no disponible** |
| D4 | El ERP publica la lista ya resuelta; el canal no conoce las reglas, sólo la hace cumplir |
| D5 | Un ERP que aún no manda opciones equivale a «las de hoy»: el orden de despliegue no importa |
| D6 | Apagar «Pagar» impide pagos nuevos; los que están en curso se resuelven igual |
| D7 | Los enlaces y páginas propias son opciones con contenido, sin HTML: un Markdown corto que la app dibuja |
| D8 | El logo es el de los impresos: no se pide otra vez |
| D9 | La persona lee «entidad»; el ERP sigue diciendo «cooperativa» |
| D10 | Lo que el asociado no ve (carpeta `canal/`, variables, tokens, permisos) no cambia de nombre |
| D11 | M2: una sola sesión con dos niveles; el personal se pide por equipo y nunca vuelve a subir solo (R10) |
| D12 | M2: el registro está cerrado hasta que la plataforma publique sus textos legales (R12, R13) |
| D13 | M2: el documento se liga con el código al contacto que tiene la empresa; unir exige ingresar en las dos (R14) |
| D14 | M2: eliminar da 30 días para arrepentirse y después suprime de verdad (R15) |
| D15 | M2: el identificador de lo que se anota lo pone la app; las cifras salen de una sola consulta (R16) |

## Project Structure

```text
specs/039-cuenta365-multiempresa/   spec, plan, research, data-model, contracts/, quickstart, tasks

src/Core/IngenIA365ERP.Domain/Platform/CatalogoDeOpciones.cs           catálogo, zonas, íconos
src/Core/IngenIA365ERP.Domain/Entities/Channel/ChannelOption.cs        opción de la empresa
src/Core/IngenIA365ERP.Domain/Entities/Admin/ChannelPlatformOption.cs  disponibilidad y opciones de la plataforma
src/Core/IngenIA365ERP.Application/Channel/Options/                    empresa: consulta, guardar, requisitos, lista resuelta
src/Core/IngenIA365ERP.Application/Platform/ChannelOptions/            maestro: disponibilidad y zonas pública y personal
src/Infrastructure/…/Configurations + migraciones en par (Application y Admin)
src/Presentation/IngenIA365ERP.API/Endpoints/{Channel,CanalServicio,Saas}
src/Presentation/IngenIA365ERP.Shared/Pages/Canal/Opciones.razor
src/Presentation/IngenIA365ERP.Shared/Pages/Security/MasterCuenta365.razor

canal/api/migrations/00008_opciones.sql
canal/api/internal/opciones/        lectura, herencia, comprobación y rutas
canal/web/src/opciones/             catálogo de pantallas, íconos, guarda de ruta
canal/web/src/pantallas/{Inicio,menu,informacion,personal}
canal/app/                          nombre, identificador e ícono
```

## Entregas

| Entrega | Qué agrega al esqueleto de M1 |
|---|---|
| **M1** | Catálogo, menú, zona pública, marca. Detalle en `tasks.md` |
| **M2** | Cuenta sin documento, sesión personal, eliminación, «Mis finanzas» en el canal |
| **M3** | Contenidos en la base de cada empresa y campañas en ambas; el canal los pide y no los guarda |
| **M4** | Selección de pasarela por destino, código de caja que Recaudo lee; Bre-B modelado y sin poder encenderse |
| **M5** | Votaciones en el canal; censo desde el ERP; urna separada del padrón |
| **M6** | Eventos en el canal; pase firmado; puerta con lista descargada |

El modelo y las reglas de M2 a M6 están en [data-model.md](data-model.md). Sus tareas se escriben al empezar cada una.

## Complexity Tracking

| Excepción | Por qué | Alternativa descartada |
|---|---|---|
| M2: supresión física de datos personales al eliminar la cuenta (Principio VII y regla 6 del satélite) | La ley de datos personales y las tiendas exigen poder irse. Se suprime lo personal; pagos y su auditoría se conservan | Sólo desactivar: no cumple ninguna de las dos |
| M2: el canal guarda finanzas (regla 4 del satélite) | No son de una empresa: las anota la persona y ninguna las ve | Guardarlas en un ERP: las expondría a esa empresa y quien no tiene empresa quedaría fuera |

Ambas están en la enmienda **2.2.0** de la constitución (reglas 4 y 6 de «Sistemas satélite»), que entra con M2 y espera el visto bueno del
dueño en su PR. M1 no las necesita.
