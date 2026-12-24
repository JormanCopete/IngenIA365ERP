using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Reportes;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>Seguimiento del presupuesto (feature 042, P3 y P4) sobre <c>/api/accounting/budgets</c>. (nuevo)</summary>
public sealed partial class ContabilidadClient
{
    public Task<InvitationApiResult<IReadOnlyList<InformeDePresupuestoDto>>> InformesDePresupuestoAsync(CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<InformeDePresupuestoDto>>(HttpMethod.Get, $"{BasePresupuesto}/reports", null, ct);
    public Task<InvitationApiResult<TablaReporteDto>> InformeDePresupuestoAsync(string vista, string query, CancellationToken ct = default) =>
        EnviarAsync<TablaReporteDto>(HttpMethod.Get, $"{BasePresupuesto}/reports/{vista}?{query}", null, ct);
    public Task<InvitationApiResult<ArchivoDescargado>> DescargarInformeDePresupuestoAsync(string vista, string query, string formato, CancellationToken ct = default) =>
        DescargarAsync($"{BasePresupuesto}/reports/{vista}?{FiltrosDeInformeModelo.Unir(query, $"format={formato}")}", ct);

    public Task<InvitationApiResult<IReadOnlyList<VistaDelPresupuestoDto>>> VistasGuardadasAsync(string informe, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<VistaDelPresupuestoDto>>(HttpMethod.Get, $"{BasePresupuesto}/views?report={Uri.EscapeDataString(informe)}", null, ct);
    public Task<InvitationApiResult<VistaDelPresupuestoDto>> GuardarVistaAsync(string informe, string nombre, string ajustes, bool compartir, CancellationToken ct = default) =>
        EnviarAsync<VistaDelPresupuestoDto>(HttpMethod.Post, $"{BasePresupuesto}/views", new { ReportKey = informe, Name = nombre, Settings = ajustes, Share = compartir }, ct);
    public Task<InvitationApiResult<EmptyResponse>> QuitarVistaAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Delete, $"{BasePresupuesto}/views/{id}", null, ct);

    public Task<InvitationApiResult<IReadOnlyList<ExplicacionDto>>> ExplicacionesAsync(int anio, Guid cuenta, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<ExplicacionDto>>(HttpMethod.Get, $"{BasePresupuesto}/notes?year={anio}&account={cuenta}", null, ct);
    public Task<InvitationApiResult<Guid>> ExplicarAsync(int anio, int mes, Guid cuenta, Guid? sucursal, Guid? centro, string texto, CancellationToken ct = default) =>
        EnviarAsync<Guid>(HttpMethod.Post, $"{BasePresupuesto}/notes", new { Year = anio, Month = mes, AccountPublicId = cuenta, BranchPublicId = sucursal, CostCenterPublicId = centro, Text = texto }, ct);
    public Task<InvitationApiResult<EmptyResponse>> QuitarExplicacionAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Delete, $"{BasePresupuesto}/notes/{id}", null, ct);

    public Task<InvitationApiResult<PresupuestoDto>> EnviarPresupuestoAsync(int anio, string revision, CancellationToken ct = default) =>
        EnviarAsync<PresupuestoDto>(HttpMethod.Post, $"{BasePresupuesto}/{anio}/submit", new { Revision = revision }, ct);
    public Task<InvitationApiResult<PresupuestoDto>> DevolverPresupuestoAsync(int anio, string motivo, CancellationToken ct = default) =>
        EnviarAsync<PresupuestoDto>(HttpMethod.Post, $"{BasePresupuesto}/{anio}/return", new { Reason = motivo }, ct);

    public Task<InvitationApiResult<ConfiguracionDelPresupuestoDto>> ConfiguracionDelPresupuestoAsync(CancellationToken ct = default) =>
        EnviarAsync<ConfiguracionDelPresupuestoDto>(HttpMethod.Get, $"{BasePresupuesto}/settings", null, ct);
    public Task<InvitationApiResult<IReadOnlyList<ResponsableDto>>> ResponsablesAsync(CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<ResponsableDto>>(HttpMethod.Get, $"{BasePresupuesto}/owners", null, ct);
    public Task<InvitationApiResult<Guid>> AgregarResponsableAsync(string correo, string? cuentas, Guid? sucursal, Guid? centro, CancellationToken ct = default) =>
        EnviarAsync<Guid>(HttpMethod.Post, $"{BasePresupuesto}/owners", new { UserEmail = correo, AccountPrefix = cuentas, BranchPublicId = sucursal, CostCenterPublicId = centro }, ct);
    public Task<InvitationApiResult<EmptyResponse>> QuitarResponsableAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Delete, $"{BasePresupuesto}/owners/{id}", null, ct);
}
