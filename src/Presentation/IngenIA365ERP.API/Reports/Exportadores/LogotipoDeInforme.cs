using System.Buffers.Binary;

namespace IngenIA365ERP.API.Reports.Exportadores;

/// <summary>
/// 2026-12-17: el logotipo de la cooperativa con su tamaño en puntos de imagen, para ponerlo en el PDF, el Excel y el Word sin deformarlo. Sólo PNG y
/// JPEG, que son los que abren los tres; con otro formato, o con una imagen dañada, el documento sale sin logotipo. (nuevo)
/// </summary>
internal sealed record LogotipoDeInforme(byte[] Bytes, int Ancho, int Alto, bool EsPng)
{
    private static readonly byte[] FirmaPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static LogotipoDeInforme? Leer(byte[]? b)
    {
        if (b is null || b.Length < 24) return null;
        if (b.AsSpan(0, 8).SequenceEqual(FirmaPng))
            return Crear(b, BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(20)), esPng: true);
        return b[0] == 0xFF && b[1] == 0xD8 ? Jpeg(b) : null;
    }

    /// <summary>El tamaño mayor que cabe en la caja sin perder la proporción.</summary>
    public (int Ancho, int Alto) Encajar(int anchoMaximo, int altoMaximo)
    {
        var escala = Math.Min(anchoMaximo / (double)Ancho, altoMaximo / (double)Alto);
        return (Math.Max(1, (int)(Ancho * escala)), Math.Max(1, (int)(Alto * escala)));
    }

    /// <summary>Recorre los segmentos hasta el que declara el tamaño (SOF0 a SOF15, sin las tablas DHT, JPG y DAC).</summary>
    private static LogotipoDeInforme? Jpeg(byte[] b)
    {
        var i = 2;
        while (i + 9 < b.Length && b[i] == 0xFF)
        {
            var marca = b[i + 1];
            if (marca is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
                return Crear(b, BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(i + 7)), BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(i + 5)), esPng: false);
            i += 2 + BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(i + 2));
        }
        return null;
    }

    private static LogotipoDeInforme? Crear(byte[] b, int ancho, int alto, bool esPng)
    {
        if (ancho <= 0 || alto <= 0) return null;
        try
        {
            // QuestPDF la abre de verdad: así una imagen cortada no daña ninguno de los tres archivos.
            QuestPDF.Infrastructure.Image.FromBinaryData(b);
            return new LogotipoDeInforme(b, ancho, alto, esPng);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }
}
