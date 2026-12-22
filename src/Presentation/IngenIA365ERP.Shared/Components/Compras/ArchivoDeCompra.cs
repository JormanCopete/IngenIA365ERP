using IngenIA365ERP.Shared.Services;
using Microsoft.AspNetCore.Components.Forms;

namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>El XML o ZIP del proveedor que se lee en el servidor y se descarta (feature 039). (nuevo)</summary>
internal static class ArchivoDeCompra
{
    private const long Maximo = 10 * 1024 * 1024;

    /// <summary>El contenido del archivo elegido; nulo, y avisado, si no se pudo leer.</summary>
    public static async Task<byte[]?> LeerAsync(InputFileChangeEventArgs e, INotificationService notification)
    {
        using var memoria = new MemoryStream();
        try
        {
            await e.File.OpenReadStream(maxAllowedSize: Maximo).CopyToAsync(memoria);
        }
        catch (IOException ex)
        {
            await notification.ErrorAsync($"No se pudo leer el archivo: {ex.Message}");
            return null;
        }
        return memoria.ToArray();
    }
}
