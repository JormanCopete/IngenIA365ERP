using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using Xunit;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 036 (decisión del dueño, 2026-12-15): en Ventas, el punto de venta e Inventario una cantidad, un peso, un volumen o un factor se digita
/// con <c>CampoDeValor</c>, como en Compras. El campo numérico del navegador (<c>type="number"</c>) pierde la coma según el equipo: «1,5»
/// queda en 15, sin aviso. El punto es decimal en los dos.
/// <para>
/// En esas carpetas todo <c>type="number"</c> tiene que estar en <see cref="NoSonCantidades"/> con lo que es (un número de documento, un
/// porcentaje, pesos, un conteo entero). Uno nuevo hace fallar la prueba: si es una cantidad va en <c>CampoDeValor</c> con
/// <c>EsCantidad="true"</c> (o <c>CampoCantidad</c>, en una pantalla con el kit). Compras tiene su propia prueba, sin excepciones:
/// <see cref="LasComprasNoUsanElCampoNumericoDelNavegador"/>.
/// </para>
/// </summary>
public class LasCantidadesNoUsanElCampoNumericoDelNavegador
{
    private static readonly string[] Carpetas =
        ["Pages/Ventas", "Pages/Pos", "Pages/Inventario", "Components/Ventas", "Components/Pos", "Components/Inventario"];

