using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T319 y T322): lo que decide el selector de catálogo al buscar en el servidor: no busca con menos letras de
/// las pedidas, una búsqueda vieja no pisa a la nueva y un fallo se dice (Principio IX) en vez de quedar como «sin resultados».
/// </summary>
public class BusquedaDeCatalogoTests
{
    private static Func<string, CancellationToken, Task<IEnumerable<string>>> Devuelve(params string[] opciones) =>
        (texto, _) => Task.FromResult(opciones.Where(o => o.Contains(texto, StringComparison.OrdinalIgnoreCase)));

    [Fact]
    public async Task Con_menos_letras_de_las_pedidas_no_busca_y_lo_dice()
    {
        var llamadas = 0;
        var busqueda = new BusquedaDeCatalogo<string> { MinimoDeLetras = 3 };

        var opciones = await busqueda.BuscarAsync(" ca ", (_, _) => { llamadas++; return Task.FromResult(Enumerable.Empty<string>()); });

        opciones.Should().BeEmpty();
        llamadas.Should().Be(0);
        busqueda.SinResultados.Should().Be("Escriba al menos 3 letras");
        busqueda.Buscando.Should().BeFalse();
    }

    [Fact]
    public async Task Devuelve_lo_que_encuentra_y_si_no_hay_nada_lo_dice_con_lo_escrito()
    {
        var busqueda = new BusquedaDeCatalogo<string>();

        (await busqueda.BuscarAsync("cal", Devuelve("Cali", "Calima", "Buga"))).Should().Equal("Cali", "Calima");
        (await busqueda.BuscarAsync("xyz", Devuelve("Cali"))).Should().BeEmpty();
        busqueda.SinResultados.Should().Be("No hay resultados para «xyz»");
        busqueda.Error.Should().BeNull();
    }

    [Fact]
    public async Task Un_fallo_se_dice_y_la_siguiente_busqueda_buena_lo_borra()
    {
        var busqueda = new BusquedaDeCatalogo<string>();

        var opciones = await busqueda.BuscarAsync("cali", (_, _) => throw new HttpRequestException("el servidor no respondió"));

        opciones.Should().BeEmpty();
        busqueda.Error.Should().Be("No se pudo buscar: el servidor no respondió");
        busqueda.Buscando.Should().BeFalse();

        await busqueda.BuscarAsync("cali", Devuelve("Cali"));
        busqueda.Error.Should().BeNull();
    }

    [Fact]
    public async Task Una_busqueda_vieja_no_pisa_a_la_nueva()
    {
        var busqueda = new BusquedaDeCatalogo<string>();
        var lenta = new TaskCompletionSource<IEnumerable<string>>();
        CancellationToken tokenDeLaVieja = default;

        var vieja = busqueda.BuscarAsync("ca", (_, ct) => { tokenDeLaVieja = ct; return lenta.Task; });
        busqueda.Buscando.Should().BeTrue();
        var nueva = await busqueda.BuscarAsync("cali", Devuelve("Cali"));
        lenta.SetResult(["Cartago", "Cali"]);

        (await vieja).Should().BeNull("otra búsqueda la reemplazó");
        tokenDeLaVieja.IsCancellationRequested.Should().BeTrue();
        nueva.Should().Equal("Cali");
        busqueda.Buscando.Should().BeFalse();
    }
}
