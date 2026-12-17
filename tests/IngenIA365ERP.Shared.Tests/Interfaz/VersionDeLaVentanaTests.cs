using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Services.Interfaz;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Sesion;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Interfaz;

/// <summary>
/// Feature 036 (T416, revisión del #505): la ventana del piloto pinta la versión que dice el interruptor y, si preguntarle falla por lo
/// que sea, la de hoy. Antes una excepción dejaba el indicador de espera para siempre.
/// </summary>
public class VersionDeLaVentanaTests : PruebaDelKit
{
    private static readonly DateTime Ahora = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>Las ventanas nuevas que el usuario eligió en sus preferencias; cada prueba dice cuáles (o que preguntar falla).</summary>
    private sealed class Preferencias
    {
        public Func<IReadOnlyList<string>?> DelUsuario { get; set; } = () => [];
    }

    private readonly Preferencias _preferencias;

    public VersionDeLaVentanaTests() : this(new Preferencias()) { }

    // El interruptor va en los servicios antes del Renderer, que PruebaDelKit pide en su constructor y cierra la lista.
    private VersionDeLaVentanaTests(Preferencias preferencias) : base(servicios => servicios.AddSingleton(new InterruptorDeVentanas(
        new RenovadorDeSesion(new AlmacenEnMemoria(), new FabricaDeUnSoloServidor(new ServidorFalso()), new RelojFijo(Ahora)),
        _ => Task.FromResult(preferencias.DelUsuario()))))
    {
        _preferencias = preferencias;
    }

    private IRenderedComponent<VersionDeLaVentana> Pintar() =>
        Render<VersionDeLaVentana>(p => p
            .Add(v => v.Ventana, "productos")
            .Add(v => v.Nueva, "<p id=\"nueva\">con el kit</p>")
            .AddChildContent("<p id=\"hoy\">la de hoy</p>"));

    [Fact]
    public void Apagada_pinta_la_version_de_hoy()
    {
        var cut = Pintar();

        cut.WaitForAssertion(() => cut.FindAll("#hoy").Should().ContainSingle());
        cut.FindAll("#nueva").Should().BeEmpty();
    }

    [Fact]
    public void Encendida_por_el_usuario_pinta_la_nueva()
    {
        _preferencias.DelUsuario = () => ["productos"];

        var cut = Pintar();

        cut.WaitForAssertion(() => cut.FindAll("#nueva").Should().ContainSingle());
        cut.FindAll("#hoy").Should().BeEmpty();
    }

    [Fact]
    public void Si_preguntar_falla_pinta_la_version_de_hoy_y_no_se_queda_esperando()
    {
        _preferencias.DelUsuario = () => throw new NotSupportedException("una falla que el interruptor no espera");

        var cut = Pintar();

        cut.WaitForAssertion(() => cut.FindAll("#hoy").Should().ContainSingle());
        cut.FindAll("#nueva").Should().BeEmpty();
        cut.FindAll(".esta-cargando").Should().BeEmpty("la espera se quita aunque preguntar falle");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Avisa_cuando_ya_pinto_para_poner_el_cursor(bool encendida)
    {
        _preferencias.DelUsuario = () => encendida ? ["productos"] : [];
        var avisos = 0;

        var cut = Render<VersionDeLaVentana>(p => p
            .Add(v => v.Ventana, "productos")
            .Add(v => v.Nueva, "<p id=\"nueva\">con el kit</p>")
            .Add(v => v.AlPintar, () => { avisos++; })
            .AddChildContent("<p id=\"hoy\">la de hoy</p>"));

        cut.WaitForAssertion(() => avisos.Should().Be(1));
        cut.FindAll(encendida ? "#nueva" : "#hoy").Should().ContainSingle();
    }
}
