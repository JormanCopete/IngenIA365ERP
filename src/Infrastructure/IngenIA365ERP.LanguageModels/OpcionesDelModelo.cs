namespace IngenIA365ERP.LanguageModels;

/// <summary>La configuración del adaptador (sección <c>Asistente</c>). La llave llega por variable de entorno desde el secreto del despliegue.</summary>
public sealed class OpcionesDelModelo
{
    public const string Seccion = "Asistente";

    /// <summary><c>Claude</c> (con llave), <c>Simulado</c> (respuestas fijas, para desarrollo y QA sin llave) o vacío: el asistente dice que no está disponible.</summary>
    public string Proveedor { get; set; } = string.Empty;

    /// <summary>La llave de la plataforma. Nunca en un archivo del repositorio.</summary>
    public string LlaveDelProveedor { get; set; } = string.Empty;

    /// <summary><c>low</c>, <c>medium</c> o <c>high</c>.</summary>
    public string Esfuerzo { get; set; } = "medium";

    public int SegundosDeEspera { get; set; } = 90;
}
