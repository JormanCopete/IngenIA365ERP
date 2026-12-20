# Quién hizo: la clave del usuario en las columnas de «quién»

**Decisión del dueño (2026-12-20).** Las columnas de «quién» guardan la **clave** del usuario: su correo, o su usuario del documento si no
tiene correo. Ejemplos: creado por, registró, contabilizó, anuló, el cajero, quién pidió una corrida, quién decidió una aprobación.

- **Nunca se guarda el nombre.** Cómo se muestra el usuario en informes e impresos lo decide la cooperativa (`Core.PrintedUserDisplay`,
  con `UsuarioEnImpresos`).
- **Los filtros de usuario** muestran el nombre y el apellido y, por debajo, buscan por la clave y por todas las formas en que ese usuario
  quedó guardado antes (`ClavesDeUsuario`, el selector común `SelectorDeUsuario`).

Hasta esa fecha unos cuarenta sitios guardaban el nombre y apellido del actor. Por eso el auxiliar por usuario partía a una persona en dos:
una vez con su correo y otra con su nombre.

## Qué cambió en el código

- **`Actor.Clave`** es lo que se guarda. `Actor.Name` queda para mostrar y para los registros del servidor. La prueba
  `QuienHizoSeGuardaConLaClave` impide volver a guardar `actor.Name`.
- **`AccountingPoster`** guarda en `RegisteredBy` la clave del usuario que originó el movimiento. Antes guardaba el nombre que traía el
  mensaje.
- **La segregación de nómina** (aprobar la corrida y la liquidación) compara por todas las formas del usuario. Antes comparaba texto, y un
  nombre y un correo de la misma persona no coincidían.
- **El selector común** lee la lista de `GET /api/core/user-filter-options` y lo usan:
  - Comprobantes;
  - los filtros de los informes contables;
  - Documentos de venta, Cotizaciones e Informes de ventas;
  - Informes de Cartera;
  - el auxiliar por usuario y el cajero de Recibos.

## La corrección de los datos: `identidad-quien`

Es una tarea del DbMigrator. Cambia un texto por la clave sólo si ese texto es **exactamente** el nombre y apellido de **un solo** usuario
de la cooperativa, sin distinguir mayúsculas.

No toca:

- la cadena sellada de auditoría (`COR_AuditOutbox`, `COR_AuditAnchors`, `COR_AuditChainHeads`);
- los respaldos `zz_`;
- los textos que se digitan a mano: quién subió y quién autorizó un lote en el banco;
- un nombre que comparten dos usuarios;
- lo que no es un usuario («Proceso de integración», «soporte…»);
- la auditoría en Mongo.

Es un `UPDATE` directo de la columna: no mueve `UpdatedAt`. Correrla dos veces da lo mismo.

### Cómo se corre

1. **Respaldo** de cada base antes de aplicar: `pg_dump -Fc`, con el nombre `<base>-AAAAMMDD-pre-identidad-quien.dump`.
2. **Informe**, que no escribe nada. Deja `identidad-quien.csv` con la cooperativa, la tabla, la columna, el texto, la clave, las filas y el
   estado:

   ```powershell
   dotnet run --project tools/IngenIA365ERP.DbMigrator -- identidad-quien --base <nombre-de-la-base>
   ```

3. **Revisar el CSV con el dueño.** Mirar sobre todo las filas en estado «nombre de dos usuarios» y «no cabe».
4. **Aplicar**, con una transacción por base. Si algo falla, esa base queda como estaba:

   ```powershell
   dotnet run --project tools/IngenIA365ERP.DbMigrator -- identidad-quien --base <nombre-de-la-base> --aplicar
   ```

5. **Verificar.** Correr el informe otra vez: debe salir en cero, salvo lo que no se toca. Abrir después el auxiliar por usuario y ver que
   cada persona sale una sola vez.

Sin `--base` recorre todas las cooperativas activas.

**En producción se corre sólo con la autorización del dueño, y después de desplegar la versión que ya guarda la clave**. Si se corre
antes, la versión vieja sigue escribiendo nombres.

Medido el 2026-12-20, en sólo lectura: unas 22 mil filas en una cooperativa y 16 mil en su copia de pruebas. La mayoría están en el control
de deudores de Cartera, los comprobantes contables y las existencias de inventario.
