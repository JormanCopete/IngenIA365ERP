using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Recaudo;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Services.Tesoreria;

/// <summary>Una cuenta por pagar: «SupplierInvoice» (orden de una factura de Comercial) o «AccountingPayable» (cuenta por pagar contable). (nuevo)</summary>
public sealed record CuentaPorPagarDto(string Source, Guid? PaymentOrderPublicId, string? OrderNumber, Guid? DocumentPublicId, string Document, Guid PersonPublicId, string PersonName,
    DateOnly DueDate, decimal Pending, decimal InOrders, int? OrderStatus);

public sealed record DiaDeCalendarioDto(DateOnly Date, int Orders, decimal Total, IReadOnlyList<string> OrderNumbers);

public sealed record ConversionDeCuentaPorPagarRequest(Guid PersonPublicId, string CrossDocument, decimal Amount, DateOnly? PayDate, string? Concept);

/// <summary>Feature 034: una línea de «Programar pago»: la cuenta por pagar, el valor, la fecha, el concepto y la cuenta propia de salida. (nuevo)</summary>
public sealed record ProgramacionDeCuentaPorPagarRequest(Guid PersonPublicId, string CrossDocument, decimal Amount, DateOnly? PayDate, string? Concept,
    Guid? BankAccountPublicId);

/// <summary>Feature 034: el problema de una línea al programar (posición desde 0, documento, código y mensaje), en <c>data.lines</c> del rechazo. (nuevo)</summary>
public sealed record ProblemaDeProgramacionDto(int Index, string Document, string Code, string Message);

/// <summary>Cliente tipado de las cuentas por pagar de T2 (feature 015, fase 42; api.md §13). (nuevo)</summary>
public sealed class CuentasPorPagarClient(HttpClient http, CentralAuthClient auth)
{
    private const string Base = "/api/treasury/payables";

    public Task<ResultadoDeInventario<IReadOnlyList<CuentaPorPagarDto>>> CuentasAsync(Guid? persona, DateOnly? hasta, CancellationToken ct = default) =>
        EnvioDeRecaudo.EnviarAsync<IReadOnlyList<CuentaPorPagarDto>>(http, auth, HttpMethod.Get, EnvioDeVentas.ConQuery(Base,
            EnvioDeVentas.Query(("person", EnvioDeVentas.Texto(persona)), ("dueUntil", EnvioDeVentas.Texto(hasta)))), null, null, null, ct);

    public Task<ResultadoDeInventario<IReadOnlyList<DiaDeCalendarioDto>>> CalendarioAsync(DateOnly? desde, DateOnly? hasta, CancellationToken ct = default) =>
        EnvioDeRecaudo.EnviarAsync<IReadOnlyList<DiaDeCalendarioDto>>(http, auth, HttpMethod.Get, EnvioDeVentas.ConQuery($"{Base}/calendar",
            EnvioDeVentas.Query(("from", EnvioDeVentas.Texto(desde)), ("to", EnvioDeVentas.Texto(hasta)))), null, null, null, ct);

    /// <summary>Feature 034: programa varias cuentas por pagar de una vez, todo o nada (<c>Treasury.Payable.BulkInvalid</c> trae los problemas por línea).</summary>
    public Task<ResultadoDeInventario<IReadOnlyList<CuentaPorPagarDto>>> ProgramarAsync(IReadOnlyList<ProgramacionDeCuentaPorPagarRequest> lineas, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        EnvioDeRecaudo.EnviarAsync<IReadOnlyList<CuentaPorPagarDto>>(http, auth, HttpMethod.Post, $"{Base}/orders/bulk", new { items = lineas }, clave, null, ct);

    public Task<ResultadoDeInventario<CuentaPorPagarDto>> ConvertirAsync(ConversionDeCuentaPorPagarRequest r, ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnvioDeRecaudo.EnviarAsync<CuentaPorPagarDto>(http, auth, HttpMethod.Post, $"{Base}/orders", r, clave, null, ct);
}
