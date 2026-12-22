# Quickstart — cómo comprobar M1

**Pruebas**: `dotnet test tests/IngenIA365ERP.Application.Tests --filter "FullyQualifiedName~Channel"`; en `canal/api`, `go test ./...`
(necesita Docker); en `canal/web`, `npm run lint; npm test; npm run build`.

**A mano**, con dos cooperativas de prueba y una persona en ambas:

1. Sin ingresar: se ve Cuenta365, «Ingresa», «Activa tu cuenta» y lo que el maestro puso en la zona pública.
2. Persona en una sola entidad: entra directo. En dos: elige, con la última usada de primera.
3. En `/canal/opciones`, apagar «Solicitar un crédito» y renombrar «Mis pagos». En la app cambia el menú; abrir
   `/cooperativa/credito` a mano dice que no está disponible y `GET /api/v1/credit/lines` responde 403. En la otra entidad no cambia nada.
4. Crear un enlace y una página; aparecen sin actualizar la app. El enlace avisa que se sale.
5. El maestro quita la disponibilidad de una opción: la cooperativa la ve como «no disponible en su plan».
6. Retirar el destino de pago: «Pagar en línea» desaparece de la app y `/canal/opciones` dice qué falta.
7. Apagar «Pagar en línea» con un pago pendiente: el pago se resuelve y su comprobante se descarga.
8. Quitar la red: la app abre, lo dice y no muestra cifras.

# Cómo comprobar M2

**Pruebas**: las mismas de M1, más `npx playwright test` en `canal/web`.

**A mano**, con el canal local y la pasarela simulada:

1. Sin textos legales publicados: `/registro` dice que está cerrado y «Mis finanzas» no aparece. El maestro publica los dos en `/saas/cuenta365` y
   agrega «Mis finanzas» a la zona personal; en cinco minutos se abre.
2. Registrarse con un correo nuevo: código, nombre, clave, textos y mayoría de edad. Entra directo a «Mis finanzas».
3. Registrar un gasto: Gasto, valor, categoría, Guardar. Cuatro toques. Repetir con un ingreso y un traslado a otra cuenta: el traslado no cambia lo
   que queda en el período.
4. Presupuesto de 100.000 con aviso al 80 %; un gasto de 85.000 avisa al guardar, y otro después no vuelve a avisar.
5. Programar uno que se repite, con recordatorio: el aviso abre el formulario con todo puesto.
6. Descargar en Excel: los totales cuadran con el resumen.
7. En `Mi perfil`, «Mantener abiertas». Esperar a que venza la sesión: las finanzas siguen y la entidad pide la clave.
8. Agregar el documento de un asociado de prueba: aparecen sus entidades. Con un documento que ya tiene cuenta, ofrece unirlas.
9. Eliminar la cuenta: dice la fecha y cierra las sesiones. Volver a entrar permite conservarla o descargar.
10. En la app, cerrar y abrir con la sesión mantenida: pide huella o rostro y abre las finanzas.
