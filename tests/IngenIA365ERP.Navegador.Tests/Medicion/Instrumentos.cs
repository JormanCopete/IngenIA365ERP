using System.Text.Json;
using Microsoft.Playwright;

namespace IngenIA365ERP.Navegador.Tests.Medicion;

/// <summary>
/// FEATURE 036, ETAPA 0 — CÓDIGO DE PRUEBA, NO SE INTEGRA. Lo que mide el navegador por dentro: cada tecla (Event Timing: de la
/// tecla al siguiente cuadro pintado, y cuánto de eso fue código corriendo), las tareas largas y el conteo de teclas recibidas.
/// </summary>
public static class Instrumentos
{
    /// <summary>Se instala antes de que cargue la página.</summary>
    public const string Guion = """
        (() => {
          const m = window.__m = { teclas: 0, eventos: [], largas: [] };
          window.addEventListener('keydown', () => { m.teclas++; }, true);
          try {
            new PerformanceObserver(l => { for (const e of l.getEntries()) if (e.name === 'keydown')
              m.eventos.push({ d: e.duration, p: e.processingEnd - e.processingStart, e: e.processingStart - e.startTime }); })
              .observe({ type: 'event', durationThreshold: 16, buffered: true });
            new PerformanceObserver(l => { for (const e of l.getEntries()) m.largas.push(e.duration); }).observe({ type: 'longtask', buffered: true });
          } catch (err) { m.error = String(err); }
          window.__reiniciar = () => { m.teclas = 0; m.eventos = []; m.largas = []; };
        })();
        """;

    public sealed class Lectura
    {
        public int Teclas { get; set; }
        public List<Evento> Eventos { get; set; } = [];
        public List<double> Largas { get; set; } = [];
        public string? Error { get; set; }
    }

    public sealed class Evento
    {
        /// <summary>De la tecla al siguiente cuadro pintado (ms, en pasos de 8).</summary>
        public double D { get; set; }
        /// <summary>Lo que tardaron los manejadores de la tecla (ms).</summary>
        public double P { get; set; }
        /// <summary>Lo que la tecla esperó en cola antes de atenderse (ms).</summary>
        public double E { get; set; }
    }

    public static Task ReiniciarAsync(IPage pagina) => pagina.EvaluateAsync("() => window.__reiniciar()");

    public static async Task<Lectura> LeerAsync(IPage pagina)
    {
        // Los observadores entregan con un cuadro de retraso: se espera a que pasen dos antes de leer.
        await pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(r, 120))))");
        var json = await pagina.EvaluateAsync<string>("() => JSON.stringify(window.__m)");
        return JsonSerializer.Deserialize<Lectura>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    /// <summary>Resumen de las teclas: cuántas, cuántas pasaron de 16, 50 y 100 ms hasta pintarse, y los percentiles.</summary>
    public static ResumenDeTeclas Resumir(Lectura l)
    {
        // Las teclas que no aparecen en Event Timing tardaron menos de 16 ms: se cuentan con 8 ms (la mitad del umbral).
        var duraciones = l.Eventos.Select(e => e.D).Concat(Enumerable.Repeat(8d, Math.Max(0, l.Teclas - l.Eventos.Count))).OrderBy(x => x).ToList();
        double P(double q) => duraciones.Count == 0 ? 0 : duraciones[Math.Min(duraciones.Count - 1, (int)Math.Ceiling(q * duraciones.Count) - 1)];
        return new ResumenDeTeclas(l.Teclas, l.Eventos.Count(e => e.D >= 16), l.Eventos.Count(e => e.D >= 50), l.Eventos.Count(e => e.D >= 100),
            P(0.50), P(0.95), duraciones.Count == 0 ? 0 : duraciones[^1], Math.Round(l.Eventos.Sum(e => e.P), 1), l.Largas.Count, Math.Round(l.Largas.Sum(), 1));
    }

    public sealed record ResumenDeTeclas(int Teclas, int De16, int De50, int De100, double P50, double P95, double Max, double ProcesoTotalMs, int TareasLargas, double TareasLargasMs);

    public static double Mediana(IEnumerable<double> valores)
    {
        var v = valores.OrderBy(x => x).ToList();
        return v.Count == 0 ? 0 : v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
    }

    public static string CarpetaDeResultados()
    {
        var carpeta = Path.Combine(Infraestructura.SitioWeb.RaizDelRepositorio(), "artifacts", "navegador", "medicion");
        Directory.CreateDirectory(carpeta);
        return carpeta;
    }

    public static Task GuardarAsync(string nombre, object resultado) =>
        File.WriteAllTextAsync(Path.Combine(CarpetaDeResultados(), nombre + ".json"),
            JsonSerializer.Serialize(resultado, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
}
