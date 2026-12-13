using System.Runtime.InteropServices;
using Microsoft.Playwright;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>
/// Las capturas de referencia de los recorridos. Playwright para .NET toma la captura (tamaño fijo, animaciones apagadas, cursor
/// oculto, zonas enmascaradas) pero NO trae la comparación con una imagen guardada —eso sólo existe en su corredor de Node—, así
/// que la comparación es de aquí: píxel a píxel, hecha en el mismo navegador (un lienzo), sin ninguna biblioteca de imágenes.
/// <list type="bullet">
/// <item>La referencia vive en <c>Capturas/{plataforma}/{recorrido}/{nombre}.png</c>. Va por plataforma porque las letras no se
/// dibujan igual en Windows y en Linux.</item>
/// <item>Sin referencia, la captura se guarda como referencia nueva y la prueba lo dice (no falla: es la primera vez).</item>
/// <item><c>NAVEGADOR_ESCRIBIR_CAPTURAS=1</c> reescribe las referencias a propósito; el cambio se revisa en el PR.</item>
/// <item>Si difiere, quedan en <c>TestResults/capturas</c> la esperada, la obtenida y la diferencia en rojo.</item>
/// </list>
/// </summary>
public sealed class Capturas(Func<IBrowser> navegador, string recorrido)
{
    public Capturas(ProductoCompleto producto, string recorrido) : this(() => producto.Navegador, recorrido) { }

    /// <summary>Un píxel cuenta como distinto si algún canal cambia más que esto (de 255).</summary>
    public const int UmbralPorCanal = 24;

    /// <summary>La fracción de píxeles distintos que se tolera: 0,05 % (unos 520 píxeles de 1366×768).</summary>
    public const double FraccionTolerada = 0.0005;

    private static readonly string Plataforma = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "windows" : "linux";

    private static bool Escribir => Environment.GetEnvironmentVariable("NAVEGADOR_ESCRIBIR_CAPTURAS") == "1";

    /// <summary>Lo que se escribió como referencia nueva en esta corrida (para decirlo en la salida de la prueba).</summary>
    public List<string> Nuevas { get; } = [];

    /// <summary>
    /// Toma la captura de la pantalla y la compara con su referencia. <paramref name="mascaras"/> tapa lo que cambia entre
    /// corridas (fechas, consecutivos, nombres generados).
    /// </summary>
    public async Task CompararAsync(IPage pagina, string nombre, params ILocator[] mascaras)
    {
        var obtenida = await pagina.ScreenshotAsync(new PageScreenshotOptions
        {
            Type = ScreenshotType.Png,
            Animations = ScreenshotAnimations.Disabled,
            Caret = ScreenshotCaret.Hide,
            Scale = ScreenshotScale.Css,
            Mask = mascaras,
            MaskColor = "#7f7f7f",
        });
        await CompararConLaReferenciaAsync(obtenida, nombre);
    }

    /// <summary>
    /// Lo mismo, de un solo elemento (un diálogo, un panel). Sirve cuando lo que hay alrededor cambia entre corridas —la lista
    /// difuminada detrás de un diálogo— y taparlo taparía también el elemento.
    /// </summary>
    public async Task CompararAsync(ILocator elemento, string nombre, params ILocator[] mascaras)
    {
        var obtenida = await elemento.ScreenshotAsync(new LocatorScreenshotOptions
        {
            Type = ScreenshotType.Png,
            Animations = ScreenshotAnimations.Disabled,
            Caret = ScreenshotCaret.Hide,
            Scale = ScreenshotScale.Css,
            Mask = mascaras,
            MaskColor = "#7f7f7f",
        });
        await CompararConLaReferenciaAsync(obtenida, nombre);
    }

