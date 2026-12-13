# Implantación

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Cotejo con cifras de referencia

- **Cotejo con cifras de referencia (2026-11-28, implantación)**: menú «Implantación», `/implantacion/cotejo/{cuentas|terceros|creditos|cuentas-de-asociados|asociados}`,
  un permiso por área (`Implantacion.Cotejo.Contabilidad/.Cartera/.Captaciones/.Asociados`, los siembra la API y los trae el rol integrado `Implantacion`, que sólo tiene esos cuatro). Se sube el archivo de la cooperativa,
  el ERP calcula al corte y dice partida por partida cuadra / diferencia / sólo en el ERP / sólo en la referencia; resumen por grupo, detalle y Excel.
  **Sin estado y sin migración**: no guarda el archivo; cada cotejo deja `Implantacion.Cotejo.Realizado` con la huella SHA-256. Motor puro
  `Application/Implantacion/Cotejo/MotorDeCotejo` y una `IFuenteDeCotejo` por opción, que leen por los puntos únicos de siempre (`MovimientosContables`,
  `CarteraAlCorte`, el libro de cuentas). Receta: `docs/manual/cotejo-cifras-de-referencia.md`.
