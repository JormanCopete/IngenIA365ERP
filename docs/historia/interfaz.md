# Interfaz

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Sistema de diseño e indicador de carga

- Sistema de diseño en `src/Presentation/IngenIA365ERP.Shared/wwwroot/css/`:
  - `tokens.css` — única fuente de color, densidad, escala y contraste
  - `componentes.css` — clases de pantalla (`.pagina`, `.page-header`, `.toolbar`, `.info-card`, `.kpi-card`, `.data-grid`…)
  - Ninguna pantalla declara colores literales ni bloques `<style>` propios
  - **Indicador de carga por zona** (desde el 2026-09-13): toda grilla, formulario o panel que
    espera datos va dentro de `<IndicadorDeCarga Cargando="@_carga.Activa">` con una
    `EstadoDeCarga` por zona (`using var carga = _carga.Iniciar();` en el método que carga;
    se apaga sola). **Obligatorio en toda pantalla nueva o modificada** que cargue o guarde
    datos; está en todo Core y Nómina, y la prueba de arquitectura
    `LasPantallasDicenQueEstanCargando` lo exige en los módulos migrados (se amplía la lista
    `ModulosMigrados` al migrar otro). Receta: `docs/manual/indicador-de-carga.md`. El velo
    global (`ILoadingService`) no se usa para esto.

## Estándar de interfaz, etapa 2: el contexto y las tres reglas (feature 036, 2026-12-12)

> Esta sección es nueva: se escribió aquí, no viene de la guía raíz.

- **La guía raíz se partió.** Pesaba 173 KB y se leía entera en cada sesión; quedó en menos de 15 KB (principios, mapa, comandos,
  cómo se trabaja y dónde está cada cosa). La historia se movió tal cual a esta carpeta, por tema, y
  `tools/scripts/comprobar-historia-de-la-guia.mjs` comprueba que cada línea de la guía anterior sigue en algún lado. Lo que sólo
  importa en una carpeta vive en el `CLAUDE.md` de esa carpeta (`IngenIA365ERP.Shared`, las pantallas de Recaudo, Pos, Ventas,
  Compras, Contabilidad y Cartera, y `tests/`).
- **Una sola tabla del estándar**, `tools/scripts/estandar-de-interfaz.json`: necesidad → componente del kit → motor → existe, con
  los patrones de lo que no va en una pantalla. La leen las pruebas (`Helpers/EstandarDeInterfaz.cs`) y la revisión
  (`tools/scripts/revisar-pantalla.mjs`), que cuentan igual: comentarios fuera, línea por línea. `--todo` dice si las dos mitades
  siguen dando lo mismo.
- **Tres reglas con lista de pendientes que sólo se encoge**: `LasPantallasUsanElKit` (elementos directos y el motor de un
  componente que ya existe), `LasMedidasLasPoneElKit` (anchos, altos, tamaños de página, estilos y clases de componente) y
  `LasPantallasNoPasanDeSuTamano` (400 líneas). La lista guarda la cuenta de cada archivo; falla si sube, si aparece un archivo
  nuevo, y también si la entrada sobra o dice más de lo que hay, para que lo ganado no se pierda. Se baja a propósito con
  `ESTANDAR_ESCRIBIR_PENDIENTES=1` y sólo se reescribe entera (`todo`) en el cambio que marca «existe» un componente del kit.
- **Lo que se midió al congelar**: 613 pantallas; 4.258 elementos directos en 498 archivos (2.038 `<input>`, 1.073 `<select>`,
  734 `<table>`, 278 `<button>`, 71 `<textarea>`, 63 campos de formulario de Blazor y un `SfSpinner` suelto); 1.292 medidas
  propias en 273 archivos; 109 archivos de más de 400 líneas.
- **Las medidas del estándar no cuentan** aunque se escriban a mano: los cinco anchos de diálogo (`560px`, `720px`, `900px`,
  `1100px`, `100%`) y las variantes de botón (`e-primary`, `e-outline`, `e-danger`, `e-flat`, con `e-small`). Sin eso no habría
  manera de escribir bien un diálogo o un botón mientras `Dialogo` y `Boton` no existan.
- **El motor de un componente que todavía no existe se admite.** Cuando la etapa 3 marque «existe» un componente, sus usos
  directos entran a la lista en ese mismo cambio. `InputFile` no cuenta: los adjuntos tienen su propia regla.
- **La revisión al guardar** (`.claude/settings.json`, gancho de Claude Code sobre `Edit` y `Write`) avisa y no bloquea: calla si
  el archivo no cambió nada del estándar, y habla si sube su cuenta, si es nuevo e incumple, si lo recién tocado trae algo que no
  va, o si bajó y hay que bajar la lista.
- Recetas: `docs/manual/estandar-de-interfaz.md`, la habilidad `pantalla-nueva` y las guías de carpeta.
