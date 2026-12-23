using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Nomina;

/// <summary>Feature 010 (US6): la nómina electrónica (contracts/api.md §8.0).</summary>
public sealed partial class NominaClient
{
    private const string RutaNominaElectronica = "/api/payroll/electronic-payroll";

    public Task<InvitationApiResult<MesDeNominaElectronicaDto>> MesDeNominaElectronicaAsync(int anio, int mes, CancellationToken ct = default) =>
        EnviarAsync<MesDeNominaElectronicaDto>(HttpMethod.Get, $"{RutaNominaElectronica}/{anio}/{mes}", null, ct);

    public Task<InvitationApiResult<GeneradoDeNominaElectronicaDto>> GenerarNominaElectronicaAsync(int anio, int mes, Guid? empleado = null, CancellationToken ct = default) =>
        EnviarAsync<GeneradoDeNominaElectronicaDto>(HttpMethod.Post, $"{RutaNominaElectronica}/{anio}/{mes}/generate",
            new { employeePublicIds = empleado is { } e ? new[] { e } : null }, ct);

    public Task<InvitationApiResult<DocumentoDeNominaElectronicaDto>> DocumentoDeNominaElectronicaAsync(Guid documento, CancellationToken ct = default) =>
        EnviarAsync<DocumentoDeNominaElectronicaDto>(HttpMethod.Get, $"{RutaNominaElectronica}/documents/{documento}", null, ct);

    public Task<InvitationApiResult<EnColaDeNominaElectronicaDto>> TransmitirNominaElectronicaAsync(IReadOnlyList<Guid> documentos, CancellationToken ct = default) =>
        EnviarAsync<EnColaDeNominaElectronicaDto>(HttpMethod.Post, $"{RutaNominaElectronica}/documents/transmit", new { documentPublicIds = documentos }, ct);

    public Task<InvitationApiResult<object>> ReintentarNominaElectronicaAsync(Guid documento, CancellationToken ct = default) =>
        EnviarAsync<object>(HttpMethod.Post, $"{RutaNominaElectronica}/documents/{documento}/retry", null, ct);

    public Task<InvitationApiResult<NotaDeNominaElectronicaDto>> AjustarNominaElectronicaAsync(Guid documento, CancellationToken ct = default) =>
        EnviarAsync<NotaDeNominaElectronicaDto>(HttpMethod.Post, $"{RutaNominaElectronica}/documents/{documento}/adjust", null, ct);

    public async Task<InvitationApiResult<Adjuntos.EnlaceDeDescargaDto>> EnlaceDeNominaElectronicaAsync(Guid documento, ArchivoDeNominaElectronica archivo, CancellationToken ct = default)
    {
        var r = await EnviarAsync<Adjuntos.EnlaceDeDescargaDto>(HttpMethod.Post, $"{RutaNominaElectronica}/documents/{documento}/files/{archivo}/download-link", null, ct);
        return r.IsSuccess && r.Value is { Url: { } url } enlace
            ? InvitationApiResult<Adjuntos.EnlaceDeDescargaDto>.Success(enlace with { Url = Adjuntos.EnlacesFirmados.Absoluta(http, url) })
            : r;
    }

    public Task<InvitationApiResult<HabilitacionDeNominaElectronicaDto>> HabilitacionDeNominaElectronicaAsync(CancellationToken ct = default) =>
        EnviarAsync<HabilitacionDeNominaElectronicaDto>(HttpMethod.Get, $"{RutaNominaElectronica}/settings", null, ct);

    public Task<InvitationApiResult<HabilitacionDeNominaElectronicaDto>> GuardarHabilitacionDeNominaElectronicaAsync(GuardarHabilitacionRequest request, CancellationToken ct = default) =>
        EnviarAsync<HabilitacionDeNominaElectronicaDto>(HttpMethod.Put, $"{RutaNominaElectronica}/settings", request, ct);

    public Task<InvitationApiResult<HabilitacionDeNominaElectronicaDto>> EncenderNominaElectronicaAsync(bool encendida, CancellationToken ct = default) =>
        EnviarAsync<HabilitacionDeNominaElectronicaDto>(HttpMethod.Put, $"{RutaNominaElectronica}/settings/enabled", new { enabled = encendida }, ct);

    public Task<InvitationApiResult<RevisionDelServicioDto>> RevisarServicioDeNominaElectronicaAsync(CancellationToken ct = default) =>
        EnviarAsync<RevisionDelServicioDto>(HttpMethod.Post, $"{RutaNominaElectronica}/settings/check", null, ct);
}
