using IngenIA365ERP.Navegador.Tests.Infraestructura;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Medicion;

/// <summary>
/// FEATURE 036, ETAPA 0 — CÓDIGO DE PRUEBA, NO SE INTEGRA. Las tablas pequeñas de consulta: cuánto tarda en abrir un diálogo con cinco
/// tablas simples y con cinco SfGrid, del clic a las cinco tablas completas y pintadas.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class TablasPequenasMedicion(ProductoCompleto producto, ITestOutputHelper salida)
{
    private const int Aperturas = 21; // la primera (en frío) se informa aparte

    public sealed record Resultado(string Motor, double PrimeraMs, double MedianaMs, double P95Ms, double MinMs, double MaxMs, int Nodos, double[] Todas);

    private const string Abrir = """
        ({ n, motor }) => new Promise(resolver => {
          const listo = () => {
            const c = document.querySelector(`#experimento-tablas[data-apertura="${n}"]`);
            if (!c) return false;
            if (motor === 'sf') {
              const g = c.querySelectorAll('.e-grid');
              return g.length === 5 && [...g].every(x => x.querySelectorAll('.e-gridcontent tr.e-row').length === 12 && x.querySelector('.e-summaryrow'));
            }
            const t = c.querySelectorAll('table');
            return t.length === 5 && [...t].every(x => x.querySelectorAll('tbody tr').length === 12);
          };
          const t0 = performance.now();
          const obs = new MutationObserver(() => {
            if (!listo()) return;
            obs.disconnect();
            requestAnimationFrame(() => setTimeout(() => resolver({ ms: performance.now() - t0, nodos: document.querySelector('#experimento-tablas').querySelectorAll('*').length }), 0));
          });
          obs.observe(document.body, { childList: true, subtree: true, attributes: true });
          document.querySelector('#experimento-abrir').click();
        })
        """;

    private sealed class Apertura
    {
        public double Ms { get; set; }
        public int Nodos { get; set; }
    }

    [Fact]
    public async Task Dialogo_con_cinco_tablas()
    {
        var coop = await CooperativaDeMedicion.PrepararAsync(producto);
        var pagina = await producto.PaginaNuevaAsync();
        await Sesion.EntrarAsync(pagina, coop.Administrador);

        var resultados = new List<Resultado>();
        // Dos pasadas por motor, alternadas, para que el orden no favorezca a ninguno; se informa la segunda.
        foreach (var motor in new[] { "propio", "sf", "sf", "propio" })
        {
            await Sesion.IrAsync(pagina, $"/experimento/tablas-pequenas?motor={motor}");
            var tiempos = new List<double>();
            var nodos = 0;
            for (var n = 1; n <= Aperturas; n++)
            {
                var a = await pagina.EvaluateAsync<Apertura>(Abrir, new { n, motor });
                tiempos.Add(a.Ms);
                nodos = a.Nodos;
                await pagina.EvaluateAsync("() => document.querySelector('#experimento-cerrar').click()");
                await pagina.WaitForFunctionAsync("() => !document.querySelector('#experimento-tablas')");
                await pagina.WaitForTimeoutAsync(60);
            }
            var resto = tiempos.Skip(1).OrderBy(x => x).ToList();
            resultados.Add(new Resultado(motor, Math.Round(tiempos[0], 1), Math.Round(Instrumentos.Mediana(resto), 1),
                Math.Round(resto[(int)Math.Ceiling(0.95 * resto.Count) - 1], 1), Math.Round(resto[0], 1), Math.Round(resto[^1], 1), nodos,
                [.. tiempos.Select(x => Math.Round(x, 1))]));
        }

        foreach (var r in resultados)
            salida.WriteLine($"{r.Motor,-6} primera {r.PrimeraMs,7:0.0} ms · mediana {r.MedianaMs,7:0.0} · p95 {r.P95Ms,7:0.0} · mín {r.MinMs:0.0} · máx {r.MaxMs:0.0} · {r.Nodos} nodos");
        await Instrumentos.GuardarAsync("tablas-pequenas", resultados);
        await pagina.Context.CloseAsync();
    }
}
