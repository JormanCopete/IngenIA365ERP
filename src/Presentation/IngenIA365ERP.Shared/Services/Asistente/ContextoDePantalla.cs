using IngenIA365ERP.Shared.Services.Manual;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Asistente;

/// <summary>
/// Lo que la pantalla actual le aporta a una pregunta (feature 041, FR-020): su ruta, el último informe que consultó y el último error que mostró.
/// Vive lo que vive la ventana y sólo sale con una pregunta. En WebAssembly y MAUI es único; en el servidor web, uno por circuito.
/// </summary>
public sealed class ContextoDePantalla
{
    private const int LargoDeLaConsulta = 4_000;
    private (string Ruta, string Texto)? _consulta;
    private (string Ruta, string Texto)? _error;

    /// <summary>La dirección actual (<c>NavigationManager.Uri</c> relativa). La pone el panel: quien anota una consulta no conoce la navegación.</summary>
    public Func<string>? RutaActual { get; set; }

    /// <summary>La pantalla consultó otro informe: el panel ofrece explicarlo.</summary>
    public event Action? ConsultaAnotada;

    public void AnotarConsulta(string rutaYConsulta)
    {
        if (RutaActual is not { } ruta || rutaYConsulta.Length > LargoDeLaConsulta) return;
        _consulta = (SinConsulta(ruta()), rutaYConsulta);
        ConsultaAnotada?.Invoke();
    }

    public void AnotarError(string mensaje)
    {
        if (RutaActual is { } ruta) _error = (SinConsulta(ruta()), mensaje.Length > 500 ? mensaje[..500] : mensaje);
    }

    public PantallaDeLaPregunta Actual()
    {
        var ruta = SinConsulta(RutaActual?.Invoke() ?? "/");
        var opcion = MapaDelMenu.Opciones.FirstOrDefault(o => o.RutaSinConsulta == ruta.ToLowerInvariant());
        return new PantallaDeLaPregunta(ruta, opcion?.Nombre ?? ManualCatalogo.ParaRuta(ruta)?.Titulo,
            _consulta is { } c && c.Ruta == ruta ? c.Texto : null, _error is { } e && e.Ruta == ruta ? e.Texto : null);
    }

    private static string SinConsulta(string ruta)
    {
        var r = ruta.Split('?', '#')[0].TrimEnd('/');
        return r.StartsWith('/') ? r : "/" + r;
    }
}

public sealed record PantallaDeLaPregunta(string Route, string? Title, string? Query, string? LastError);

/// <summary>
/// Anota en <see cref="ContextoDePantalla"/> el último informe que la pantalla consultó, para que «explícame este informe» hable del mismo rango y
/// los mismos filtros sin que ninguna pantalla tenga que publicarlo. Sólo la dirección; nunca la respuesta. Va en WebAssembly y MAUI, donde hay
/// un solo usuario por proceso.
/// </summary>
public sealed class ConsultasDeInformeHandler(ContextoDePantalla contexto) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var respuesta = await base.SendAsync(request, cancellationToken);
        if (request.Method == HttpMethod.Get && respuesta.IsSuccessStatusCode && request.RequestUri is { IsAbsoluteUri: true } uri && EsInforme(uri.AbsolutePath))
            contexto.AnotarConsulta(uri.PathAndQuery);
        return respuesta;
    }

    private static bool EsInforme(string ruta) =>
        ruta.StartsWith("/api/reports/", StringComparison.OrdinalIgnoreCase) || ruta.TrimEnd('/').Equals("/api/lending/person-statement", StringComparison.OrdinalIgnoreCase);
}
