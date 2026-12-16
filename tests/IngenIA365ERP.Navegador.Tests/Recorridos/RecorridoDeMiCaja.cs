using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Lo común de los recorridos de las ventanas de Mi caja, el de la versión de hoy (<see cref="VentanasDeMiCajaRecorrido"/>) y el de la versión con
/// el kit (<see cref="VentanasDeMiCajaConElKitRecorrido"/>): las mismas respuestas simuladas, para que las dos comprueben lo mismo.
/// </summary>
public abstract class RecorridoDeMiCaja(ProductoCompleto producto, ITestOutputHelper salida, string nombre) : Recorrido(producto, salida, nombre)
{
    /// <summary>Lo que la pantalla mandó, en orden.</summary>
    protected readonly List<(string Ruta, JsonNode Cuerpo, string Clave)> Enviados = [];
    protected readonly Guid Principal = Guid.NewGuid(), Custodio = Guid.NewGuid(), Recibida = Guid.NewGuid();

    protected ILocator Contenido => Pagina.Locator(".erp-content");

    /// <summary>Entra y deja puestas las respuestas que la caja del piloto no tiene; devuelve su sesión, como la manda el servidor.</summary>
    protected async Task<JsonNode> EntrarEnMiCajaAsync()
    {
        var coop = await PilotoDeCartera.DeLasSesionesAsync(Producto);
        await EntrarAsync(coop.Administrador);
        using var http = Producto.Api.CreateClient();
        var sesion = JsonNode.Parse((await IngenIA365ERP.API.IntegrationTests.Accounting.ContabilidadE2E.GetAsync(http, coop.Token, "/api/receipts/sessions/current")).GetRawText())!;

        var hora = DateTime.UtcNow.ToString("O");
        await ResponderAsync("GET", "/cash-destinations", () => (200, new
        {
            mode = 2,
            mainCashBox = new { cashBoxPublicId = Guid.NewGuid(), cashBoxCode = "CAJA2", sessionPublicId = Principal, cashierName = "Ana", isThisSession = false },
            vault = new { vaultPublicId = Guid.NewGuid(), balance = 900000m, usable = true, requiresCustodian = true, isCustodian = false,
                custodians = new[] { new { userPublicId = Custodio, userName = "custodio", validFrom = "2026-01-01" } } },
        }));
        await ResponderAsync("GET", "/pending-deliveries", () => (200, new object[]
        {
            new { publicId = Recibida, number = "E-1", incoming = true, counterpart = "CAJA2 · Ana", amount = 50000m, denominations = Array.Empty<object>(), reason = "Base", movedAt = hora },
            new { publicId = Guid.NewGuid(), number = "E-2", incoming = false, counterpart = "CAJA3 · Luis", amount = 20000m, denominations = Array.Empty<object>(), reason = "Vueltas", movedAt = hora },
        }));
        await ResponderAsync("GET", "/cash-moves", () => (200, new object[]
        {
            new { publicId = Guid.NewGuid(), number = "M-1", kind = 3, description = "A la caja fuerte", amount = -100000m, reason = "Exceso", movedAt = hora },
            new { publicId = Guid.NewGuid(), number = "M-2", kind = 9, description = "Consignación anulada", amount = 15000m, counterpart = "Banco", reason = "Error", movedAt = hora },
        }));
        await Pagina.RouteAsync(new Regex(@"/cash-moves/[0-9a-f-]+/document$"), r => r.FulfillAsync(new()
        {
            Status = 404, ContentType = "application/json", Body = """{"code":"X","message":"Sin comprobante MC-1."}""",
        }));
        return sesion;
    }

    protected static object Movimiento(string numero, int clase, decimal valor) =>
        new { publicId = Guid.NewGuid(), number = numero, kind = clase, amount = valor, reason = "x", movedAt = DateTime.UtcNow };

    /// <summary>Contesta por el servidor lo que termina en esa ruta y anota lo que la pantalla mandó.</summary>
    protected Task ResponderAsync(string metodo, string finDeLaRuta, Func<(int Estado, object Cuerpo)> respuesta) =>
        Pagina.RouteAsync(new Regex("/api/receipts/.*" + Regex.Escape(finDeLaRuta) + "$"), async ruta =>
        {
            if (ruta.Request.Method != metodo) { await ruta.FallbackAsync(); return; }
            if (metodo != "GET")
                Enviados.Add((new Uri(ruta.Request.Url).AbsolutePath, JsonNode.Parse(ruta.Request.PostData!)!, ruta.Request.Headers["idempotency-key"]));
            var (estado, cuerpo) = respuesta();
            await ruta.FulfillAsync(new() { Status = estado, ContentType = "application/json", Body = JsonSerializer.Serialize(cuerpo) });
        });

    protected (string Ruta, JsonNode Cuerpo, string Clave) Ultimo(string finDeLaRuta) => Enviados.Last(e => e.Ruta.EndsWith(finDeLaRuta, StringComparison.Ordinal));

    protected static Task BotonAsync(ILocator zona, string texto) => zona.GetByRole(AriaRole.Button, new() { Name = texto, Exact = true }).First.ClickAsync();

    /// <summary>Pulsa el botón y espera la ventana con su título; anota cuánto tardó en verse (feature 036, T426).</summary>
    protected Task AbrirMidiendoAsync(Tiempos tiempos, string boton, string titulo) => tiempos.MedirAsync($"«{boton}» abre", async () =>
    {
        await BotonAsync(Contenido, boton);
        await Expect(Dialogo.Locator(".e-dlg-header")).ToContainTextAsync(titulo);
    });
}
