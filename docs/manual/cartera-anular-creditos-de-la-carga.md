# Anular créditos de la carga inicial

Desde el 2026-12-01 (pedido del dueño). Sirve para corregir un **saldo inicial cargado por error** en la implantación: el crédito queda como si
no se hubiera cargado, con traza de quién, cuándo y por qué.

## Cuándo se puede

Un crédito se anula por aquí sólo si:

- entró con la **carga inicial** (no nació de una solicitud, una venta ni un cargo masivo);
- está **vigente**;
- su libro no tiene **nada más que el saldo inicial**: ni pagos, ni causación, ni ajuste del corte, ni novedades, ni cambios de plazo.

Si uno de los elegidos no cumple, **no se anula ninguno** y el mensaje dice cuál. Un crédito que ya tiene movimientos se corrige con una novedad
o una condonación (`cartera-novedades-y-condonaciones.md`).

## Cómo

1. Cartera → **Anular créditos de la carga** (permiso `Lending.Loans.VoidMigrated`; el administrador lo tiene).
2. Filtre por línea y, si quiere, por deudor, documento o número, y pulse **Buscar**. Sólo salen los créditos que se pueden anular, con su capital y
   su saldo inicial total (capital, intereses, mora, seguro…).
3. Marque los créditos (la casilla del encabezado marca todos), escriba el **motivo**, confirme que entiende y pulse **Anular**.

## Qué queda

- El crédito en estado **Anulado**, con el motivo y la fecha. Se ve en el estado de cuenta con «Incluir cancelados y cerrados».
- Una operación de reverso (`DRV-…`) que reversa el saldo inicial y el espejo de cada fila del saldo inicial: el saldo del crédito queda en cero.
- La auditoría de la operación (`Lending.Operation.Registered`, clase `MigratedLoanVoid`).

## Contabilidad

La anulación **no genera comprobante**, porque la carga tampoco lo generó: los saldos iniciales de Cartera entran a Contabilidad por la apertura
contable. Si la apertura trajo el saldo de los créditos anulados, la contadora lo ajusta con un comprobante manual (la conciliación de Cartera contra
Contabilidad mostrará la diferencia hasta entonces).

## No se deshace

Una anulación no se revierte desde la pantalla. Si se anuló un crédito por error, se vuelve a cargar con la plantilla de la carga o se registra
como crédito nuevo.

<!-- asistente: usuario-final | Cartera | anular crédito, carga inicial -->
