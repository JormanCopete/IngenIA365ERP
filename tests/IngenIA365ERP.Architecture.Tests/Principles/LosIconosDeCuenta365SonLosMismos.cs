using System.Text.RegularExpressions;
using IngenIA365ERP.Application.Channel.Settings;
using IngenIA365ERP.Architecture.Tests.Helpers;
using IngenIA365ERP.Domain.Platform;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 039: el ícono de una opción de Cuenta365 se elige en el ERP y lo dibuja la app. La lista está escrita tres veces porque ni las
/// pantallas ni la app pueden referenciar el dominio: <c>IconosDeOpciones</c> (la que valida), <c>ReglasDeOpciones.Iconos</c> (la que se elige) y
/// <c>canal/web/src/opciones/Icono.tsx</c> (los dibujos). Si una se atrasa, la empresa elige un ícono que la API rechaza o que la app pinta como
/// genérico. Los topes que la pantalla dice antes de mandar tienen el mismo problema y se comparan aquí también.
/// </summary>
public class LosIconosDeCuenta365SonLosMismos
{
    private static string Leer(params string[] ruta) => File.ReadAllText(Path.Combine([RepoPath.FindRepoRoot(), .. ruta]));

    private static string DeLasPantallas() => Leer("src", "Presentation", "IngenIA365ERP.Shared", "Services", "Canal", "OpcionesDeCuenta365.cs");

    [Fact]
    public void Las_pantallas_ofrecen_los_iconos_que_valida_la_API()
    {
        var fuente = DeLasPantallas();
        var lista = fuente[fuente.IndexOf("> Iconos =", StringComparison.Ordinal)..];
        lista = lista[..lista.IndexOf("];", StringComparison.Ordinal)];
        var ofrecidos = Regex.Matches(lista, "new\\(\"([a-z-]+)\", \"([^\"]+)\"\\)").Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();

        // ReglasDeOpciones.Iconos copia a IconosDeOpciones, en el mismo orden: si falla, se corrige la copia.
        Assert.Equal(IconosDeOpciones.Todos, ofrecidos);
    }

    [Fact]
    public void La_app_tiene_dibujo_para_cada_icono()
    {
        var dibujos = Regex.Matches(Leer("canal", "web", "src", "opciones", "Icono.tsx"), "^  '?([a-z-]+)'?: <", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToHashSet();

        Assert.NotEmpty(dibujos);
        var sinDibujo = IconosDeOpciones.Todos.Select(i => i.Codigo).Except(dibujos).ToList();
        Assert.True(sinDibujo.Count == 0, $"Falta el dibujo en TRAZOS (canal/web/src/opciones/Icono.tsx) de: {string.Join(", ", sinDibujo)}.");
    }

    [Fact]
    public void Las_pantallas_ofrecen_las_funciones_de_la_plataforma()
    {
        var ofrecidas = Regex.Matches(DeLasPantallas(), "new\\(\"([a-z-]+)\", \"([^\"]+)\", \"([a-z-]+)\", \"([^\"]+)\"\\)")
            .Select(m => new OpcionDeLaPlataforma(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value)).ToList();

        // FuncionesDeLaPlataforma.Todas copia a OpcionesDeLaPlataforma.Todas, en el mismo orden: si falla, se corrige la copia.
        Assert.NotEmpty(ofrecidas);
        Assert.Equal(OpcionesDeLaPlataforma.Todas, ofrecidas);
    }

    [Fact]
    public void El_editor_de_textos_legales_dice_el_tope_de_la_API()
    {
        var clase = DeLasPantallas();
        clase = clase[clase.IndexOf("class TextosDeLaPlataforma", StringComparison.Ordinal)..];
        var escrito = Regex.Match(clase, "const int MaximoDelContenido = ([0-9_]+);");
        Assert.Equal(PublishChannelLegalTextCommandValidator.LargoMaximo, int.Parse(escrito.Groups[1].Value.Replace("_", "", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("MaximoDeAccesosRapidos", CatalogoDeOpciones.MaximoDeAccesosRapidos)]
    [InlineData("MaximoDelNombre", OpcionPropia.MaximoDelNombre)]
    [InlineData("MaximoDeLaDireccion", OpcionPropia.MaximoDelEnlace)]
    [InlineData("MaximoDelContenido", OpcionPropia.MaximoDelContenido)]
    [InlineData("MaximoDePropias", OpcionPropia.MaximoPorLista)]
    public void Las_pantallas_dicen_los_topes_de_la_API(string nombre, int valor)
    {
        var reglas = DeLasPantallas();
        reglas = reglas[reglas.IndexOf("class ReglasDeOpciones", StringComparison.Ordinal)..];
        var escrito = Regex.Match(reglas, $"public const int {nombre} = ([0-9_]+);");
        Assert.True(escrito.Success, $"ReglasDeOpciones.{nombre} tiene que existir.");
        Assert.Equal(valor, int.Parse(escrito.Groups[1].Value.Replace("_", "", StringComparison.Ordinal)));
    }
}
