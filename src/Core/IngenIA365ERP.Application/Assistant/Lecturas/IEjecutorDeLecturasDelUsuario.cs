using System.Text.Json;

namespace IngenIA365ERP.Application.Assistant.Lecturas;

/// <summary>
/// Lee <b>como el usuario</b> (feature 041, FR-030): por la ruta de la API que usa la pantalla, con la sesión de la petición en curso. Hereda
/// cooperativa, módulo, permiso y alcance de oficina: si la persona no puede verlo, el asistente tampoco. Sólo hace <c>GET</c>, y sólo a una
/// lectura del catálogo o a la ruta de parámetros. Es el único componente del servidor que reenvía la cabecera de sesión.
/// </summary>
public interface IEjecutorDeLecturasDelUsuario
{
    Task<ResultadoDeLectura> LeerAsync(LecturaDelAsistente lectura, IReadOnlyDictionary<string, string> filtros, CancellationToken ct);

    /// <summary>El valor vigente de una clave, por la ruta de parámetros de su módulo.</summary>
    Task<ResultadoDeLectura> LeerParametroAsync(string modulo, string clave, CancellationToken ct);
}

/// <param name="Estado">El código HTTP; 0 si no se pudo llamar.</param>
public sealed record ResultadoDeLectura(int Estado, JsonElement? Datos, string? Mensaje)
{
    public bool Exito => Estado is >= 200 and < 300 && Datos is not null;
}
