using System.Globalization;
using IngenIA365ERP.Shared.Configuration;

namespace IngenIA365ERP.Shared.Services.Pagos;

/// <summary>
/// Feature 022 (T053; FR-007): leer y mostrar un valor sin las sorpresas del <c>type=number</c>, que según el equipo lee «1,5» como 15.
/// <para>
/// <b>El punto es siempre decimal, en cantidades y en dinero</b> (decisión del dueño, 2026-12-15; reemplaza el pedido del 2026-12-10, que
/// leía «15.680» como quince mil, y la regla del 2026-12-14, que sólo tomaba «0.xxx» por decimal):
/// </para>
/// <list type="bullet">
/// <item>Un solo separador, punto o coma, es el decimal: «1.500» es 1,5; «15.680», 15,68; «0.125», 0,125; «1,5», 1,5. Los miles se
/// escriben sin separador: «50000».</item>
/// <item>Si el campo no admite los decimales escritos («50.000» en pesos enteros o con dos decimales), no se acepta y el motivo dice qué
/// escribir. Nunca se lee cincuenta ni cincuenta mil.</item>
/// <item>Varios separadores sólo se aceptan si no hay otra lectura (lo que se copia de un informe o de una hoja de cálculo): «1.234,56» y
/// «1,234.56» son 1234,56 (el último es el decimal) y «1.234.567» es 1234567. Un espacio sólo puede separar miles: «50 000» es 50000.</item>
/// </list>
/// Lo que sólo se lee en pantalla va con el formato del producto («50,000»); lo que se digita se muestra con <see cref="ParaEditar"/>, sin
/// separar los miles, para que se pueda volver a leer. Pura y sin estado: la usa <c>CampoDeValor</c>.
/// </summary>
public static class LecturaDeValor
{
    private static readonly CultureInfo Colombia = CulturaDelProducto.Cultura;

    /// <summary>El valor con el formato de la pantalla: «50,000», «1,234.5» (con <paramref name="decimales"/>), o vacío si es nulo.</summary>
    public static string Mostrar(decimal? valor, int decimales = 0) =>
        valor is { } v ? v.ToString(decimales <= 0 ? "N0" : "N" + decimales, Colombia) : "";

    /// <summary>
    /// El valor como se digita: con sus decimales y <b>sin separar los miles</b> («50000», «1234.50»). Es lo que muestra un campo que se
    /// puede editar: con «50,000», corregir un dígito dejaría una coma que ya no es de miles.
    /// </summary>
    public static string ParaEditar(decimal? valor, int decimales = 0) =>
        valor is { } v ? v.ToString("F" + Math.Max(0, decimales), Colombia) : "";

    /// <summary>Un monto como se digita, con sus centavos sólo si los tiene («46782», «46782.35»): para el texto de ejemplo de un campo.</summary>
    public static string MontoParaEditar(decimal? valor) =>
        valor is { } v ? ParaEditar(v, v == decimal.Truncate(v) ? 0 : DecimalesDeMonto) : "";

    /// <summary>
    /// Los decimales de un monto en pesos: los de <c>Redondeo.Montos</c> en su modo más fino («Centavo»). Con «Peso» los montos llegan
    /// enteros y se ven igual; con «Centavo» un total con centavos se puede escribir exacto.
    /// </summary>
    public const int DecimalesDeMonto = 2;

    /// <summary>
    /// 2026-11-12: un monto como se lee en la pantalla de cobro: sin decimales si es entero («46,782») y con sus centavos si los tiene
    /// («46,782.35»). Con «N0» un total de 46,782.35 se veía 46,782 y nadie podía escribir lo que de verdad faltaba.
    /// </summary>
    public static string MostrarMonto(decimal? valor) =>
        valor is { } v ? Mostrar(v, v == decimal.Truncate(v) ? 0 : DecimalesDeMonto) : "";

