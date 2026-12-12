using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>
/// El sitio web del ERP (<c>IngenIA365ERP.Web</c>) publicado y corriendo como proceso aparte: sirve la aplicación WebAssembly
/// con sus archivos con huella y comprimidos, igual que en producción. Va como proceso y no dentro de la prueba porque su
/// <c>Program</c> choca de nombre con el de la API.
/// <list type="bullet">
/// <item><c>NAVEGADOR_SITIO_WEB</c>: la carpeta ya publicada (el flujo de CI la publica antes). Sin ella se usa
/// <c>artifacts/navegador/web</c> y, si está vacía, se publica ahí una vez.</item>
/// <item><c>NAVEGADOR_PUBLICAR=1</c>: vuelve a publicar aunque exista (después de cambiar una pantalla).</item>
/// </list>
/// </summary>
public sealed class SitioWeb : IAsyncDisposable
{
    private const string Ensamblado = "IngenIA365ERP.Web.dll";
    private readonly string _carpeta;
    private Process? _proceso;
    private readonly List<string> _salida = [];

    // Publicar tarda unos cuatro minutos: con NAVEGADOR_PUBLICAR=1 se publica una sola vez por corrida, aunque arranquen dos sitios
    // (el de los recorridos y el del catálogo del kit).
    private static readonly SemaphoreSlim Publicacion = new(1, 1);
    private static bool _publicadoEnEstaCorrida;

    private SitioWeb(string carpeta) => _carpeta = carpeta;

    public string Direccion { get; private set; } = "";

    /// <summary>Deja lista la carpeta publicada (publica si no existe o si se pide).</summary>
    public static async Task<SitioWeb> PrepararAsync()
    {
        var raiz = RaizDelRepositorio();
        var carpeta = Environment.GetEnvironmentVariable("NAVEGADOR_SITIO_WEB") is { Length: > 0 } dada
            ? Path.GetFullPath(dada)
            : Path.Combine(raiz, "artifacts", "navegador", "web");
        var forzar = Environment.GetEnvironmentVariable("NAVEGADOR_PUBLICAR") == "1";
        await Publicacion.WaitAsync();
        try
        {
            if ((forzar && !_publicadoEnEstaCorrida) || !File.Exists(Path.Combine(carpeta, Ensamblado)))
            {
                await PublicarAsync(carpeta);
                _publicadoEnEstaCorrida = true;
            }
        }
        finally
        {
            Publicacion.Release();
        }
        return new SitioWeb(carpeta);
    }

    private static async Task PublicarAsync(string carpeta)
    {
        var raiz = RaizDelRepositorio();
        var proyecto = Path.Combine(raiz, "src", "Presentation", "IngenIA365ERP.Web", "IngenIA365ERP.Web.csproj");
        // -m:1: el equipo se queda sin memoria con varias compilaciones a la vez.
        var (codigo, salida) = await EjecutarAsync("dotnet", $"publish \"{proyecto}\" -c Release -o \"{carpeta}\" -m:1 --nologo -v q", raiz);
        if (codigo != 0)
            throw new InvalidOperationException($"No se pudo publicar el sitio web (código {codigo}):\n{salida}");
    }

    /// <summary>
    /// Para el sitio, lo vuelve a publicar y lo arranca en el mismo puerto: la puerta común y las sesiones abiertas siguen sirviendo.
    /// Es para quien escribe un recorrido con el producto arriba y cambia una pantalla.
    /// </summary>
    public async Task RecargarAsync(string api)
    {
        var puerto = new Uri(Direccion).Port;
        await DisposeAsync();
        _proceso = null;
        await PublicarAsync(_carpeta);
        await ArrancarAsync(api, puerto);
    }

    /// <summary>
    /// Arranca el sitio en un puerto libre y espera a que responda. Corre como producción, salvo que se pida otro
    /// <paramref name="ambiente"/> (el catálogo del kit sólo existe fuera de producción).
    /// </summary>
    public async Task ArrancarAsync(string api, int? puertoFijo = null, string ambiente = "Production")
    {
        var puerto = puertoFijo ?? PuertoLibre();
        Direccion = $"http://127.0.0.1:{puerto}";
        var inicio = new ProcessStartInfo("dotnet", $"{Ensamblado} --urls {Direccion}")
        {
            WorkingDirectory = _carpeta,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        inicio.Environment["ASPNETCORE_ENVIRONMENT"] = ambiente;
        // El lado servidor del sitio (prerender) le habla a la API por su dirección; el navegador, por la puerta común.
        inicio.Environment["AppMode__ApiBaseUrl"] = api;
        _proceso = Process.Start(inicio) ?? throw new InvalidOperationException("No arrancó el sitio web.");
        _proceso.OutputDataReceived += (_, e) => Anotar(e.Data);
        _proceso.ErrorDataReceived += (_, e) => Anotar(e.Data);
        _proceso.BeginOutputReadLine();
        _proceso.BeginErrorReadLine();

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var limite = DateTime.UtcNow.AddSeconds(90);
        while (DateTime.UtcNow < limite)
        {
            if (_proceso.HasExited) break;
            try
            {
                using var r = await http.GetAsync($"{Direccion}/health");
                if (r.StatusCode == HttpStatusCode.OK) return;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            await Task.Delay(250);
        }
        throw new InvalidOperationException($"El sitio web no respondió en {Direccion}. Salida:\n{Salida()}");
    }

    /// <summary>Lo que el sitio escribió (para el mensaje de un fallo).</summary>
    public string Salida()
    {
        lock (_salida) return string.Join('\n', _salida.TakeLast(60));
    }

    private void Anotar(string? linea)
    {
        if (linea is null) return;
        lock (_salida) _salida.Add(linea);
    }

    public ValueTask DisposeAsync()
    {
        if (_proceso is { HasExited: false })
        {
            try { _proceso.Kill(entireProcessTree: true); _proceso.WaitForExit(5000); }
            catch (InvalidOperationException) { }
        }
        _proceso?.Dispose();
        return ValueTask.CompletedTask;
    }

    internal static string RaizDelRepositorio()
    {
        var carpeta = new DirectoryInfo(AppContext.BaseDirectory);
        while (carpeta is not null && !File.Exists(Path.Combine(carpeta.FullName, "IngenIA365ERP.slnx"))) carpeta = carpeta.Parent;
        return carpeta?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio (IngenIA365ERP.slnx).");
    }

    private static int PuertoLibre()
    {
        using var escucha = new TcpListener(IPAddress.Loopback, 0);
        escucha.Start();
        return ((IPEndPoint)escucha.LocalEndpoint).Port;
    }

    private static async Task<(int Codigo, string Salida)> EjecutarAsync(string programa, string argumentos, string carpeta)
    {
        var inicio = new ProcessStartInfo(programa, argumentos)
        {
            WorkingDirectory = carpeta, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        using var proceso = Process.Start(inicio) ?? throw new InvalidOperationException($"No arrancó {programa}.");
        var salida = proceso.StandardOutput.ReadToEndAsync();
        var error = proceso.StandardError.ReadToEndAsync();
        await proceso.WaitForExitAsync();
        return (proceso.ExitCode, await salida + await error);
    }
}
