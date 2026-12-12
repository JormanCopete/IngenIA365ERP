using Microsoft.Playwright;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>
/// Las reglas comunes del navegador de los recorridos (contracts/recorridos.md): Chromium, 1366×768, región de Colombia,
/// animaciones apagadas. Están en un solo sitio para que todas las capturas salgan del mismo molde.
/// </summary>
public static class NavegadorDePruebas
{
    public const int Ancho = 1366;
    public const int Alto = 768;
    public const float EsperaPorDefectoMs = 20_000;

    /// <summary>
    /// Instala el Chromium de la versión de Playwright del proyecto si falta (no hace nada si ya está). Va aquí y no en un paso
    /// manual porque el guion <c>playwright.ps1</c> pide PowerShell 7, que no está en todos los equipos.
    /// </summary>
    public static void Instalar()
    {
        var codigo = Microsoft.Playwright.Program.Main(["install", "chromium"]);
        if (codigo != 0) throw new InvalidOperationException($"No se pudo instalar Chromium para Playwright (código {codigo}).");
    }

    /// <summary><c>NAVEGADOR_VISIBLE=1</c> muestra la ventana (para depurar un recorrido); <c>NAVEGADOR_LENTO</c> pone milisegundos entre acciones.</summary>
    public static Task<IBrowser> AbrirAsync(IPlaywright playwright) => playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
    {
        Headless = Environment.GetEnvironmentVariable("NAVEGADOR_VISIBLE") != "1",
        SlowMo = float.TryParse(Environment.GetEnvironmentVariable("NAVEGADOR_LENTO"), out var lento) ? lento : null,
        // El texto sin subpíxeles de color y el perfil sRGB: sin esto la misma pantalla sale con píxeles distintos según el monitor.
        Args = ["--disable-lcd-text", "--force-color-profile=srgb", "--font-render-hinting=none"],
    });

    public static BrowserNewContextOptions OpcionesDeContexto(string origen) => new()
    {
        BaseURL = origen,
        ViewportSize = new ViewportSize { Width = Ancho, Height = Alto },
        DeviceScaleFactor = 1,
        Locale = "es-CO",
        TimezoneId = "America/Bogota",
        ReducedMotion = ReducedMotion.Reduce,
        ColorScheme = ColorScheme.Light,
        Permissions = ["clipboard-read", "clipboard-write"],
    };

    /// <summary>
    /// Corre antes que la página: apaga transiciones y animaciones (una captura a mitad de animación no se puede comparar) y
    /// deja a mano los ayudantes de espera de los recorridos.
    /// </summary>
    public const string GuionInicial = """
        (() => {
          const estilo = document.createElement('style');
          estilo.setAttribute('data-recorrido', '');
          estilo.textContent = '*,*::before,*::after{animation-duration:0s!important;animation-delay:0s!important;' +
            'transition-duration:0s!important;transition-delay:0s!important;scroll-behavior:auto!important;caret-color:transparent!important}';
          const poner = () => (document.head || document.documentElement).appendChild(estilo);
          if (document.head) poner(); else document.addEventListener('DOMContentLoaded', poner, { once: true });
        })();
        """;
}
