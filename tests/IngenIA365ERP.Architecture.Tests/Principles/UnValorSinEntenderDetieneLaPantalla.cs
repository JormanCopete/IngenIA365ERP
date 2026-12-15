using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using Xunit;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 036 (2026-12-15): mientras un campo de valor tenga escrito algo que no se entiende («50.000» en pesos), la pantalla no cobra,
/// no guarda ni reparte. El campo conserva el valor que tenía, así que sin esto la Caja de Recaudo cobraba la cuota completa.
/// <para>
/// Lo hace <c>valores.js</c>, que detiene la tecla o el clic antes que nadie, mirando la marca que pone <c>CampoDeValor</c>. Cubre todo
/// campo de valor si se cumplen cuatro cosas, que son las que esta prueba vigila: que el único campo de valor sea <c>CampoDeValor</c>,
/// que siempre ponga la marca y diga el motivo, que <c>valores.js</c> cargue antes que todo guion que atienda teclas o clics, y que
/// ninguna pantalla se salga por su cuenta. Que la acción de veras se detiene lo prueban los recorridos (<c>ValorSinEntenderRecorrido</c>).
/// </para>
/// </summary>
public class UnValorSinEntenderDetieneLaPantalla
{
    private static string Presentacion => Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation");
    private static string Shared => Path.Combine(Presentacion, "IngenIA365ERP.Shared");
    private static string Guion(string nombre) => File.ReadAllText(Path.Combine(Shared, "wwwroot", "js", nombre));

    private static IEnumerable<(string Nombre, string Fuente)> Pantallas() =>
        Directory.EnumerateFiles(Shared, "*.razor", SearchOption.AllDirectories)
            .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(a => (Path.GetRelativePath(Shared, a).Replace('\\', '/'), File.ReadAllText(a)));

    [Fact]
    public void El_unico_campo_de_valor_es_CampoDeValor()
    {
        // El filtro de la consulta de líneas acepta «>=50000» entre textos: sólo busca en lo que ya está a la vista, no guarda nada.
        string[] permitidos = ["Components/Comunes/CampoDeValor.razor", "Components/Contabilidad/ConsultaDeLineas.razor"];
        var otros = Pantallas().Where(p => !permitidos.Contains(p.Nombre))
            .Where(p => Regex.IsMatch(p.Fuente, @"<input[^>]*(\bdata-valor\b|inputmode=""decimal"")|LecturaDeValor\.Leer\("))
            .Select(p => p.Nombre).ToList();

        Assert.True(otros.Count == 0,
            "Un campo de valor se pone con CampoDeValor (o CampoDinero y CampoCantidad del kit), que detiene la pantalla mientras no se entienda lo escrito: " + string.Join(", ", otros));
    }

    [Fact]
    public void CampoDeValor_marca_lo_que_no_entiende_y_lo_dice_a_la_vista()
    {
        var fuente = File.ReadAllText(Path.Combine(Shared, "Components", "Comunes", "CampoDeValor.razor"));
        var campo = Regex.Match(fuente, @"<input\b.*?/>", RegexOptions.Singleline).Value;

        Assert.Contains("data-valor", campo);
        Assert.True(campo.IndexOf("data-sin-entender=\"@_motivo\"", StringComparison.Ordinal) > campo.IndexOf("@attributes=", StringComparison.Ordinal),
            "data-sin-entender va después de @attributes: así ninguna pantalla puede quitarle la marca al campo.");
        Assert.Contains("data-lecturas=\"@_lecturas\"", campo);
        Assert.Matches(@"<span class=""campo-motivo"" role=""alert"">@_motivo</span>", fuente);
    }

    [Fact]
    public void Ninguna_pantalla_se_sale_de_la_proteccion()
    {
        string[] delKit = ["Components/Kit/CampoDinero.razor", "Components/Kit/CampoCantidad.razor"];
        var callan = Pantallas().Where(p => p.Nombre != "Components/Comunes/CampoDeValor.razor" && !delKit.Contains(p.Nombre))
            .Where(p => p.Fuente.Contains("MotivoAparte", StringComparison.Ordinal) || p.Fuente.Contains("data-sin-entender", StringComparison.Ordinal))
            .Select(p => p.Nombre).ToList();

        Assert.True(callan.Count == 0, "Sólo el marco del kit dice el motivo por su cuenta (MotivoAparte), y la marca la pone sólo CampoDeValor: " + string.Join(", ", callan));
    }

    [Theory]
    [InlineData("IngenIA365ERP.Web/Components/App.razor")]
    [InlineData("IngenIA365ERP.App/wwwroot/index.html")]
    public void Valores_js_carga_antes_que_todo_guion_que_atienda_teclas_o_clics(string anfitrion)
    {
        var fuente = File.ReadAllText(Path.Combine(Presentacion, anfitrion));
        var cargados = Regex.Matches(fuente, @"IngenIA365ERP\.Shared/js/([\w-]+\.js)").Select(m => m.Groups[1].Value).ToList();
        var puesto = cargados.IndexOf("valores.js");
        Assert.True(puesto >= 0, $"{anfitrion} no carga valores.js.");

        // «Abrir en ventana nueva» (Ctrl+clic en un enlace) no es una acción de la pantalla.
        var antes = cargados.Take(puesto).Where(n => n is not "ventanas.js")
            .Where(n => Regex.IsMatch(Guion(n), @"addEventListener\('(keydown|keyup|keypress|click|mousedown|pointerdown)'") && Guion(n).Contains("invokeMethodAsync", StringComparison.Ordinal))
            .ToList();
        Assert.True(antes.Count == 0, $"En {anfitrion}, valores.js va antes que {string.Join(", ", antes)}: el que carga primero decide primero.");
        Assert.Contains("pos.js", cargados.Skip(puesto));
        Assert.Contains("teclado.js", cargados.Skip(puesto));
    }

    [Fact]
    public void Valores_js_detiene_la_tecla_y_el_clic_antes_de_que_lleguen_a_la_pantalla()
    {
        var js = Guion("valores.js");
        foreach (var evento in new[] { "keydown", "click" })
        {
            var escucha = Regex.Match(js, $@"window\.addEventListener\('{evento}', function \(e\) \{{(.*?)\n    \}}, true\);", RegexOptions.Singleline);
            Assert.True(escucha.Success, $"valores.js ya no escucha «{evento}» en window y en captura.");
            Assert.Contains("leerLoEscrito();", escucha.Groups[1].Value);
            Assert.Contains("porCorregir()", escucha.Groups[1].Value);
            Assert.Contains("detener(e);", escucha.Groups[1].Value);
        }
        Assert.Contains("stopImmediatePropagation", js);
    }
}