    private async Task CompararConLaReferenciaAsync(byte[] obtenida, string nombre)
    {
        var referencia = Path.Combine(CarpetaDeReferencias(), Plataforma, recorrido, nombre + ".png");
        if (Escribir || !File.Exists(referencia))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(referencia)!);
            await File.WriteAllBytesAsync(referencia, obtenida);
            Nuevas.Add($"{recorrido}/{nombre}");
            return;
        }

        var esperada = await File.ReadAllBytesAsync(referencia);
        var resultado = await DiferenciaAsync(esperada, obtenida);
        if (resultado.MismoTamano && resultado.Distintos <= resultado.Total * FraccionTolerada) return;

        var carpeta = Path.Combine(SitioWeb.RaizDelRepositorio(), "TestResults", "capturas", recorrido);
        Directory.CreateDirectory(carpeta);
        await File.WriteAllBytesAsync(Path.Combine(carpeta, nombre + ".esperada.png"), esperada);
        await File.WriteAllBytesAsync(Path.Combine(carpeta, nombre + ".obtenida.png"), obtenida);
        if (resultado.Diferencia is { } diferencia) await File.WriteAllBytesAsync(Path.Combine(carpeta, nombre + ".diferencia.png"), diferencia);
        var motivo = resultado.MismoTamano
            ? $"{resultado.Distintos} píxeles distintos de {resultado.Total} ({100.0 * resultado.Distintos / resultado.Total:0.###} %; se tolera {100 * FraccionTolerada:0.###} %)"
            : "el tamaño de la imagen cambió";
        throw new Xunit.Sdk.XunitException($"La captura «{recorrido}/{nombre}» difiere de su referencia: {motivo}. Las tres imágenes quedaron en {carpeta}.");
    }

    private sealed record Resultado(bool MismoTamano, long Distintos, long Total, byte[]? Diferencia);

    private sealed class Comparacion
    {
        public bool Tamano { get; set; }
        public long Distintos { get; set; }
        public long Total { get; set; }
        public string? Diferencia { get; set; }
    }

    private async Task<Resultado> DiferenciaAsync(byte[] esperada, byte[] obtenida)
    {
        await using var contexto = await navegador().NewContextAsync();
        var lienzo = await contexto.NewPageAsync();
        var r = await lienzo.EvaluateAsync<Comparacion>(GuionDeComparacion, new
        {
            a = "data:image/png;base64," + Convert.ToBase64String(esperada),
            b = "data:image/png;base64," + Convert.ToBase64String(obtenida),
            umbral = UmbralPorCanal,
        });
        var diferencia = r.Diferencia is { } url ? Convert.FromBase64String(url[(url.IndexOf(',') + 1)..]) : null;
        return new Resultado(r.Tamano, r.Distintos, r.Total, diferencia);
    }

    private static string CarpetaDeReferencias() =>
        Path.Combine(SitioWeb.RaizDelRepositorio(), "tests", "IngenIA365ERP.Navegador.Tests", "Capturas");

    private const string GuionDeComparacion = """
        async ({ a, b, umbral }) => {
          const cargar = src => new Promise((si, no) => { const i = new Image(); i.onload = () => si(i); i.onerror = no; i.src = src; });
          const [ia, ib] = await Promise.all([cargar(a), cargar(b)]);
          if (ia.width !== ib.width || ia.height !== ib.height) return { tamano: false, distintos: 0, total: 0, diferencia: null };
          const w = ia.width, h = ia.height;
          const datos = img => {
            const c = document.createElement('canvas'); c.width = w; c.height = h;
            const x = c.getContext('2d', { willReadFrequently: true }); x.drawImage(img, 0, 0);
            return x.getImageData(0, 0, w, h).data;
          };
          const da = datos(ia), db = datos(ib);
          const cd = document.createElement('canvas'); cd.width = w; cd.height = h;
          const xd = cd.getContext('2d'); const salida = xd.createImageData(w, h);
          let distintos = 0;
          for (let p = 0; p < da.length; p += 4) {
            const d = Math.max(Math.abs(da[p] - db[p]), Math.abs(da[p + 1] - db[p + 1]), Math.abs(da[p + 2] - db[p + 2]));
            if (d > umbral) { distintos++; salida.data[p] = 255; salida.data[p + 1] = 0; salida.data[p + 2] = 0; }
            else { const t = 255 - (255 - (da[p] + da[p + 1] + da[p + 2]) / 3) * 0.25; salida.data[p] = t; salida.data[p + 1] = t; salida.data[p + 2] = t; }
            salida.data[p + 3] = 255;
          }
          xd.putImageData(salida, 0, 0);
          return { tamano: true, distintos, total: w * h, diferencia: distintos ? cd.toDataURL('image/png') : null };
        }
        """;
}
