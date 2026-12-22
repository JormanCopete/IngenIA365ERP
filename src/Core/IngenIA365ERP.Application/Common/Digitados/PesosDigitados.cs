using System.Globalization;

namespace IngenIA365ERP.Application.Common.Digitados;

/// <summary>
/// Lee un valor en pesos que llega como texto, igual que los campos de la pantalla (<c>LecturaDeValor</c> de Shared, que esta capa no puede ver;
/// <c>PesosDigitadosTests</c> compara las dos). <b>El punto es siempre decimal</b> (decisión del dueño, 2026-12-15): «150000.50» y «150000,50» son
/// 150.000,50; «150.000» no se acepta y el motivo dice qué escribir; «1.500.000» y «1.234,56» sólo tienen una lectura y se aceptan. (nuevo)
/// </summary>
public static class PesosDigitados
{
    public const int Decimales = 2;

    /// <summary>El valor, o el motivo por el que no se entiende. Vacío vale nulo y no tiene motivo.</summary>
    public static (decimal? Valor, string? Motivo) Leer(string? texto)
    {
        var t = (texto ?? string.Empty).Replace("$", string.Empty).Replace(' ', ' ').Replace(' ', ' ').Trim();
        if (t.Length == 0) return (null, null);
        if (t.StartsWith('-')) return (null, "El valor no puede ser negativo.");
        if (t.StartsWith('+')) t = t[1..].Trim();
        if (!t.Any(char.IsAsciiDigit) || t.Any(c => !char.IsAsciiDigit(c) && c is not ('.' or ',' or ' ')))
            return (null, "Escriba sólo números, sin separar los miles (50000).");

        // El decimal es el único separador o, si hay de los dos, el último. Varios iguales sólo pueden ser de miles.
        var puntos = t.Count(c => c == '.');
        var comas = t.Count(c => c == ',');
        var i = puntos + comas == 1 || (puntos > 0 && comas > 0) ? t.LastIndexOfAny(['.', ',']) : -1;
        var enteros = i < 0 ? t : t[..i];
        var fraccion = i < 0 ? string.Empty : t[(i + 1)..];
        if (!fraccion.All(char.IsAsciiDigit) || (enteros.Length > 0 && !SinSepararOEnMiles(enteros)))
            return (null, "No se entiende el valor: escríbalo sin separar los miles y con un solo punto o coma para los decimales (1234.5).");

        var digitos = new string(enteros.Where(char.IsAsciiDigit).ToArray());
        if (fraccion.Length > Decimales)
        {
            var sinCeros = digitos.TrimStart('0');
            return (null, fraccion.Length == 3 && sinCeros.Length is >= 1 and <= 3
                ? $"{(t[i] == '.' ? "El punto" : "La coma")} es el decimal y aquí caben {Decimales}: si son miles, escriba {sinCeros}{fraccion}."
                : $"Admite hasta {Decimales} decimales.");
        }

        var numero = (digitos.Length == 0 ? "0" : digitos) + (fraccion.Length > 0 ? "." + fraccion : string.Empty);
        return decimal.TryParse(numero, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var valor)
            ? (valor, null)
            : (null, "El valor es demasiado grande.");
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