    /// <summary>
    /// Lee lo escrito. Devuelve <c>Valido=false</c> y un motivo si no se entiende. Vacío es válido y vale nulo.
    /// Admite «$», espacios y un «+» al inicio («+5» es 5); el signo menos, sólo si <paramref name="permiteNegativos"/>. Cantidad y dinero se leen igual;
    /// <paramref name="cantidad"/> sólo cambia cómo se dice el motivo.
    /// </summary>
    public static (bool Valido, decimal? Valor, string? Motivo) Leer(string? texto, int decimales = 0, bool permiteNegativos = false, bool cantidad = false)
    {
        var t = (texto ?? "").Replace("$", "").Replace('\u00A0', ' ').Replace('\u202F', ' ').Trim();
        if (t.Length == 0) return (true, null, null);

        var negativo = t.StartsWith('-');
        if (negativo)
        {
            if (!permiteNegativos) return (false, null, "El valor no puede ser negativo.");
            t = t[1..].Trim();
        }
        else if (t.StartsWith('+')) t = t[1..].Trim();

        if (!t.Any(char.IsAsciiDigit) || t.Any(c => !char.IsAsciiDigit(c) && c is not ('.' or ',' or ' ')))
            return (false, null, "Escriba sólo números, sin separar los miles (50000).");

        // El decimal es el único separador o, si hay de los dos, el último. Varios iguales sólo pueden ser de miles.
        var puntos = t.Count(c => c == '.');
        var comas = t.Count(c => c == ',');
        var i = puntos + comas == 1 || (puntos > 0 && comas > 0) ? t.LastIndexOfAny(['.', ',']) : -1;
        var enteros = i < 0 ? t : t[..i];
        var fraccion = i < 0 ? "" : t[(i + 1)..];
        if (!fraccion.All(char.IsAsciiDigit) || (enteros.Length > 0 && !SinSepararOEnMiles(enteros)))
            return (false, null, "No se entiende el valor: escríbalo sin separar los miles y con un solo punto o coma para los decimales (1234.5).");

        var digitos = new string(enteros.Where(char.IsAsciiDigit).ToArray());
        if (fraccion.Length > Math.Max(0, decimales)) return (false, null, MotivoDeSobraDeDecimales(digitos, t[i], fraccion, decimales, cantidad));

        var numero = (digitos.Length == 0 ? "0" : digitos) + (fraccion.Length > 0 ? "." + fraccion : "");
        if (!decimal.TryParse(numero, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var valor))
            return (false, null, "El valor es demasiado grande.");
        return (true, negativo ? -valor : valor, null);
    }

    /// <summary>
    /// Por qué no caben los decimales. Con tres cifras tras el separador («50.000») lo más probable es que quisiera decir miles: se dice
    /// qué escribir para eso.
    /// </summary>
    private static string MotivoDeSobraDeDecimales(string enteros, char separador, string fraccion, int decimales, bool cantidad)
    {
        if (fraccion.Length == 3 && enteros.TrimStart('0').Length is >= 1 and <= 3)
        {
            var cual = separador == '.' ? "El punto" : "La coma";
            var admite = decimales <= 0 ? "aquí no van decimales" : $"aquí caben {decimales}";
            return $"{cual} es el decimal y {admite}: si son miles, escriba {enteros.TrimStart('0')}{fraccion}.";
        }
        if (decimales > 0) return $"Admite hasta {decimales} decimales.";
        return cantidad ? "Esta cantidad es entera: escríbala sin decimales." : "En pesos no hay decimales: escriba el valor entero (50000).";
    }

    /// <summary>Sólo dígitos, o grupos de tres tras el primero (de uno a tres dígitos, sin empezar por cero) con un mismo separador.</summary>
    private static bool SinSepararOEnMiles(string t)
    {
        if (t.All(char.IsAsciiDigit)) return true;
        var grupos = t.Split(t.First(c => !char.IsAsciiDigit(c)));
        return grupos[0].Length is >= 1 and <= 3 && grupos[0][0] != '0' && grupos[0].All(char.IsAsciiDigit)
            && grupos.Skip(1).All(g => g.Length == 3 && g.All(char.IsAsciiDigit));
    }
}
