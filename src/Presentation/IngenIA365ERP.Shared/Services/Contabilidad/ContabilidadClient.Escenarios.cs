using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>Proyección del presupuesto (feature 042, P2): escenarios, supuestos publicados e histórico, bajo <c>/api/accounting/budgets</c>.</summary>
public sealed partial class ContabilidadClient
{
    private const string BaseEscenarios = BasePresupuesto + "/scenarios";

    /// <summary>Las importaciones van por <c>InventarioClient</c> con esta ruta, como las demás.</summary>
    public const string RutaDelHistorico = BasePresupuesto + "/history/plano";

    public Task<InvitationApiResult<EscenariosDelAnioDto>> ListarEscenariosAsync(int year, CancellationToken ct = default) =>
        EnviarAsync<EscenariosDelAnioDto>(HttpMethod.Get, $"{BaseEscenarios}?year={year}", null, ct);

    public Task<InvitationApiResult<EscenarioDto>> ObtenerEscenarioAsync(Guid id, CancellationToken ct = default) => EnviarAsync<EscenarioDto>(HttpMethod.Get, $"{BaseEscenarios}/{id}", null, ct);

    public Task<InvitationApiResult<EscenarioDto>> CrearEscenarioAsync(CrearEscenarioRequest request, CancellationToken ct = default) =>
        EnviarAsync<EscenarioDto>(HttpMethod.Post, BaseEscenarios, request, ct);

    public Task<InvitationApiResult<EscenarioDto>> ConfigurarEscenarioAsync(Guid id, ConfigurarEscenarioRequest request, CancellationToken ct = default) =>
        EnviarAsync<EscenarioDto>(HttpMethod.Put, $"{BaseEscenarios}/{id}", request, ct);

    public Task<InvitationApiResult<EscenarioDto>> CalcularEscenarioAsync(Guid id, CalcularEscenarioRequest request, CancellationToken ct = default) =>
        EnviarAsync<EscenarioDto>(HttpMethod.Post, $"{BaseEscenarios}/{id}/calculate", request, ct);

    public Task<InvitationApiResult<EscenarioDto>> AjustarEscenarioAsync(Guid id, AjustarEscenarioRequest request, CancellationToken ct = default) =>
        EnviarAsync<EscenarioDto>(HttpMethod.Patch, $"{BaseEscenarios}/{id}/lines", request, ct);

    public Task<InvitationApiResult<PresupuestoDto>> ConvertirEscenarioAsync(Guid id, ConvertirEscenarioRequest request, CancellationToken ct = default) =>
        EnviarAsync<PresupuestoDto>(HttpMethod.Post, $"{BaseEscenarios}/{id}/convert", request, ct);

    public Task<InvitationApiResult<EmptyResponse>> GuardarReglasComoPlantillaAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Post, $"{BaseEscenarios}/{id}/save-rules", null, ct);

    public Task<InvitationApiResult<EmptyResponse>> EliminarEscenarioAsync(Guid id, string revision, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Delete, $"{BaseEscenarios}/{id}?revision={Uri.EscapeDataString(revision)}", null, ct);

    public Task<InvitationApiResult<IReadOnlyList<SupuestoPublicadoDto>>> SupuestosPublicadosAsync(int year, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<SupuestoPublicadoDto>>(HttpMethod.Get, $"{BasePresupuesto}/assumptions?year={year}", null, ct);

    public Task<InvitationApiResult<IReadOnlyList<AnioDeHistoriaDto>>> HistoriaParaPresupuestoAsync(CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<AnioDeHistoriaDto>>(HttpMethod.Get, $"{BasePresupuesto}/history", null, ct);

    public Task<InvitationApiResult<EmptyResponse>> EliminarHistoricoAsync(int year, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Delete, $"{BasePresupuesto}/history/{year}", null, ct);

    public Task<InvitationApiResult<ArchivoDescargado>> PlantillaDelHistoricoAsync(CancellationToken ct = default) =>
        EnvioDeVentas.DescargarAsync(http, auth, $"{RutaDelHistorico}/template.xlsx", "plantilla-historico-presupuesto.xlsx", ct);
}
