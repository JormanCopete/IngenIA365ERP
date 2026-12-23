using IngenIA365ERP.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Assistant.Plataforma;

/// <summary>
/// El texto que la cooperativa acepta antes de que se le habilite el asistente (feature 041, FR-070). <b>Borrador</b>: lo revisa el asesor jurídico
/// antes de encender el módulo en una cooperativa real (entrega A0). Cambiar el texto obliga a cambiar la versión, y con ella a aceptarlo de nuevo.
/// </summary>
public static class TextoDeAceptacion
{
    public const string Version = "2026-12-borrador";

    public const string Texto = """
        El asistente responde preguntas sobre el uso del sistema y explica los informes que cada usuario ya puede ver. Para responder, el sistema envía
        la pregunta, la pantalla desde la que se hace y fragmentos del manual a un proveedor externo de inteligencia artificial, ubicado fuera de
        Colombia, que actúa como encargado del tratamiento.

        Cuando la pregunta es sobre un informe o un estado de cuenta, se envían además sus cifras. Los nombres, documentos, teléfonos, correos,
        direcciones y números de cuenta que trae el informe se reemplazan por marcas antes de salir, y los datos reales se reponen dentro del sistema.
        Lo que una persona escriba a mano en su pregunta puede incluir datos personales que el sistema no reconozca: la cooperativa instruye a sus
        usuarios para que no los escriban.

        El proveedor conserva las peticiones hasta 30 días por seguridad y no las usa para entrenar sus modelos. Las conversaciones se guardan en la base
        de datos de la cooperativa por el tiempo que ella configure, las ve sólo quien las hizo y se pueden borrar.

        El asistente puede equivocarse. No reemplaza la revisión del informe ni la asesoría contable, tributaria o jurídica, y no hace cambios en el
        sistema.
        """;

    /// <summary>¿Consta la aceptación de la versión vigente?</summary>
    public static Task<bool> ConstaAsync(IAdminDbContext admin, Guid tenant, CancellationToken ct) =>
        admin.AssistantAcceptances.AsNoTracking().AnyAsync(a => a.TenantId == tenant && a.TextVersion == Version, ct);
}
