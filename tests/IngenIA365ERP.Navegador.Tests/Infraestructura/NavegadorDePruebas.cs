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

    /// <param name="idioma">El idioma del navegador: es-CO en los recorridos; el catálogo del kit usa otro para vigilar que la
    /// aplicación arranque y muestre el formato colombiano sea cual sea el idioma (feature 036, T300).</param>
    public static BrowserNewContextOptions OpcionesDeContexto(string origen, string idioma = "es-CO") => new()
    {
        BaseURL = origen,
        ViewportSize = new ViewportSize { Width = Ancho, Height = Alto },
        DeviceScaleFactor = 1,
        Locale = idioma,
        TimezoneId = "America/Bogota",
        ReducedMotion = ReducedMotion.Reduce,
        ColorScheme = ColorScheme.Light,
        Permissions = ["clipboard-read", "clipboard-write"],
    };

    /// <summary>
    /// Corre antes que la página: apaga transiciones y animaciones (una captura a mitad de animación no se puede comparar) y
    /// anula la impresión.
    /// <para>
    /// La impresión: cerrar una venta o un recibo imprime la tirilla en un marco oculto (<c>pos.js</c>) y espera
    /// <c>afterprint</c>. Un Chromium con ventana abre la vista previa y la página queda bloqueada hasta cerrarla; uno sin ventana
    /// no la abre y la pantalla espera un minuto el aviso. Aquí <c>print</c> no abre nada: cuenta la impresión en
    /// <c>window.top.__impresiones</c> y dispara <c>afterprint</c> enseguida, en la ventana o en el marco donde se pidió. El
    /// marco se alcanza por <c>contentWindow</c>, que es por donde <c>pos.js</c> lo imprime.
    /// </para>
    /// </summary>
    public const string GuionInicial = """
        (() => {
          const sinImprimir = (ventana) => {
            try {
              if (!ventana || ventana.__sinImprimir) return;
              ventana.__sinImprimir = true;
              ventana.print = () => {
                try { const tope = window.top || window; tope.__impresiones = (tope.__impresiones || 0) + 1; } catch (e) { }
                setTimeout(() => { try { ventana.dispatchEvent(new Event('afterprint')); } catch (e) { } }, 0);
              };
            } catch (e) { }
          };
          sinImprimir(window);
          const marco = Object.getOwnPropertyDescriptor(HTMLIFrameElement.prototype, 'contentWindow');
          if (marco && marco.get) {
            Object.defineProperty(HTMLIFrameElement.prototype, 'contentWindow', {
              configurable: true, enumerable: marco.enumerable,
              get() { const ventana = marco.get.call(this); sinImprimir(ventana); return ventana; },
            });
          }

          const estilo = document.createElement('style');
          estilo.setAttribute('data-recorrido', '');
          estilo.textContent = '*,*::before,*::after{animation-duration:0s!important;animation-delay:0s!important;' +
            'transition-duration:0s!important;transition-delay:0s!important;scroll-behavior:auto!important;caret-color:transparent!important}';
          const poner = () => (document.head || document.documentElement).appendChild(estilo);
          if (document.head) poner(); else document.addEventListener('DOMContentLoaded', poner, { once: true });
        })();
        """;
}
