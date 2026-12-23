using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IngenIA365ERP.Domain.Assistant;

/// <summary>Qué clase de identidad se oculta; su nombre es el de la marca («Persona 1»).</summary>
public enum TipoDeIdentidad { Persona, Documento, Telefono, Correo, Direccion, Cuenta, Dato }

/// <summary>
/// Oculta identidades antes de que un texto salga hacia el proveedor del modelo y las repone al volver (feature 041, FR-034). Puro. Las marcas
/// son estables dentro de la conversación: la misma persona es siempre «Persona 1». La tabla de equivalencias se queda en el servidor.
/// <para>
/// Lo que viene en una columna se marca entero (<see cref="Marcar"/>). En texto libre (<see cref="EnTexto"/>) se ocultan los valores que la
/// conversación ya conoce y lo que tiene forma reconocible (correo, celular, documento con su etiqueta, cédula de diez dígitos). Un nombre
/// escrito a mano que la conversación aún no conoce no tiene forma reconocible: el panel lo advierte.
/// </para>
/// </summary>
public sealed partial class EnmascaradorDeIdentidades
{
    private const char Abre = '«';
    private const char Cierra = '»';
    private const int LargoMinimoEnTexto = 4;

    private readonly Dictionary<string, string> _realPorMarca = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _marcaPorValor = new(StringComparer.Ordinal);
    private readonly Dictionary<TipoDeIdentidad, int> _ultimo = [];
    private Regex? _conocidos;

    public IReadOnlyDictionary<string, string> Equivalencias => _realPorMarca;

    /// <summary>La marca de un valor; vacío si no hay nada que ocultar.</summary>
    public string Marcar(TipoDeIdentidad tipo, string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return string.Empty;
        var clave = Normalizar(valor);
        if (_marcaPorValor.TryGetValue(clave, out var marca)) return marca;
        var numero = _ultimo.GetValueOrDefault(tipo) + 1;
        marca = $"{Abre}{NombreDe(tipo)} {numero}{Cierra}";
        Registrar(tipo, numero, marca, valor.Trim());
        return marca;
    }

    /// <summary>El texto con lo reconocible oculto.</summary>
    public string EnTexto(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return string.Empty;
        // Primero lo ya conocido y después lo que tiene forma; lo que ya es una marca no se vuelve a tocar.
        var s = Conocidos() is { } conocidos ? FueraDeMarcas(texto, t => conocidos.Replace(t, m => _marcaPorValor.GetValueOrDefault(Normalizar(m.Value), m.Value))) : texto;
        s = FueraDeMarcas(s, t => PatronDeCorreo().Replace(t, m => Marcar(TipoDeIdentidad.Correo, m.Value)));
        s = FueraDeMarcas(s, t => PatronDeDocumentoConEtiqueta().Replace(t, m => m.Groups[1].Value + Marcar(TipoDeIdentidad.Documento, m.Groups[2].Value)));
        s = FueraDeMarcas(s, t => PatronDeCelular().Replace(t, m => Marcar(TipoDeIdentidad.Telefono, m.Value)));
        return FueraDeMarcas(s, t => PatronDeCedulaDeDiez().Replace(t, m => Marcar(TipoDeIdentidad.Documento, m.Value)));
    }

    /// <summary>El texto con cada marca conocida cambiada por su valor real. Una marca desconocida queda como está.</summary>
    public string Reponer(string? texto) =>
        string.IsNullOrEmpty(texto) ? string.Empty : PatronDeMarca().Replace(texto, m => _realPorMarca.GetValueOrDefault(m.Value, m.Value));

    public string? AJson() => _realPorMarca.Count == 0 ? null : JsonSerializer.Serialize(_realPorMarca);

    public static EnmascaradorDeIdentidades Desde(string? json)
    {
        var e = new EnmascaradorDeIdentidades();
        if (string.IsNullOrWhiteSpace(json)) return e;
        foreach (var (marca, real) in JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [])
        {
            var m = PatronDeMarca().Match(marca);
            if (!m.Success || TipoDe(m.Groups[1].Value) is not { } tipo) continue;
            e.Registrar(tipo, int.Parse(m.Groups[2].Value), marca, real);
        }
        return e;
    }

