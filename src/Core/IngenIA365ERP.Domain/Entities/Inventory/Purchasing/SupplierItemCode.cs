using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using IngenIA365ERP.Domain.Common;

namespace IngenIA365ERP.Domain.Entities.Inventory.Purchasing;

/// <summary>
/// La equivalencia entre el código con que un proveedor factura un artículo y el producto de la cooperativa
/// (<c>INV_SupplierItemCodes</c>; compra directa desde el XML, decisión del dueño del 2026-11-14). La compra directa la recuerda cuando
/// la persona elige el producto de una línea del XML con «Recordar para este proveedor», y el prellenado del XML la usa antes que el
/// código de barras, la referencia o el código interno. Una sola viva por proveedor y código; <see cref="ProductUnitId"/> nulo es la
/// unidad base. (nuevo)
/// </summary>
public class SupplierItemCode : AuditableEntity
{
    public const int LargoDelCodigo = 60;

    public int SupplierPersonId { get; set; }

    /// <summary>El código del proveedor normalizado (<see cref="Normalizar"/>).</summary>
    public string ItemCode { get; set; } = string.Empty;

    public int ProductId { get; set; }

    /// <summary>El empaque en que factura el proveedor; nulo = la unidad base del producto.</summary>
    public int? ProductUnitId { get; set; }

    /// <summary>Sin espacios a los lados y en mayúsculas: «abc-1 » y «ABC-1» son el mismo código.</summary>
    public static string Normalizar(string? codigo) => (codigo ?? string.Empty).Trim().ToUpperInvariant();

    /// <summary>
    /// 2026-12-11 (decisión del dueño): el prefijo de una equivalencia recordada por la descripción del XML, para el proveedor que no manda el
    /// código del artículo. No choca con un código real: ninguno trae «·».
    /// </summary>
    public const string PrefijoDeDescripcion = "DESC·";

    /// <summary>
    /// La clave de una descripción del XML: sin tildes, en mayúsculas y con un solo espacio entre palabras (lo demás que no es letra ni dígito
    /// cuenta como espacio), con <see cref="PrefijoDeDescripcion"/>. Si no cabe en <see cref="LargoDelCodigo"/>, el comienzo y una huella de la
    /// descripción entera (SHA-256, 16 cifras). Nula si la descripción no tiene letras ni dígitos.
    /// </summary>
    public static string? ClaveDeDescripcion(string? descripcion)
    {
        if (string.IsNullOrWhiteSpace(descripcion)) return null;
        var sinTildes = descripcion.Normalize(NormalizationForm.FormD);
        var texto = new StringBuilder(sinTildes.Length);
        foreach (var c in sinTildes)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            texto.Append(char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : ' ');
        }
        var normal = string.Join(' ', texto.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (normal.Length == 0) return null;
        var cabe = LargoDelCodigo - PrefijoDeDescripcion.Length;
        if (normal.Length <= cabe) return PrefijoDeDescripcion + normal;
        var huella = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normal)))[..16];
        return PrefijoDeDescripcion + normal[..(cabe - huella.Length - 1)].TrimEnd() + "#" + huella;
    }

    /// <summary>La clave con que se recuerda una línea del XML: su código del proveedor y, sin él, su descripción (nula si no hay ninguno).</summary>
    public static string? ClaveDeLinea(string? codigo, string? descripcion) =>
        Normalizar(codigo) is { Length: > 0 } normal ? normal : ClaveDeDescripcion(descripcion);
}
