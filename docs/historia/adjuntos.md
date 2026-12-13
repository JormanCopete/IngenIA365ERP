# Adjuntos

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Adjuntos (feature 011)

- **Adjuntos**: se guardan por `IBlobStore`, que tiene dos implementaciones y se elige con
  `AttachmentStorage:Provider`: `Local` (disco, desarrollo) y **`S3`** (`S3BlobStore`, 2026-09-22, los
  tres ambientes del clúster). **El archivo no pasa por el servidor** (feature 011, entrega E3,
  2026-09-23): una persona pide una autorización firmada (`POST /api/attachments/uploads`: clave, tipo,
  tamaño exacto y huella, 5 minutos), el navegador sube directo al bucket con
  `Shared/wwwroot/js/adjuntos.js` —los bytes nunca cruzan a .NET; nada de `InputFile`— y `/confirm` revisa
  lo que llegó con `FirmaDeContenido` sobre los primeros 8 KiB: `Available`, `Rejected` (motivo; el objeto
  va a la papelera) o, vencida la autorización sin objeto, `Incomplete` (se reintenta sobre la misma
  fila y clave con `/upload-url`). Bajar es un enlace firmado de 60 s (`/download-link`, auditado) que
  obliga a guardar con nombre y tipo; PILA y dispersión tienen el suyo con su `charset`. Lo que generan
  los módulos se guarda tal cual, `Direct` y ya `Available`. Hay **dos formatos**: `Direct` (todo lo
  nuevo, cifrado por el bucket, SSE-S3) y `AppEncrypted` (lo escrito antes en DEV y QA, cifrado por
  `AttachmentEncryptionService` y DataProtection), que **no se migra** y se sigue bajando por la API
  (`GET /api/attachments/{id}`, `…/file`); a un `Direct` esas rutas le responden 409
  `Attachments.UseDownloadLink`. Tamaño, tipo y vacío los responde el **handler** (`Validation.Attachments.*`,
  400, `data.maxBytes`), no el validador. Ninguna ruta de adjuntos recibe el archivo salvo `local-blob`
  (`LosAdjuntosNoPasanPorElServidor`). **El bucket necesita CORS** para los orígenes web (lo pone
  `crear-bucket-adjuntos.ps1`); sin él la subida falla en el navegador aunque la API autorice.
  El bucket de adjuntos (`ingenia365-erp-attachments`) es **otro** que el de respaldos (aquél tiene
  Object Lock a 40 días). La clave es `{prefijo del ambiente}/{cooperativa}/{aaaa}/{mm}/{guid}.bin` y
  **el prefijo no se guarda en la base** (`StoragePath` lleva la referencia sin él), así se puede mover
  el prefijo o el bucket sin invalidar lo escrito.
  **Nada se borra solo (feature 011, rama `011-adjuntos-s3-prefirmadas`, entrega E1, 2026-09-23)**:
  borrar es el acto de una persona con `Attachments.Delete`, auditado, y `DeleteAttachmentCommand`
  retira **primero el objeto y después la fila** (si la baja falla, reintentar completa; al revés
  quedaba un objeto vigente sin nada que lo nombrara). La credencial del ERP no borra **versiones**:
  el objeto queda en la **papelera de 90 días** (regla de ciclo de vida `papelera-90-dias`, la única
  purga automática, y sólo alcanza a lo ya borrado); recuperarlo o suprimirlo por Habeas Data son
  recetas de soporte con la credencial administrativa, no botones. Hasta ese día la documentación
  prometía un «GC programado» que nunca existió y borrar sólo daba de baja la fila;
  `NadieBorraAdjuntosPorSuCuenta` fija quién puede llamar a `IBlobStore.DeleteAsync`. Las reglas por
  dueño viven en **un solo sitio**, `AdjuntosDeModulo`: lo que genera un módulo (definitiva,
  dispersión, PILA) no se borra ni recibe subidas; el soporte de un comprobante exige
  `Accounting.Vouchers.View` para leerlo, `Vouchers.Create` y que el comprobante exista para subirlo,
  y **no se borra si está contabilizado o reversado** (`Attachments.OwnerLocked`; antes sólo la
  pantalla escondía el botón —ahora lo decide `canDelete` del servidor—); cualquier otro dueño no
  admite subidas todavía. Descartar un borrador con soportes pide confirmarlo
  (`Accounting.Document.HasAttachments`, `?deleteAttachments=true`). `POST /api/attachments`
  (multipart) **se retiró sin alias**: permitía colgar un archivo de cualquier dueño. El grupo lleva
  el limitador de concurrencia `adjuntos` (32 + 64 en cola por réplica, 429 `Attachments.Busy`).
  Con `Provider = Local` y fuera de Production el almacén local **imita a S3** con tokens de
  DataProtection y rutas anónimas `/api/attachments/local-blob/{token}`. **E2, credenciales temporales**
  (IAM Roles Anywhere, sin costo): **activo en los tres ambientes** (DEV y QA desde el 2026-09-23,
  producción desde el 2026-09-24 con `release e0c97b9`; no queda ninguna llave permanente). La API toma una sesión
  de una hora del sidecar `aws_signing_helper serve` (en `127.0.0.1:9911`, imitando al IMDSv2), con
  un rol por ambiente acotado a su prefijo, sin listar ni versiones. Piezas:
  - `tools/scripts/crear-certificados-adjuntos.ps1`: CA propia fuera del repo y del clúster, un certificado
    por ambiente que vence en un año; al instalar reinicia la API porque el sidecar lee el certificado sólo
    al arrancar;
  - la pila `docs/operaciones/plantillas/adjuntos-roles-anywhere.yaml`;
  - el componente de GitOps `components/adjuntos-roles-anywhere`, **sin sondas**, porque `serve` sólo
    escucha en 127.0.0.1;
  - `probar-credencial-adjuntos.ps1`: 14 comprobaciones de permisos desde un pod de prueba;
  - `revocar-certificado-adjuntos.ps1`: la CRL.

  La receta del paso a producción, con su tropiezo, en `docs/operaciones/despliegue-adjuntos-directos.md`. Falta la verificación en MAUI (E4);
  `specs/011-adjuntos-s3-prefirmadas/`. Hasta ese día los tres ambientes escribían en un PVC `local-path` sin
  redundancia, fuera de los respaldos y `ReadWriteOnce` —con un segundo nodo, una de las dos
  réplicas de la API no habría podido montarlo—; se migró con el volumen vacío en producción, y el PVC `erp-attachments` se retiró de los tres
  ambientes el 2026-09-24 (vacíos; GitOps `431092b`). El
  health check `blobstore` **escribe y borra** un objeto (listar no prueba que se pueda escribir) y
  se lo pregunta al almacén (`IBlobStore.ProbarAsync`), no al disco. Receta:
  `docs/operaciones/adjuntos-en-s3.md`.
