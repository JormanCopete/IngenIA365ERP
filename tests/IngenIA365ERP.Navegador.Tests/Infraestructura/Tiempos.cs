using System.Diagnostics;
using System.Text.Json;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>
/// Feature 036 (etapa 4): los tiempos del guion de teclado de un recorrido, para comparar la versión de hoy de una ventana con la del
/// kit (digitar no puede ser más de 10 % más lento, mediana de 3 corridas, como en la etapa 0). Cada paso mide desde que sale la tecla
/// hasta que el cursor llegó a donde debía; lo digitado se mide por tecla. Cada corrida agrega una línea a
/// <c>TestResults/tiempos/&lt;recorrido&gt;.jsonl</c> y lo escribe en la salida de la prueba. No decide nada: la comparación la hace
/// quien entrega la ventana y queda en su lista de aprobación.
/// </summary>
public sealed class Tiempos(string recorrido)
{
    private readonly List<Paso> _pasos = [];
    private readonly Stopwatch _reloj = new();

    /// <summary>Lo que se midió en un paso: los milisegundos y cuántas teclas lo hicieron (uno para un Enter).</summary>
    public sealed record Paso(string Nombre, double Ms, int Teclas);

    public IReadOnlyList<Paso> Pasos => _pasos;

    /// <summary>Mide un paso: <paramref name="hacer"/> manda las teclas y espera a que el cursor llegue.</summary>
    public async Task MedirAsync(string paso, Func<Task> hacer, int teclas = 1)
    {
        _reloj.Restart();
        await hacer();
        _pasos.Add(new Paso(paso, _reloj.Elapsed.TotalMilliseconds, teclas));
    }

    /// <summary>Anota un paso ya medido (lo usa <c>Recorrido.Cronometro</c>).</summary>
    public void Anotar(string paso, double ms) => _pasos.Add(new Paso(paso, ms, 1));

    /// <summary>Escribe los tiempos en la salida de la prueba y agrega la corrida al archivo del recorrido.</summary>
    public void Guardar(ITestOutputHelper salida)
    {
        var enter = _pasos.Where(p => p.Teclas == 1).Select(p => p.Ms).ToList();
        var digitado = _pasos.Where(p => p.Teclas > 1).ToList();
        var porTecla = digitado.Count == 0 ? 0 : digitado.Sum(p => p.Ms) / digitado.Sum(p => p.Teclas);
        salida.WriteLine($"Tiempos de «{recorrido}»: {enter.Count} pasos con Enter, {enter.Sum():0} ms en total (mediana {Mediana(enter):0.0} ms); " +
                         $"lo digitado, {porTecla:0.0} ms por tecla.");
        foreach (var p in _pasos) salida.WriteLine($"  {p.Nombre}: {p.Ms:0.0} ms" + (p.Teclas > 1 ? $" ({p.Teclas} teclas)" : ""));

        var carpeta = Path.Combine(SitioWeb.RaizDelRepositorio(), "TestResults", "tiempos");
        Directory.CreateDirectory(carpeta);
        var linea = JsonSerializer.Serialize(new { recorrido, cuando = DateTimeOffset.Now, pasos = _pasos });
        File.AppendAllText(Path.Combine(carpeta, $"{recorrido}.jsonl"), linea + "\n");
    }

    private static double Mediana(List<double> valores)
    {
        if (valores.Count == 0) return 0;
        var orden = valores.Order().ToList();
        return orden.Count % 2 == 1 ? orden[orden.Count / 2] : (orden[orden.Count / 2 - 1] + orden[orden.Count / 2]) / 2;
    }
}