    private static readonly Regex Entrada = new(@"<input\b.*?/>", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex Numerica = new(@"type\s*=\s*""number""", RegexOptions.Compiled);
    private static readonly Regex DeValor = new(@"<(CampoDeValor|CampoCantidad)\b.*?/>", RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>Archivo, lo que distingue al campo dentro de su etiqueta, y qué es.</summary>
    private static readonly (string Archivo, string Campo, string QueEs)[] NoSonCantidades =
    [
        ("Pages/Pos/PuntoDeVenta.razor", "Dialogos.Descuento.Porcentaje", "porcentaje"),
        ("Pages/Pos/PuntoDeVenta.razor", "Dialogos.Descuento.Valor", "pesos"),
        ("Pages/Pos/PuntoDeVenta.razor", "Dialogos.Precio", "pesos"),
        ("Pages/Ventas/CamposAdicionales.razor", "_f.MaxLength", "caracteres"),
        ("Pages/Ventas/CamposAdicionales.razor", "_f.SortOrder", "orden"),
        ("Pages/Ventas/Documentos.razor", "_numero", "número de documento"),
        ("Pages/Ventas/Documentos.razor", "_valorDesde", "pesos"),
        ("Pages/Ventas/Documentos.razor", "_valorHasta", "pesos"),
        ("Pages/Ventas/DocumentosElectronicos.razor", "_valorDesde", "pesos"),
        ("Pages/Ventas/DocumentosElectronicos.razor", "_valorHasta", "pesos"),
        ("Pages/Ventas/ListaDePrecios.razor", "_nuevos", "pesos"),
        ("Pages/Ventas/NuevaNotaCredito.razor", "linea.Valor", "pesos"),
        ("Pages/Ventas/Promociones.razor", "f.Porcentaje", "porcentaje"),
        ("Pages/Ventas/Promociones.razor", "f.Valor", "pesos"),
        ("Pages/Ventas/Promociones.razor", "f.PrecioPaquete", "pesos"),
        ("Pages/Ventas/Promociones.razor", "t.Precio", "pesos"),
        ("Pages/Ventas/PuntosDeVenta.razor", "_copias", "copias"),
        ("Pages/Ventas/TopesDeDescuento.razor", "_linea", "porcentaje"),
        ("Pages/Ventas/TopesDeDescuento.razor", "_total", "porcentaje"),
        ("Pages/Ventas/Vendedores.razor", "_tipo", "código"),
        ("Pages/Inventario/ActualizacionMasiva.razor", "_valor", "pesos o porcentaje"),
        ("Pages/Inventario/ActualizacionMasiva.razor", "_redondeo", "pesos"),
        ("Pages/Inventario/AjusteDetalle.razor", "l.Costo", "pesos"),
        ("Pages/Inventario/Informes.razor", "\"days\"", "días"),
        ("Pages/Inventario/Informes.razor", "\"year\"", "año"),
        ("Pages/Inventario/PoliticasDeAprobacion.razor", ".Umbral", "pesos"),
        ("Pages/Inventario/PoliticasDeAprobacion.razor", "_monto", "pesos"),
        ("Pages/Inventario/TiposDeDocumento.razor", "_f.FirstNumber", "número de documento"),
        ("Pages/Inventario/TiposDeDocumento.razor", "_s.NextValue", "número de documento"),
        ("Components/Ventas/EditorDelCiclo.razor", "l.Precio", "pesos"),
        ("Components/Ventas/EditorDelCiclo.razor", "l.Descuento", "porcentaje"),
        ("Components/Ventas/FiltrosDeCotizaciones.razor", "Filtro.Numero", "número de documento"),
        ("Components/Pos/ConteoPorDenominaciones.razor", "@cantidad", "billetes y monedas enteros"),
        ("Components/Pos/LotesDeDatafono.razor", "l.Total", "pesos"),
        ("Components/Pos/LotesDeDatafono.razor", "l.Count", "comprobantes enteros"),
        ("Components/Pos/VentasParaReimprimir.razor", "_numero", "número de documento"),
        ("Components/Inventario/AtributosDeVarianteDialog.razor", "v.SortOrder", "orden"),
        ("Components/Inventario/CatalogoDeInventario.razor", "campo.Clave", "entero de un catálogo"),
    ];

    /// <summary>Las cantidades que el 2026-12-15 dejaron el campo del navegador: siguen siendo campos de valor y cantidades.</summary>
    private static readonly (string Archivo, string Campo)[] Cantidades =
    [
        ("Pages/Pos/PuntoDeVenta.razor", "Dialogos.Cantidad"),
        ("Components/Ventas/EditorDelCiclo.razor", "l.Cantidad"),
        ("Pages/Ventas/NuevaNotaCredito.razor", "linea.Cantidad"),
        ("Pages/Ventas/Promociones.razor", "f.Lleve"),
        ("Pages/Ventas/Promociones.razor", "f.Pague"),
        ("Pages/Ventas/Promociones.razor", "t.Desde"),
        ("Pages/Ventas/Promociones.razor", "a.CantidadEnPaquete"),
        ("Pages/Inventario/AjusteDetalle.razor", "_cantidadDeKits"),
        ("Pages/Inventario/AjusteDetalle.razor", "l.Cantidad"),
        ("Pages/Inventario/Traslado.razor", "l.Cantidad"),
        ("Pages/Inventario/Traslado.razor", "r.Recibido"),
        ("Pages/Inventario/Traslado.razor", "r.Sobrante"),
        ("Pages/Inventario/Traslado.razor", "_cantidadAResolver"),
        ("Pages/Inventario/Conteo.razor", "_cantidad"),
        ("Pages/Inventario/BodegaDetalle.razor", "_minimo"),
        ("Pages/Inventario/BodegaDetalle.razor", "_punto"),
        ("Pages/Inventario/BodegaDetalle.razor", "_maximo"),
        ("Pages/Inventario/ProductoDetalle.razor", "Formulario.Weight"),
        ("Pages/Inventario/ProductoDetalle.razor", "Formulario.Volume"),
        ("Pages/Inventario/ProductoDetalle.razor", "c.Cantidad"),
        ("Pages/Inventario/ProductoDetalle.razor", "FactorNuevo"),
    ];

    private static string Shared => Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared");

    [Fact]
    public void Todo_type_number_de_ventas_pos_e_inventario_dice_que_no_es_una_cantidad()
    {
        var hallados = new List<string>();
        var usadas = new HashSet<(string, string)>();
        foreach (var carpeta in Carpetas)
        {
            var ruta = Path.Combine(Shared, carpeta);
            Assert.True(Directory.Exists(ruta), $"No se encontró {carpeta}: la prueba no estaría mirando nada.");
            foreach (var archivo in Directory.EnumerateFiles(ruta, "*.razor", SearchOption.AllDirectories))
            {
                var relativo = Path.GetRelativePath(Shared, archivo).Replace('\\', '/');
                var fuente = File.ReadAllText(archivo);
                foreach (Match m in Entrada.Matches(fuente))
                {
                    if (!Numerica.IsMatch(m.Value)) continue;
                    var conocido = NoSonCantidades.FirstOrDefault(n => n.Archivo == relativo && Nombra(m.Value, n.Campo));
                    if (conocido.Archivo is null) hallados.Add($"{relativo}:{fuente[..m.Index].Count(ch => ch == '\n') + 1}");
                    else usadas.Add((conocido.Archivo, conocido.Campo));
                }
            }
        }

        Assert.True(hallados.Count == 0,
            "Una cantidad va en CampoDeValor con EsCantidad=\"true\", no en type=\"number\" (según el equipo lee «1,5» como 15). Si no es una cantidad, dígalo en NoSonCantidades: "
            + string.Join(", ", hallados));
        var sobran = NoSonCantidades.Where(n => !usadas.Contains((n.Archivo, n.Campo))).Select(n => $"{n.Archivo} ({n.Campo})").ToList();
        Assert.True(sobran.Count == 0, "Ya no existen: quítelos de NoSonCantidades: " + string.Join(", ", sobran));
    }

    [Fact]
    public void Las_cantidades_se_leen_como_cantidades()
    {
        var faltan = Cantidades
            .Where(c => !DeValor.Matches(File.ReadAllText(Path.Combine(Shared, c.Archivo)))
                .Any(m => Nombra(m.Value, c.Campo) && (m.Groups[1].Value == "CampoCantidad" || m.Value.Contains("EsCantidad=\"true\"", StringComparison.Ordinal))))
            .Select(c => $"{c.Archivo} ({c.Campo})")
            .ToList();

        Assert.True(faltan.Count == 0, "Deben ser CampoDeValor con EsCantidad=\"true\" (así dice el motivo como cantidad): " + string.Join(", ", faltan));
    }

    /// <summary>El campo por su nombre completo: «_valor» no es «_valorDesde».</summary>
    private static bool Nombra(string etiqueta, string campo) =>
        Regex.IsMatch(etiqueta, @"(?<![\w])" + Regex.Escape(campo) + @"(?![\w])");
}
