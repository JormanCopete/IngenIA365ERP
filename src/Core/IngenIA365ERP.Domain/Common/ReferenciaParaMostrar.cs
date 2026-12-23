namespace IngenIA365ERP.Domain.Common;

/// <summary>
/// 2026-12-21 (feature 039, B1): una referencia corta que un módulo compone y otros sólo muestran («ABC123 · 045 · DIC-2026»). Sus partes van
/// separadas por <see cref="Separador"/> y una parte vacía se omite, sin separadores sueltos. Quien la compone puede dejar
/// <see cref="NumeroDelDocumento"/> donde va el número del documento, que sólo existe al confirmarlo: quien confirma lo pone con
/// <see cref="ConNumero"/> sin saber de qué trata la referencia. (nuevo)
/// </summary>
public static class ReferenciaParaMostrar
{
    public const string Separador = " · ";

    /// <summary>La marca que se cambia por el número del documento al confirmarlo.</summary>
    public const string NumeroDelDocumento = "{documento}";

    public const int LargoMaximo = 80;

    /// <summary>Une las partes que tienen algo; nula si ninguna tiene.</summary>
    public static string? Componer(IEnumerable<string?> partes)
    {
        ArgumentNullException.ThrowIfNull(partes);
        var texto = string.Join(Separador, partes.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        return Normalizar(texto);
    }

    /// <summary>Pone el número del documento donde está la marca; sin número, esa parte se omite. Sin marca, la referencia queda igual.</summary>
    public static string? ConNumero(string? referencia, string? numero)
    {
        if (referencia is null || !referencia.Contains(NumeroDelDocumento, StringComparison.Ordinal)) return Normalizar(referencia);
        return Componer(referencia.Split(Separador).Select(p => p.Replace(NumeroDelDocumento, numero?.Trim() ?? string.Empty, StringComparison.Ordinal)));
    }

    /// <summary>¿La referencia es ese texto o lo tiene como una de sus partes, completa y sin distinguir mayúsculas?</summary>
    public static bool Contiene(string? referencia, string? texto)
    {
        var t = texto?.Trim();
        return referencia is not null && !string.IsNullOrEmpty(t)
            && (string.Equals(referencia, t, StringComparison.OrdinalIgnoreCase)
                || referencia.Split(Separador).Contains(t, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Sin espacios alrededor y a lo sumo <see cref="LargoMaximo"/>; nula si queda vacía.</summary>
    public static string? Normalizar(string? referencia)
    {
        var t = referencia?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length <= LargoMaximo ? t : t[..LargoMaximo].TrimEnd();
    }
}
