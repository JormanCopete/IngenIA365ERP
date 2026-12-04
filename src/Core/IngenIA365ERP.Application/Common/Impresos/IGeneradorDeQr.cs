namespace IngenIA365ERP.Application.Common.Impresos;

/// <summary>
/// El código QR como imagen PNG (2026-12-03: la tirilla HTML del POS lo pinta como la representación en PDF). Lo implementa la API con QRCoder,
/// la única capa que conoce esa librería; sin implementación, la tirilla sale sin QR. (nuevo)
/// </summary>
public interface IGeneradorDeQr
{
    /// <summary>El PNG del QR de <paramref name="contenido"/>.</summary>
    byte[] Png(string contenido);
}

/// <summary>Ayudas sobre <see cref="IGeneradorDeQr"/>. (nuevo)</summary>
public static class GeneradorDeQrExtensions
{
    /// <summary>El QR como <c>data:image/png;base64,…</c>, o nulo sin contenido o sin generador.</summary>
    public static string? DataUri(this IGeneradorDeQr? generador, string? contenido) =>
        generador is null || string.IsNullOrWhiteSpace(contenido) ? null : $"data:image/png;base64,{Convert.ToBase64String(generador.Png(contenido))}";
}
