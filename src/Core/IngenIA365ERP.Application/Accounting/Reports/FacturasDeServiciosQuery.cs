using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Core.People.Services;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;
using DocumentStatus = IngenIA365ERP.Domain.Enums.Accounting.DocumentStatus;

namespace IngenIA365ERP.Application.Accounting.Reports;

/// <summary>
/// La vista <c>service-invoices</c> (feature 039, D3): las facturas de servicios emitidas en el rango con su estado, su comprobante, la respuesta de la DIAN
/// al documento soporte y los eventos RADIAN que faltan. Cuentan los filtros de fecha, tercero y sucursal. (nuevo)
/// </summary>
public sealed record ServiceInvoicesReportQuery(FiltrosDeInforme Filtros) : IRequest<Result<TablaExportable>>;

public sealed class ServiceInvoicesReportQueryValidator : AbstractValidator<ServiceInvoicesReportQuery>
{
    public ServiceInvoicesReportQueryValidator() => RuleFor(x => x.Filtros).NotNull();
}

public sealed class ServiceInvoicesReportQueryHandler(IApplicationDbContext db, IUserBranchScope alcance, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit)
    : IRequestHandler<ServiceInvoicesReportQuery, Result<TablaExportable>>
{
    public const string Vista = "service-invoices";

    private static readonly IReadOnlyList<ColumnaExportable> Columnas =
    [
        new("Número"), new("Documento"), new("Estado"), new("Proveedor"), new("Identificación"), new("Emisión", TipoDeColumna.Fecha), new("Vence", TipoDeColumna.Fecha), new("Forma de pago"),
        new("Subtotal", TipoDeColumna.MontoContable), new("Impuestos", TipoDeColumna.MontoContable), new("Total", TipoDeColumna.MontoContable), new("Retenciones", TipoDeColumna.MontoContable), new("Por pagar", TipoDeColumna.MontoContable),
        new("Comprobante"), new("DIAN (documento soporte)"), new("Acuse 030"), new("Recibo 032"), new("Pendiente"), new("Factura", Clave: "_factura"),
    ];

    public async Task<Result<TablaExportable>> Handle(ServiceInvoicesReportQuery request, CancellationToken ct)
    {
        var contexto = await MovimientosContables.PrepararAsync(db, alcance, clock, request.Filtros, ct);
        if (contexto.IsFailure) return Result.Failure<TablaExportable>(contexto.Error);
        var c = contexto.Value;

        var consulta = db.ServiceInvoices.AsNoTracking().Where(f => f.Status != ServiceInvoiceStatus.Discarded && f.IssueDate >= c.Desde && f.IssueDate <= c.Hasta);
        if (c.Alcance.Restringido)
        {
            var sucursales = c.Alcance.Sucursales.ToList();
            consulta = consulta.Where(f => sucursales.Contains(f.BranchId));
        }
        if (c.SucursalId is { } sucursal) consulta = consulta.Where(f => f.BranchId == sucursal);
        if (c.Tercero is { } tercero) consulta = consulta.Where(f => f.SupplierPersonId == tercero.Id);

        var facturas = await consulta.OrderBy(f => f.IssueDate).ThenBy(f => f.Id)
            .Select(f => new { F = f, P = f.Supplier!, Tipo = f.AccountingDocument!.VoucherType!.Code, Numero = f.AccountingDocument.Number, Contable = (DocumentStatus?)f.AccountingDocument.Status }).ToListAsync(ct);
        // Sus documentos electrónicos y eventos se unen a la misma consulta: una lista de miles de identificadores no cabe en los parámetros de SQL Server.
        var electronicos = (await (from f in consulta
                                   join e in db.ElectronicDocuments.AsNoTracking() on f.PublicId equals e.SourceDocumentPublicId
                                   where e.SourceModule == ParametrosDeFacturasDeServicios.Modulo && (e.Kind == ElectronicDocumentKind.SupportDocument || e.Kind == ElectronicDocumentKind.SupportDocumentAdjustmentNote)
                                   select new { f.Id, e.Status }).ToListAsync(ct)).GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First().Status);
        var eventos = (await (from f in consulta
                              join e in db.ServiceInvoiceRadianEvents.AsNoTracking() on f.Id equals e.ServiceInvoiceId
                              select new { f.Id, e.EventCode, e.Status }).ToListAsync(ct)).ToDictionary(e => (e.Id, e.EventCode), e => (SupplierInvoiceEventStatus?)e.Status);

        var filas = new List<FilaExportable>();
        decimal subtotal = 0, impuestos = 0, total = 0, retenciones = 0, porPagar = 0;
        foreach (var x in facturas)
        {
            var f = x.F;
            var dian = electronicos.TryGetValue(f.Id, out var estado) ? estado : (ElectronicDocumentStatus?)null;
            var acuse = eventos.GetValueOrDefault((f.Id, SupplierInvoiceEventCode.Receipt030));
            var recibo = eventos.GetValueOrDefault((f.Id, SupplierInvoiceEventCode.GoodsReceived032));
            // Una nota baja lo facturado; lo anulado se ve y no suma.
            var signo = f.EsNota ? -1m : 1m;
            filas.Add(new FilaExportable(
            [
                f.Number is null ? "(sin número)" : f.NumeroVisible, Clase(f.Kind), Estado(f.Status),
                PersonFactory.NombreVisible(x.P.FirstName, x.P.OtherNames, x.P.LastName, x.P.SecondLastName, x.P.BusinessName), x.P.TaxId, f.IssueDate, f.DueDate, f.IsCredit ? "Crédito" : "Contado",
                signo * f.Subtotal, signo * f.TaxTotal, signo * f.Total, signo * f.WithholdingTotal, signo * f.AmountDue, x.Numero is { } n ? $"{x.Tipo}-{n}" : null,
                Dian(dian), Evento(acuse), Evento(recibo), Pendiente(f.Status, x.Contable, dian, acuse, recibo), f.PublicId,
            ]));
            if (f.Status != ServiceInvoiceStatus.Confirmed) continue;
            subtotal += signo * f.Subtotal; impuestos += signo * f.TaxTotal; total += signo * f.Total; retenciones += signo * f.WithholdingTotal; porPagar += signo * f.AmountDue;
        }

        var notas = (await EncabezadoDeInforme.NotasAsync(db, user, clock, request.Filtros, c.PeriodoTexto, c, ct)).Where(n => n != EncabezadoDeInforme.NotaDeSignos).ToList();
        notas.Add("Por fecha de emisión. Los totales suman sólo lo confirmado; las notas restan.");
        var totales = new FilaExportable(["Total confirmado", null, null, null, null, null, null, null, subtotal, impuestos, total, retenciones, porPagar, null, null, null, null, null, null]);
        if (request.Filtros.EsExportacion) await audit.EmitirExportacionAsync(Vista, new { filtros = request.Filtros }, request.Filtros.FormatoNormalizado, filas.Count, ct);
        return Result.Success(new TablaExportable("Facturas de servicios", c.PeriodoTexto, Columnas, filas, totales, notas));
    }

    /// <summary>Lo que le falta a una factura para quedar completa, en palabras; nulo si nada.</summary>
    private static string? Pendiente(ServiceInvoiceStatus estado, DocumentStatus? contable, ElectronicDocumentStatus? dian, SupplierInvoiceEventStatus? acuse, SupplierInvoiceEventStatus? recibo)
    {
        if (estado == ServiceInvoiceStatus.Draft) return "Confirmar";
        if (estado != ServiceInvoiceStatus.Confirmed) return null;
        var faltan = new List<string>();
        if (contable == DocumentStatus.Draft) faltan.Add("Contabilizar");
        if (dian == ElectronicDocumentStatus.Rejected) faltan.Add("Corregir el rechazo de la DIAN");
        else if (dian is not (null or ElectronicDocumentStatus.Validated or ElectronicDocumentStatus.ValidatedWithNotices or ElectronicDocumentStatus.CancelledWithoutReplacement)) faltan.Add("Respuesta de la DIAN");
        if (Falta(acuse)) faltan.Add("Acuse 030");
        if (Falta(recibo)) faltan.Add("Recibo 032");
        return faltan.Count == 0 ? null : string.Join(", ", faltan);
    }

    private static bool Falta(SupplierInvoiceEventStatus? e) => e is SupplierInvoiceEventStatus.Pending or SupplierInvoiceEventStatus.Rejected;

    private static string Clase(ServiceInvoiceKind clase) => clase switch
    {
        ServiceInvoiceKind.CreditNote => "Nota crédito", ServiceInvoiceKind.SupportDocument => "Documento soporte", ServiceInvoiceKind.SupportAdjustmentNote => "Nota de ajuste", _ => "Factura",
    };

    private static string Estado(ServiceInvoiceStatus estado) => estado switch
    {
        ServiceInvoiceStatus.Draft => "Borrador", ServiceInvoiceStatus.Confirmed => "Confirmada", ServiceInvoiceStatus.Voided => "Anulada", _ => "Descartada",
    };

    private static string? Dian(ElectronicDocumentStatus? estado) => estado switch
    {
        null => null, ElectronicDocumentStatus.Pending => "Por enviar", ElectronicDocumentStatus.Sent => "Enviado, sin respuesta", ElectronicDocumentStatus.Validated => "Validado",
        ElectronicDocumentStatus.ValidatedWithNotices => "Validado con avisos", ElectronicDocumentStatus.Rejected => "Rechazado",
        ElectronicDocumentStatus.CancelledWithoutReplacement => "Anulado tras el rechazo", _ => "En contingencia",
    };

    private static string? Evento(SupplierInvoiceEventStatus? estado) => estado switch
    {
        SupplierInvoiceEventStatus.Pending => "Pendiente", SupplierInvoiceEventStatus.RegisteredExternally => "Registrado por fuera", SupplierInvoiceEventStatus.Emitted => "Emitido",
        SupplierInvoiceEventStatus.Rejected => "Rechazado", _ => null,
    };
}
