using System.Text.Json;
using IngenIA365ERP.Application.Assistant.Lecturas;
using IngenIA365ERP.Domain.Lending.Parameters;
using IngenIA365ERP.Domain.Receipts.Parameters;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace IngenIA365ERP.API.Assistant;

/// <summary>
/// Lee para el asistente por las rutas de esta misma API, con la sesión de quien preguntó (feature 041, FR-030, research §5). Los permisos y el
/// alcance de oficina se exigen en la ruta y no en MediatR, así que éste es el único camino que los hereda enteros. Sólo <c>GET</c>, sólo rutas del
/// catálogo, y sólo hacia esta API: la dirección sale de la configuración o del propio servidor, nunca de la petición.
/// </summary>
public sealed class EjecutorDeLecturasDelUsuario(
    IHttpClientFactory fabrica, IHttpContextAccessor accesor, IServer servidor, IConfiguration configuracion, ILogger<EjecutorDeLecturasDelUsuario> logger)
    : IEjecutorDeLecturasDelUsuario
{
    public const string Cliente = "asistente-lecturas";

    /// <summary>Lo que deja dicho en la auditoría que la lectura la hizo el asistente.</summary>
    public const string Marca = "Asistente";

    private const int TamanoMaximo = 20 * 1024 * 1024;
    private static readonly string[] CabecerasDeLaPeticion = ["Authorization", "CF-Connecting-IP", "X-Canal", "User-Agent"];

    public Task<ResultadoDeLectura> LeerAsync(LecturaDelAsistente lectura, IReadOnlyDictionary<string, string> filtros, CancellationToken ct)
    {
        var consulta = filtros.Where(f => !f.Key.Equals("format", StringComparison.OrdinalIgnoreCase)).Append(new("format", "json"));
        return PedirAsync(lectura.Ruta, consulta, ct);
    }

    public Task<ResultadoDeLectura> LeerParametroAsync(string modulo, string clave, CancellationToken ct) => modulo switch
    {
        ParametrosDeCartera.Modulo => PedirAsync("/api/lending/parameters", [new("key", clave)], ct),
        ParametrosDeRecaudoYTesoreria.ModuloRecaudo => PedirAsync("/api/receipts/parameters", [new("key", clave)], ct),
        ParametrosDeRecaudoYTesoreria.ModuloTesoreria => PedirAsync("/api/treasury/parameters", [new("key", clave)], ct),
        _ => PedirAsync("/api/inventory/parameters/", [new("module", modulo), new("key", clave)], ct),
    };

    private async Task<ResultadoDeLectura> PedirAsync(string ruta, IEnumerable<KeyValuePair<string, string>> consulta, CancellationToken ct)
    {
        if (accesor.HttpContext is not { } http) return new ResultadoDeLectura(0, null, "No hay una sesión de usuario en curso.");
        var destino = $"{Base()}{ruta}?{string.Join('&', consulta.Select(c => $"{Uri.EscapeDataString(c.Key)}={Uri.EscapeDataString(c.Value)}"))}";
        using var peticion = new HttpRequestMessage(HttpMethod.Get, destino);
        foreach (var cabecera in CabecerasDeLaPeticion)
            if (http.Request.Headers.TryGetValue(cabecera, out var valor)) peticion.Headers.TryAddWithoutValidation(cabecera, valor.ToString());
        // La API redirige lo que no llega por https: esta llamada no sale de la máquina.
        peticion.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");
        peticion.Headers.TryAddWithoutValidation(Services.OrigenDeLaPeticion.CabeceraDeDispositivo, Marca);
        try
        {
            using var respuesta = await fabrica.CreateClient(Cliente).SendAsync(peticion, HttpCompletionOption.ResponseHeadersRead, ct);
            var estado = (int)respuesta.StatusCode;
            if (respuesta.Content.Headers.ContentLength > TamanoMaximo) return new ResultadoDeLectura(StatusCodes.Status413PayloadTooLarge, null, "El informe es demasiado grande; use un rango menor.");
            await respuesta.Content.LoadIntoBufferAsync(TamanoMaximo, ct);
            var texto = await respuesta.Content.ReadAsStringAsync(ct);
            JsonElement? datos = null;
            if (texto.Length > 0 && respuesta.Content.Headers.ContentType?.MediaType?.EndsWith("json", StringComparison.OrdinalIgnoreCase) == true)
            {
                using var documento = JsonDocument.Parse(texto);
                datos = documento.RootElement.Clone();
            }
            if (respuesta.IsSuccessStatusCode) return new ResultadoDeLectura(estado, datos, null);
            var mensaje = datos is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty("message", out var m) ? m.GetString() : null;
            return new ResultadoDeLectura(estado, null, mensaje);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "[Asistente.Lectura] {Ruta} no respondió.", ruta);
            return new ResultadoDeLectura(0, null, "El informe no respondió a tiempo.");
        }
    }

    private string Base()
    {
        if (configuracion["Asistente:UrlInterna"] is { Length: > 0 } fijada) return fijada.TrimEnd('/');
        var direcciones = servidor.Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        var propia = direcciones.FirstOrDefault(d => d.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) ?? direcciones.FirstOrDefault();
        if (propia is null) return "http://localhost";
        var direccion = BindingAddress.Parse(propia);
        return $"{direccion.Scheme}://localhost:{direccion.Port}";
    }
}
