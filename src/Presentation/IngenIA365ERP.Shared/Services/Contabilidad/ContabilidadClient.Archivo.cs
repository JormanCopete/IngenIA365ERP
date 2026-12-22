using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// Cargar un comprobante desde un archivo (feature 038): la guía. La plantilla, la revisión y la carga van por <c>InventarioClient</c>, que es el cliente
/// común de las importaciones, con <see cref="RutaDelArchivoDeComprobante"/>.
/// </summary>
public sealed partial class ContabilidadClient
{
    public const string RutaDelArchivoDeComprobante = Base + "/documents/plano";

    public Task<InvitationApiResult<GuiaDePlantillaDto>> GuiaDelArchivoDeComprobanteAsync(CancellationToken ct = default) =>
        EnviarAsync<GuiaDePlantillaDto>(HttpMethod.Get, $"{RutaDelArchivoDeComprobante}/guide", null, ct);

    public Task<InvitationApiResult<ArchivoDescargado>> GuiaDelArchivoDeComprobanteEnPdfAsync(CancellationToken ct = default) =>
        EnvioDeVentas.DescargarAsync(http, auth, $"{RutaDelArchivoDeComprobante}/guide.pdf", "guia-comprobante-contable.pdf", ct);
}

/// <summary>Una línea del archivo como la devuelve la revisión (<c>extra.lines</c>). <c>Status</c>: <c>Ok</c>, <c>Warning</c> o <c>Error</c>.</summary>
public sealed record LineaDeArchivoDto(int Row, string Account, string? AccountName, string? ThirdParty, decimal? Debit, decimal? Credit, string? Detail, string Status);
