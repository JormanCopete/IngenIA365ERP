using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Recaudo;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Tesoreria;

// Feature 034 (2026-12-04): lo que «Pagar lo causado» recibe y devuelve. Espejo de Application/Egresos/PagoDeLoCausado; los enums viajan como número. (nuevo)

/// <summary>Una cuenta por pagar que se paga: su origen («AccountingPayable» o «SupplierInvoice»), el documento, la orden si ya existe y el valor.</summary>
public sealed record LineaDeLoCausadoRequest(string Source, string Document, Guid? PaymentOrderPublicId, decimal Amount);

/// <summary><c>Mode</c>: 1 ya pagado (PSE, débito o portal), 2 portal del banco, 3 archivo del banco, 4 cheque.</summary>
public sealed record PagoDeLoCausadoRequest(Guid BeneficiaryPersonPublicId, DateOnly Date, string? Concept, Guid BankAccountPublicId, int Mode,
    IReadOnlyList<LineaDeLoCausadoRequest> Items, string? UploadedAtBankBy, string? AuthorizedAtBankBy);

public sealed record RevisionDePagoDeLoCausadoDto(decimal Total, string? Destination, bool WillApprove, bool WillSend, IReadOnlyList<string> Steps,
    IReadOnlyList<ProblemaDelEgresoDto> Problems)
{
    public bool CanRegister => Problems.All(p => !p.Blocking);
}

public sealed record OrdenDelPagoDeLoCausadoDto(Guid PublicId, string Number, string Document, decimal Amount);

public sealed record PagoDeLoCausadoDto(IReadOnlyList<OrdenDelPagoDeLoCausadoDto> Orders, Guid BatchPublicId, string BatchNumber, int BatchStatus, string Stage,
    string NextStep, string? Pending, bool AwaitsProof);

public sealed record ConfiguracionDePagoDeLoCausadoDto(bool OnePersonDoesAll, IReadOnlyList<string> MissingPermissions, IReadOnlyList<string> MissingToFinish);

/// <summary>
/// Cliente tipado de «Pagar lo causado» (feature 034; <c>/api/treasury/pay-accrued</c>): la configuración, la revisión previa —que no graba nada— y el registro,
/// que crea las órdenes y el lote en una sola operación del servidor (todo o nada). (nuevo)
/// </summary>
public sealed class PagoDeLoCausadoClient(HttpClient http, CentralAuthClient auth)
{
    private const string Base = "/api/treasury/pay-accrued";

    public Task<ResultadoDeInventario<ConfiguracionDePagoDeLoCausadoDto>> ConfiguracionAsync(CancellationToken ct = default) =>
        EnvioDeRecaudo.EnviarAsync<ConfiguracionDePagoDeLoCausadoDto>(http, auth, HttpMethod.Get, $"{Base}/setup", null, null, null, ct);

    public Task<ResultadoDeInventario<RevisionDePagoDeLoCausadoDto>> RevisarAsync(PagoDeLoCausadoRequest pago, CancellationToken ct = default) =>
        EnvioDeRecaudo.EnviarAsync<RevisionDePagoDeLoCausadoDto>(http, auth, HttpMethod.Post, $"{Base}/review", pago, null, null, ct);

    public Task<ResultadoDeInventario<PagoDeLoCausadoDto>> RegistrarAsync(PagoDeLoCausadoRequest pago, ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnvioDeRecaudo.EnviarAsync<PagoDeLoCausadoDto>(http, auth, HttpMethod.Post, Base, pago, clave, null, ct);
}
