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
