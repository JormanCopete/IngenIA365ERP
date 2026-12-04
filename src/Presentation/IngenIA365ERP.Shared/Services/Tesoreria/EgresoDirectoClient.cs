using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Recaudo;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Tesoreria;

// Feature 034 (D-03): lo que el egreso directo recibe y devuelve. Espejo de Application/Egresos/EgresoDirecto; los enums viajan como número. (nuevo)

public sealed record LineaDeGastoDelEgresoRequest(string AccountCode, Guid? CostCenterPublicId, decimal Amount, string? Detail);

public sealed record LineaDeRetencionDelEgresoRequest(string AccountCode, decimal Base, decimal Amount);

/// <summary><c>Form</c>: 1 archivo plano, 2 portal del banco, 3 cheque.</summary>
public sealed record EgresoDirectoRequest(Guid BeneficiaryPersonPublicId, DateOnly Date, string Concept, Guid BankAccountPublicId, int Form, string VoucherTypeCode,
    string PayableAccountCode, IReadOnlyList<LineaDeGastoDelEgresoRequest> Expenses, IReadOnlyList<LineaDeRetencionDelEgresoRequest>? Withholdings,
    string? UploadedAtBankBy, string? AuthorizedAtBankBy);

/// <summary>Un problema de la revisión: el campo, la línea (desde 1) si es de una línea, el código y el mensaje; <c>Blocking</c> impide registrar.</summary>
public sealed record ProblemaDelEgresoDto(string Field, int? Line, string Code, string Message, bool Blocking = true);

public sealed record RevisionDelEgresoDto(decimal Gross, decimal Withheld, decimal Net, string? Destination, bool WillApprove, bool WillSend,
    IReadOnlyList<string> Steps, IReadOnlyList<ProblemaDelEgresoDto> Problems)
{
    public bool CanRegister => Problems.All(p => !p.Blocking);
}

public sealed record EgresoDirectoDto(string Voucher, Guid OrderPublicId, string OrderNumber, Guid BatchPublicId, string BatchNumber, int BatchStatus, string Stage,
    string NextStep, string? Pending);

public sealed record TipoDeComprobanteDelEgresoDto(string Code, string Name);

/// <summary>Una cuenta sugerida: por pagar, o de retención con su tarifa vigente (fracción: 0,025 = 2,5 %) y su clase.</summary>
public sealed record CuentaSugeridaDelEgresoDto(string Code, string Name, decimal? Rate = null, string? Kind = null);

public sealed record ConfiguracionDelEgresoDto(IReadOnlyList<TipoDeComprobanteDelEgresoDto> VoucherTypes, IReadOnlyList<CuentaSugeridaDelEgresoDto> PayableAccounts,
    IReadOnlyList<CuentaSugeridaDelEgresoDto> WithholdingAccounts, bool OnePersonDoesAll, IReadOnlyList<string> MissingPermissions);

/// <summary>
/// Cliente tipado del egreso directo (feature 034, D-03; <c>/api/treasury/direct-payments</c>): la configuración de la pantalla, la revisión previa —que no graba
/// nada— y el registro, que causa, contabiliza, programa la orden y arma el lote en una sola operación del servidor (todo o nada). (nuevo)
/// </summary>
public sealed class EgresoDirectoClient(HttpClient http, CentralAuthClient auth)
{
    private const string Base = "/api/treasury/direct-payments";

    public Task<ResultadoDeInventario<ConfiguracionDelEgresoDto>> ConfiguracionAsync(CancellationToken ct = default) =>
        EnvioDeRecaudo.EnviarAsync<ConfiguracionDelEgresoDto>(http, auth, HttpMethod.Get, $"{Base}/setup", null, null, null, ct);

    public Task<ResultadoDeInventario<RevisionDelEgresoDto>> RevisarAsync(EgresoDirectoRequest egreso, CancellationToken ct = default) =>
        EnvioDeRecaudo.EnviarAsync<RevisionDelEgresoDto>(http, auth, HttpMethod.Post, $"{Base}/review", egreso, null, null, ct);

    public Task<ResultadoDeInventario<EgresoDirectoDto>> RegistrarAsync(EgresoDirectoRequest egreso, ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnvioDeRecaudo.EnviarAsync<EgresoDirectoDto>(http, auth, HttpMethod.Post, Base, egreso, clave, null, ct);
}