    private void Registrar(TipoDeIdentidad tipo, int numero, string marca, string real)
    {
        _realPorMarca[marca] = real;
        _marcaPorValor[Normalizar(real)] = marca;
        _ultimo[tipo] = Math.Max(_ultimo.GetValueOrDefault(tipo), numero);
        _conocidos = null;
    }

    private Regex? Conocidos()
    {
        if (_conocidos is not null) return _conocidos;
        // Los más largos primero: «ANA RUIZ DE PAZ» antes que «ANA RUIZ».
        var valores = _realPorMarca.Values.Where(v => v.Length >= LargoMinimoEnTexto).OrderByDescending(v => v.Length)
            .Select(v => string.Join(@"\s+", v.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape))).ToList();
        if (valores.Count == 0) return null;
        return _conocidos = new Regex(@"(?<![\p{L}\p{N}])(?:" + string.Join('|', valores) + @")(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static string FueraDeMarcas(string texto, Func<string, string> cambio)
    {
        var salida = new StringBuilder(texto.Length);
        var desde = 0;
        foreach (Match m in PatronDeMarca().Matches(texto))
        {
            salida.Append(cambio(texto[desde..m.Index])).Append(m.Value);
            desde = m.Index + m.Length;
        }
        return salida.Append(cambio(texto[desde..])).ToString();
    }

    private static string Normalizar(string valor) =>
        string.Join(' ', valor.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    private static string NombreDe(TipoDeIdentidad tipo) => tipo switch
    {
        TipoDeIdentidad.Telefono => "Teléfono",
        TipoDeIdentidad.Direccion => "Dirección",
        _ => tipo.ToString(),
    };

    private static TipoDeIdentidad? TipoDe(string nombre)
    {
        foreach (var tipo in Enum.GetValues<TipoDeIdentidad>())
            if (NombreDe(tipo) == nombre) return tipo;
        return null;
    }

    [GeneratedRegex(@"«(\p{L}+) (\d+)»")]
    private static partial Regex PatronDeMarca();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)+", RegexOptions.CultureInvariant)]
    private static partial Regex PatronDeCorreo();

    [GeneratedRegex(@"(\b(?:c\.?\s?c\.?|c\.?\s?e\.?|nit|c[eé]dula|documento|identificaci[oó]n|identificad[oa] con)\s*(?:n[°ºo]\.?|n[uú]mero|:|es|de ciudadan[ií]a)?\s*:?\s*)(\d[\d.\s]{4,14}\d(?:-\d)?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PatronDeDocumentoConEtiqueta();

    [GeneratedRegex(@"(?<![\d.,])(?:\+57\s?)?3\d{2}[\s-]?\d{3}[\s-]?\d{4}(?![\d.,]\d|\d)")]
    private static partial Regex PatronDeCelular();

    [GeneratedRegex(@"(?<![\d.,])1\d{9}(?![\d]|[.,]\d)")]
    private static partial Regex PatronDeCedulaDeDiez();
}

/// <summary>
/// Repone las identidades mientras el texto llega a pedazos: retiene desde una marca sin cerrar hasta tener la marca completa, para que en
/// pantalla no se vea nunca media marca.
/// </summary>
public sealed class ReponedorEnFlujo(EnmascaradorDeIdentidades enmascarador)
{
    private const int LargoMaximoDeMarca = 40;
    private string _pendiente = string.Empty;

    public string Agregar(string pedazo)
    {
        var texto = _pendiente + pedazo;
        var abre = texto.LastIndexOf('«');
        if (abre >= 0 && texto.IndexOf('»', abre) < 0 && texto.Length - abre <= LargoMaximoDeMarca)
        {
            _pendiente = texto[abre..];
            return enmascarador.Reponer(texto[..abre]);
        }
        _pendiente = string.Empty;
        return enmascarador.Reponer(texto);
    }

    public string Terminar()
    {
        var resto = enmascarador.Reponer(_pendiente);
        _pendiente = string.Empty;
        return resto;
    }
}
