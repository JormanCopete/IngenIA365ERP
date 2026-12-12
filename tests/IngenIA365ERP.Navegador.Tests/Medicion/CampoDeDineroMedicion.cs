using System.Text.Json;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Medicion;

/// <summary>
/// FEATURE 036, ETAPA 0 — CÓDIGO DE PRUEBA, NO SE INTEGRA. El campo de dinero: CampoDeValor contra SfNumericTextBox en es-CO, con los
/// casos de LecturaDeValorTests digitados y pegados, la ráfaga del lector que cae en el campo, Enter que avanza y el costo por tecla.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class CampoDeDineroMedicion(ProductoCompleto producto, ITestOutputHelper salida)
{
    /// <summary>
    /// Los casos de <c>LecturaDeValorTests</c>, tal cual: lo escrito y lo que debe quedar (nulo: no se adivina, el campo queda sin valor).
    /// </summary>
    private static readonly (string Escrito, string? Esperado)[] EnPesos =
    [
        ("50000", "50000"), ("50.000", "50000"), ("50 000", "50000"), ("1.250.000", "1250000"), ("1,250,000", "1250000"), ("$ 2.000", "2000"), ("  7 ", "7"),
        ("12.5", null), ("1.234,56", null), ("12.34.5", null), ("abc", null), ("1.234,567", null), ("-5.000", null),
    ];

    private static readonly (string Escrito, string? Esperado)[] ConDecimales =
    [
        ("12,5", "12.5"), ("12.5", "12.5"), ("12.500", "12500"), ("1.234,56", "1234.56"), ("1,234.56", "1234.56"), ("0,25", "0.25"),
        ("46.782,35", "46782.35"), ("46.782", "46782"), ("1,234", null),
    ];

    public sealed record Caso(string Motor, string Campo, string Via, string Escrito, string? Esperado, string? Obtenido, string Mostrado, bool Bien, string FocoTrasEnter);

    public sealed record Lector(string Motor, string? ValorAntes, string? ValorDespues, string? LlegoAlDestino, bool Bien);

    public sealed record Tecleo(string Motor, int Teclas, double TotalMs, double MsPorTecla, Instrumentos.ResumenDeTeclas Resumen);

    [Fact]
    public async Task Casos_de_lectura_pegado_lector_y_costo_por_tecla()
    {
        var coop = await CooperativaDeMedicion.PrepararAsync(producto);
        var pagina = await producto.PaginaNuevaAsync();
        await pagina.AddInitScriptAsync(Instrumentos.Guion);
        await Sesion.EntrarAsync(pagina, coop.Administrador);
        await Sesion.IrAsync(pagina, "/experimento/campo-de-dinero");
        var cultura = await pagina.Locator("h3").InnerTextAsync();

        var casos = new List<Caso>();
        foreach (var motor in new[] { "propio", "sf" })
            foreach (var (campo, decimales) in new[] { ("pesos", false), ("decimales", true) })
                foreach (var via in new[] { "digitado", "pegado" })
                    foreach (var (escrito, esperado) in decimales ? ConDecimales : EnPesos)
                        casos.Add(await CasoAsync(pagina, motor, campo, via, escrito, esperado));

        var lectores = new List<Lector>();
        foreach (var motor in new[] { "propio", "sf" }) lectores.Add(await LectorAsync(pagina, motor));

        var tecleos = new List<Tecleo>();
        for (var r = 0; r < 3; r++)
            foreach (var motor in r % 2 == 0 ? new[] { "propio", "sf" } : new[] { "sf", "propio" })
                tecleos.Add(await TecleoAsync(pagina, motor));

        salida.WriteLine(cultura);
        foreach (var grupo in casos.GroupBy(c => (c.Motor, c.Campo, c.Via)))
            salida.WriteLine($"{grupo.Key.Motor,-6} {grupo.Key.Campo,-9} {grupo.Key.Via,-8} bien {grupo.Count(c => c.Bien)}/{grupo.Count()} · mal: " +
                             string.Join("; ", grupo.Where(c => !c.Bien).Select(c => $"«{c.Escrito}»→{c.Obtenido ?? "nulo"} (se esperaba {c.Esperado ?? "nulo"}; muestra «{c.Mostrado}»)")));
        foreach (var grupo in casos.GroupBy(c => c.Motor))
            salida.WriteLine($"{grupo.Key,-6} foco tras Enter: {string.Join(", ", grupo.GroupBy(c => c.FocoTrasEnter).Select(g => $"{g.Key} ×{g.Count()}"))}");
        foreach (var l in lectores) salida.WriteLine($"lector {l.Motor,-6} antes {l.ValorAntes} después {l.ValorDespues} destino «{l.LlegoAlDestino}» {(l.Bien ? "bien" : "MAL")}");
        foreach (var t in tecleos) salida.WriteLine($"tecleo {t.Motor,-6} {t.Teclas} teclas {t.TotalMs:0} ms · {t.MsPorTecla:0.00} ms/tecla · ≥16ms {t.Resumen.De16} ≥50ms {t.Resumen.De50} máx {t.Resumen.Max:0}");
        await Instrumentos.GuardarAsync("campo-de-dinero", new { cultura, casos, lectores, tecleos });
        await pagina.Context.CloseAsync();
    }

    private static async Task<Caso> CasoAsync(IPage pagina, string motor, string campo, string via, string escrito, string? esperado)
    {
        await pagina.Locator("#experimento-limpiar").ClickAsync();
        var id = $"{motor}-{campo}";
        var entrada = pagina.Locator($"#{id}");
        await VaciarAsync(pagina, entrada);
        if (via == "pegado")
        {
            await pagina.EvaluateAsync("t => navigator.clipboard.writeText(t)", escrito);
            await pagina.Keyboard.PressAsync("Control+V");
        }
        else
        {
            await pagina.Keyboard.TypeAsync(escrito, new KeyboardTypeOptions { Delay = 15 });
        }
        await pagina.Keyboard.PressAsync("Enter");
        await pagina.WaitForTimeoutAsync(120);
        var foco = await Teclado.FocoAsync(pagina);
        // Si Enter no avanzó, se sale con Tab para que el campo dé por terminado el valor.
        if (foco == $"#{id}") await pagina.Keyboard.PressAsync("Tab");
        await pagina.WaitForTimeoutAsync(120);
        var obtenido = await ValorAsync(pagina, motor, campo);
        var mostrado = await entrada.InputValueAsync();
        return new Caso(motor, campo, via, escrito, esperado, obtenido, mostrado, Iguales(esperado, obtenido), foco);
    }

    /// <summary>Con un valor ya puesto, una lectura del lector cae en el campo: el valor no debe cambiar y el código debe llegar al destino.</summary>
    private static async Task<Lector> LectorAsync(IPage pagina, string motor)
    {
        await pagina.Locator("#experimento-limpiar").ClickAsync();
        var entrada = pagina.Locator($"#{motor}-pesos");
        await VaciarAsync(pagina, entrada);
        await pagina.Keyboard.TypeAsync("3");
        await pagina.Keyboard.PressAsync("Tab");
        await pagina.WaitForTimeoutAsync(120);
        var antes = await ValorAsync(pagina, motor, "pesos");
        await entrada.FocusAsync();
        await Teclado.LectorAsync(pagina, "7709990000017");
        await pagina.WaitForTimeoutAsync(300);
        await pagina.Locator("h3").ClickAsync();
        await pagina.WaitForTimeoutAsync(150);
        var despues = await ValorAsync(pagina, motor, "pesos");
        var destino = await pagina.Locator("#destino-del-lector").InputValueAsync();
        return new Lector(motor, antes, despues, destino, antes == "3" && despues == "3" && destino == "7709990000017");
    }

    /// <summary>Cuánto cuesta cada tecla dentro del campo: 200 dígitos (borrando cada 10) a velocidad de máquina.</summary>
    private static async Task<Tecleo> TecleoAsync(IPage pagina, string motor)
    {
        await pagina.Locator("#experimento-limpiar").ClickAsync();
        await pagina.Locator($"#{motor}-pesos").FocusAsync();
        await Instrumentos.ReiniciarAsync(pagina);
        var reloj = System.Diagnostics.Stopwatch.StartNew();
        var teclas = 0;
        for (var vuelta = 0; vuelta < 20; vuelta++)
        {
            await pagina.Keyboard.TypeAsync("1234567890");
            await pagina.Keyboard.PressAsync("Control+A");
            await pagina.Keyboard.PressAsync("Delete");
            teclas += 12;
        }
        reloj.Stop();
        var lectura = await Instrumentos.LeerAsync(pagina);
        return new Tecleo(motor, teclas, Math.Round(reloj.Elapsed.TotalMilliseconds), Math.Round(reloj.Elapsed.TotalMilliseconds / teclas, 2), Instrumentos.Resumir(lectura));
    }

    /// <summary>Deja el campo enfocado y sin texto (lo mal escrito de un caso anterior se queda en el campo propio para corregirlo).</summary>
    private static async Task VaciarAsync(IPage pagina, ILocator entrada)
    {
        await entrada.FocusAsync();
        await pagina.Keyboard.PressAsync("Control+A");
        await pagina.Keyboard.PressAsync("Delete");
    }

    private static async Task<string?> ValorAsync(IPage pagina, string motor, string campo)
    {
        var json = await pagina.Locator("#experimento-datos").InnerTextAsync();
        var datos = JsonSerializer.Deserialize<Dictionary<string, string?>>(json)!;
        return datos[$"{motor}{char.ToUpperInvariant(campo[0])}{campo[1..]}"];
    }

    private static bool Iguales(string? esperado, string? obtenido) =>
        esperado is null ? obtenido is null
        : obtenido is not null && decimal.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture) == decimal.Parse(obtenido, System.Globalization.CultureInfo.InvariantCulture);
}
