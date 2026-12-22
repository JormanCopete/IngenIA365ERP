using FluentValidation;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.ElectronicInvoicing.Catalogs;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

// ----------------------------------------------------------------------------------------------------- lista --

/// <summary>Las facturas de servicios con sus filtros (feature 039, D1); sin estado, todas menos las descartadas. La lista y el Excel salen del mismo filtro. (nuevo)</summary>
public sealed record ListServiceInvoicesQuery(string? Text = null, Guid? Supplier = null, ServiceInvoiceStatus? Status = null, ServiceInvoiceKind? Kind = null, DateOnly? From = null,
    DateOnly? To = null, bool OnlyUnposted = false, int Page = 1, int PageSize = 50) : IRequest<Result<PagedList<ServiceInvoiceRowDto>>>;

public sealed class ListServiceInvoicesQueryValidator : AbstractValidator<ListServiceInvoicesQuery>
{
    public ListServiceInvoicesQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 5000);
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.From <= x.To).WithMessage("«Desde» no puede ser posterior a «hasta».");
    }
}

public sealed class ListServiceInvoicesQueryHandler(IApplicationDbContext db, IUserBranchScope scope) : IRequestHandler<ListServiceInvoicesQuery, Result<PagedList<ServiceInvoiceRowDto>>>
{
    public async Task<Result<PagedList<ServiceInvoiceRowDto>>> Handle(ListServiceInvoicesQuery q, CancellationToken ct)
    {
        var consulta = EnAlcance(db.ServiceInvoices.AsNoTracking(), await scope.ObtenerAsync(ct));
        consulta = q.Status is { } estado ? consulta.Where(f => f.Status == estado) : consulta.Where(f => f.Status != ServiceInvoiceStatus.Discarded);
        if (q.Kind is { } clase) consulta = consulta.Where(f => f.Kind == clase);
        if (q.From is { } desde) consulta = consulta.Where(f => f.IssueDate >= desde);
        if (q.To is { } hasta) consulta = consulta.Where(f => f.IssueDate <= hasta);
        if (q.Supplier is { } proveedor) consulta = consulta.Where(f => f.Supplier!.PublicId == proveedor);
        if (q.OnlyUnposted) consulta = consulta.Where(f => f.Status == ServiceInvoiceStatus.Confirmed && f.AccountingDocument!.Status == DocumentStatus.Draft);
        if (!string.IsNullOrWhiteSpace(q.Text))
        {
            var texto = q.Text.Trim();
            var numero = ServiceInvoice.NormalizarNumero(texto);
            var persona = Person.TextoDeBusqueda(texto, null, null, null, null, null, null);
            consulta = consulta.Where(f => (f.Prefix + f.Number).Contains(numero) || f.Supplier!.TaxId.StartsWith(texto) || f.Supplier.SearchText.Contains(persona)
                                           || f.Description.Contains(texto));
        }
        var total = await consulta.CountAsync(ct);
        var filas = await consulta.OrderByDescending(f => f.IssueDate).ThenByDescending(f => f.Id).Skip((q.Page - 1) * q.PageSize).Take(q.PageSize)
            .Select(f => new { F = f, P = f.Supplier!, Tipo = f.AccountingDocument!.VoucherType!.Code, Numero = f.AccountingDocument.Number, Contable = (DocumentStatus?)f.AccountingDocument.Status })
            .ToListAsync(ct);
        var documentos = filas.Where(x => x.F.EsSoporte).Select(x => x.F.PublicId).ToList();
        var electronicos = await EstadosAsync(db, documentos, ct);
        return Result.Success(new PagedList<ServiceInvoiceRowDto>(filas.Select(x => new ServiceInvoiceRowDto(x.F.PublicId, x.F.Kind.ToString(), x.F.Status.ToString(), x.F.NumeroVisible,
            x.P.PublicId, x.P.TaxId, ConstructorDeFactura.NombreDe(x.P), x.F.IssueDate, x.F.DueDate, x.F.IsCredit, x.F.Total, x.F.WithholdingTotal, x.F.AmountDue,
            x.Numero is { } n ? $"{x.Tipo}-{n}" : null, x.Contable is DocumentStatus.Posted or DocumentStatus.Reversed, x.F.Description)
            { ElectronicStatus = electronicos.GetValueOrDefault(x.F.PublicId) }).ToList(), total, q.Page, q.PageSize));
    }

    /// <summary>Sólo las facturas de las sucursales que la persona puede ver, como en Comprobantes (FR-035).</summary>
    internal static IQueryable<ServiceInvoice> EnAlcance(IQueryable<ServiceInvoice> facturas, AlcanceDeSucursales alcance)
    {
        if (!alcance.Restringido) return facturas;
        var sucursales = alcance.Sucursales.ToList();
        return facturas.Where(f => sucursales.Contains(f.BranchId));
    }

    /// <summary>El estado del documento electrónico de cada documento soporte o nota de ajuste.</summary>
    internal static async Task<Dictionary<Guid, string>> EstadosAsync(IApplicationDbContext db, List<Guid> documentos, CancellationToken ct) => documentos.Count == 0 ? []
        : (await db.ElectronicDocuments.AsNoTracking().Where(e => e.SourceModule == ParametrosDeFacturasDeServicios.Modulo && documentos.Contains(e.SourceDocumentPublicId)
                && (e.Kind == ElectronicDocumentKind.SupportDocument || e.Kind == ElectronicDocumentKind.SupportDocumentAdjustmentNote))
            .Select(e => new { e.SourceDocumentPublicId, e.Status }).ToListAsync(ct)).GroupBy(e => e.SourceDocumentPublicId).ToDictionary(g => g.Key, g => g.First().Status.ToString());
}

// --------------------------------------------------------------------------------------------------- detalle --

public sealed record GetServiceInvoiceQuery(Guid PublicId) : IRequest<Result<ServiceInvoiceDetailDto>>;

public sealed class GetServiceInvoiceQueryValidator : AbstractValidator<GetServiceInvoiceQuery>
{
    public GetServiceInvoiceQueryValidator() => RuleFor(x => x.PublicId).NotEmpty();
}

public sealed class GetServiceInvoiceQueryHandler(IApplicationDbContext db, SaldoDeLaFactura saldo, IUserBranchScope scope) : IRequestHandler<GetServiceInvoiceQuery, Result<ServiceInvoiceDetailDto>>
{
    public async Task<Result<ServiceInvoiceDetailDto>> Handle(GetServiceInvoiceQuery request, CancellationToken ct)
    {
        var f = await ListServiceInvoicesQueryHandler.EnAlcance(db.ServiceInvoices.AsNoTracking(), await scope.ObtenerAsync(ct)).Include(x => x.Supplier).Include(x => x.Branch).Include(x => x.AccountingDocument!.VoucherType).Include(x => x.CorrectsInvoice)
            .Include(x => x.Lines).ThenInclude(l => l.Account).Include(x => x.Lines).ThenInclude(l => l.CostCenter).Include(x => x.Taxes).ThenInclude(t => t.Account)
            .FirstOrDefaultAsync(x => x.PublicId == request.PublicId, ct);
        if (f is null) return Result.Failure<ServiceInvoiceDetailDto>(ErroresDeFacturaDeServicios.NotFound);

        var deCabecera = new[] { f.DiscountAccountId, f.ChargeAccountId, f.PrepaidAccountId }.Where(i => i is not null).Select(i => i!.Value).ToList();
        var cuentas = deCabecera.Count == 0 ? [] : await db.ChartOfAccounts.AsNoTracking().Where(c => deCabecera.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        ServiceInvoiceAccountDto? DeCabecera(int? id) => id is { } i ? Cuenta(cuentas.GetValueOrDefault(i)) : null;
        var idsDeConcepto = f.Lines.Where(l => l.WithholdingConceptId is not null).Select(l => l.WithholdingConceptId!.Value).Distinct().ToList();
        var conceptos = idsDeConcepto.Count == 0 ? [] : await db.WithholdingConcepts.AsNoTracking().IgnoreQueryFilters().Where(c => idsDeConcepto.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.PublicId, ct);
        var notas = await db.ServiceInvoices.AsNoTracking().Where(n => n.CorrectsInvoiceId == f.Id && n.Status != ServiceInvoiceStatus.Discarded).OrderBy(n => n.Id).ToListAsync(ct);

        var vivas = f.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList();
        var impuestos = f.Taxes.Where(t => !t.IsDeleted).OrderBy(t => t.Id).ToList();
        return Result.Success(new ServiceInvoiceDetailDto
        {
            PublicId = f.PublicId, Kind = f.Kind.ToString(), Status = f.Status.ToString(), Source = f.Source.ToString(),
            SupplierPublicId = f.Supplier!.PublicId, SupplierTaxId = f.Supplier.TaxId, SupplierName = ConstructorDeFactura.NombreDe(f.Supplier),
            Prefix = f.Prefix, Number = f.Number, DisplayNumber = f.NumeroVisible, Cufe = f.Cufe, IssueDate = f.IssueDate, PostingDate = f.PostingDate, DueDate = f.DueDate,
            IsCredit = f.IsCredit, SupplierIsSelfWithholder = f.SupplierIsSelfWithholder, BranchPublicId = f.Branch?.PublicId, BranchName = f.Branch?.Name,
            MunicipalityDaneCode = f.MunicipalityDaneCode, Description = f.Description, GroupEntryLines = f.GroupEntryLines,
            Subtotal = f.Subtotal, TaxTotal = f.TaxTotal, HeaderDiscount = f.HeaderDiscount, HeaderCharge = f.HeaderCharge, Prepaid = f.Prepaid, DeclaredTotal = f.DeclaredTotal,
            Total = f.Total, RoundingDifference = f.RoundingDifference, WithholdingTotal = f.WithholdingTotal, AmountDue = f.AmountDue, Pending = await saldo.PendienteAsync(f, ct),
            DiscountAccount = DeCabecera(f.DiscountAccountId), ChargeAccount = DeCabecera(f.ChargeAccountId), PrepaidAccount = DeCabecera(f.PrepaidAccountId),
            RegisteredBy = f.RegisteredBy, ConfirmedBy = f.ConfirmedBy, ConfirmedAt = f.ConfirmedAt, VoidedBy = f.VoidedBy, VoidedAt = f.VoidedAt, VoidReason = f.VoidReason,
            VoucherPublicId = f.AccountingDocument?.PublicId, Voucher = f.AccountingDocument is { Number: not null } d ? d.Referencia() : null,
            Posted = f.AccountingDocument?.Status is DocumentStatus.Posted or DocumentStatus.Reversed,
            Corrects = f.CorrectsInvoice is { } c ? Relacionada(c) : null,
            CorrectionConceptCode = f.CorrectionConceptCode, PeriodFrom = f.PeriodFrom, PeriodTo = f.PeriodTo, IsReplacement = f.ReplacesInvoiceId is not null,
            Electronic = f.EsSoporte && await EmisionDeServicios.DeAsync(db, f.PublicId, ct) is { } fe ? new ServiceInvoiceElectronicDto(fe.PublicId, fe.Status.ToString(), fe.UniqueCode, ElectronicInvoicing.Documents.ConsultaDeDocumentosElectronicos.Mensajes(fe.LastMessagesJson).Select(m => m.Translation ?? m.Text).FirstOrDefault()) : null,
            RadianEvents = await db.ServiceInvoiceRadianEvents.AsNoTracking().Where(e => e.ServiceInvoiceId == f.Id).OrderBy(e => e.EventCode)
                .Select(e => new ServiceInvoiceRadianEventDto(e.EventCode, e.Status, e.EventDate, e.Source, e.Cude, e.RegisteredBy, e.Notes, e.ElectronicDocumentPublicId)).ToListAsync(ct),
            Notes = notas.Select(Relacionada).ToList(),
            Lines = vivas.Select(l => new ServiceInvoiceLineDto(l.LineNumber, l.Description, l.Quantity, l.UnitPrice, l.Discount, l.NetAmount, Cuenta(l.Account), l.CostCenter?.PublicId,
                l.CostCenter?.Name, l.WithholdingConceptId is { } w && conceptos.TryGetValue(w, out var concepto) ? concepto : null,
                impuestos.Where(t => !t.IsWithholding && t.LineNumber == l.LineNumber)
                    .Select(t => new ServiceInvoiceTaxDto(t.DianTaxCode ?? string.Empty, t.Name, t.Rate, t.Base, t.Amount, (t.Treatment ?? ServiceTaxTreatment.AddedToExpense).ToString(), Cuenta(t.Account))).ToList()) { ServiceDate = l.ServiceDate }).ToList(),
            Withholdings = impuestos.Where(t => t.IsWithholding).Select(t => DeRetencion(t, t.Account)).ToList(),
        });
    }

    internal static ServiceInvoiceWithholdingDto DeRetencion(ServiceInvoiceTax t, ChartOfAccount? cuenta) =>
        new(t.Kind.ToString(), t.TaxRateCode, t.Name, t.Base, t.Rate, t.Amount, Cuenta(cuenta));

    internal static ServiceInvoiceAccountDto? Cuenta(ChartOfAccount? c) => c is null ? null : new(c.Code, c.Name, c.RequiresCostCenter);

    private static ServiceInvoiceRelatedDto Relacionada(ServiceInvoice f) => new(f.PublicId, f.Kind.ToString(), f.NumeroVisible, f.Status.ToString(), f.Total);
}

// ---------------------------------------------------------------------------------------------- configuración --

/// <summary>Lo que la pantalla necesita antes de empezar y lo que falta por configurar. (nuevo)</summary>
public sealed record GetServiceInvoiceSetupQuery : IRequest<Result<ServiceInvoiceSetupDto>>;

/// <summary>Sin parámetros: no hay nada que validar (Principio VIII pide declararlo).</summary>
public sealed class GetServiceInvoiceSetupQueryValidator : AbstractValidator<GetServiceInvoiceSetupQuery>;

public sealed class GetServiceInvoiceSetupQueryHandler(IApplicationDbContext db, IDateTimeService reloj, ConfiguracionDeFacturasDeServicios configuracion,
    EmisionDeServicios emision, ILectorDeParametros parametros)
    : IRequestHandler<GetServiceInvoiceSetupQuery, Result<ServiceInvoiceSetupDto>>
{
    public async Task<Result<ServiceInvoiceSetupDto>> Handle(GetServiceInvoiceSetupQuery request, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var config = await configuracion.LeerAsync(hoy, ct);
        if (config.IsFailure) return Result.Failure<ServiceInvoiceSetupDto>(config.Error);
        var iniciada = await db.AccountingSetups.AsNoTracking().AnyAsync(ct);
        var faltan = new List<string>();
        if (!iniciada) faltan.Add("Iniciar la contabilidad de la empresa.");
        if (config.Value.PorPagar is null) faltan.Add("La cuenta por pagar de las facturas de servicios.");
        if (config.Value.Redondeo is null) faltan.Add("La cuenta de las diferencias de redondeo.");
        if (config.Value.TratamientoDelIva == ServiceTaxTreatment.Deductible && config.Value.IvaDescontable is null) faltan.Add("La cuenta del IVA descontable.");
        var conceptos = await db.WithholdingConcepts.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name).Select(c => new WithholdingConceptOptionDto(c.PublicId, c.Code, c.Name)).ToListAsync(ct);
        var soporte = await emision.PrepararAsync(ServiceInvoiceKind.SupportDocument, hoy, config.Value, ct);
        var generacion = await parametros.LeerComoAsync<string>(ParametrosDeFacturacionElectronica.Modulo, ParametrosDeFacturacionElectronica.DocumentoSoporteGeneracion, hoy, ct: ct);
        return Result.Success(new ServiceInvoiceSetupDto(hoy, iniciada, config.Value.CausarAlConfirmar, config.Value.TratamientoDelIva.ToString(), config.Value.Tolerancia, faltan, conceptos,
            conceptos.FirstOrDefault(c => string.Equals(c.Code, config.Value.ConceptoDeRetencion, StringComparison.OrdinalIgnoreCase))?.PublicId)
        {
            SupportMissing = soporte.IsSuccess ? [] : [soporte.Error.Message],
            WeeklyByDefault = generacion.IsSuccess && generacion.Value == "Semanal",
            CorrectionConcepts = CatalogoDian.Embebido.ConceptosDeCorreccion(ClaseDeNotaDian.NotaDeAjusteDelDocumentoSoporte, hoy).Select(c => new CorrectionConceptOptionDto(c.Codigo, c.Nombre)).ToList(),
        });
    }
}

// ----------------------------------------------------------------------------------------------- el proveedor --

/// <summary>Lo que decide la clase del documento al elegir el proveedor (feature 039, D2). (nuevo)</summary>
public sealed record GetServiceInvoiceSupplierQuery(Guid PublicId) : IRequest<Result<ServiceInvoiceSupplierDto>>;

public sealed class GetServiceInvoiceSupplierQueryValidator : AbstractValidator<GetServiceInvoiceSupplierQuery>
{
    public GetServiceInvoiceSupplierQueryValidator() => RuleFor(x => x.PublicId).NotEmpty();
}

public sealed class GetServiceInvoiceSupplierQueryHandler(IApplicationDbContext db, IDateTimeService reloj) : IRequestHandler<GetServiceInvoiceSupplierQuery, Result<ServiceInvoiceSupplierDto>>
{
    public async Task<Result<ServiceInvoiceSupplierDto>> Handle(GetServiceInvoiceSupplierQuery request, CancellationToken ct)
    {
        var p = await db.People.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == request.PublicId, ct);
        if (p is null) return Result.Failure<ServiceInvoiceSupplierDto>(ErroresDeFacturaDeServicios.SupplierNotFound);
        var semanal = await SaveServiceInvoiceCommandHandler.SemanaAbiertaAsync(db, p.Id, ServiceInvoice.LunesDe(reloj.HoyLocal), null, ct);
        return Result.Success(new ServiceInvoiceSupplierDto(p.PublicId, p.IsObligatedToInvoice, p.IsSelfWithholder, semanal?.PublicId, semanal?.PeriodFrom)
        {
            Defaults = await db.ServiceInvoiceDefaults.AsNoTracking().Where(d => d.SupplierPersonId == p.Id).Select(d => new ServiceInvoiceDefaultsDto(
                d.Account == null ? null : new ServiceInvoiceAccountDto(d.Account.Code, d.Account.Name, d.Account.RequiresCostCenter), d.CostCenter == null ? null : d.CostCenter.PublicId,
                d.WithholdingConcept == null ? null : d.WithholdingConcept.PublicId)).FirstOrDefaultAsync(ct),
        });
    }
}

// ------------------------------------------------------------------------------------- vista previa del asiento --

/// <summary>El asiento que quedaría con lo digitado, sin guardar nada (feature 039, D1). (nuevo)</summary>
public sealed record PreviewServiceInvoiceEntryQuery(ServiceInvoiceInput Input) : IRequest<Result<ServiceInvoiceEntryDto>>;

public sealed class PreviewServiceInvoiceEntryQueryValidator : AbstractValidator<PreviewServiceInvoiceEntryQuery>
{
    public PreviewServiceInvoiceEntryQueryValidator() => RuleFor(x => x.Input).NotNull().SetValidator(new ServiceInvoiceInputValidator());
}

public sealed class PreviewServiceInvoiceEntryQueryHandler(ConstructorDeFactura constructor, ArmadorDelAsiento armador) : IRequestHandler<PreviewServiceInvoiceEntryQuery, Result<ServiceInvoiceEntryDto>>
{
    public async Task<Result<ServiceInvoiceEntryDto>> Handle(PreviewServiceInvoiceEntryQuery request, CancellationToken ct)
    {
        var armada = await constructor.ArmarAsync(request.Input, ct);
        if (armada.IsFailure) return Result.Failure<ServiceInvoiceEntryDto>(armada.Error);
        var a = armada.Value;
        var asiento = await armador.ArmarAsync(a.Factura, ConstructorDeFactura.NombreDe(a.Proveedor), a.Configuracion, a.Corregida, ct);
        ArmadorDelAsiento.AplicarTotales(a.Factura, asiento.Calculo);
        return Result.Success(ReglaDelProveedor.Completar(asiento.Vista, a.Factura, a.Proveedor));
    }
}

// ----------------------------------------------------------------------------------------------- propuestas --

/// <summary>Las retenciones que le tocan según el proveedor, los conceptos y el catálogo; la persona las edita. No guarda. (nuevo)</summary>
public sealed record ProposeServiceInvoiceWithholdingsQuery(ServiceInvoiceInput Input) : IRequest<Result<WithholdingProposalDto>>;

public sealed class ProposeServiceInvoiceWithholdingsQueryValidator : AbstractValidator<ProposeServiceInvoiceWithholdingsQuery>
{
    public ProposeServiceInvoiceWithholdingsQueryValidator() => RuleFor(x => x.Input).NotNull().SetValidator(new ServiceInvoiceInputValidator());
}

public sealed class ProposeServiceInvoiceWithholdingsQueryHandler(IApplicationDbContext db, ConstructorDeFactura constructor, PropuestasDeLaFactura propuestas)
    : IRequestHandler<ProposeServiceInvoiceWithholdingsQuery, Result<WithholdingProposalDto>>
{
    public async Task<Result<WithholdingProposalDto>> Handle(ProposeServiceInvoiceWithholdingsQuery request, CancellationToken ct)
    {
        var armada = await constructor.ArmarAsync(request.Input with { Withholdings = [] }, ct);
        if (armada.IsFailure) return Result.Failure<WithholdingProposalDto>(armada.Error);
        var r = await propuestas.RetencionesAsync(armada.Value, ct);
        if (r.IsFailure) return Result.Failure<WithholdingProposalDto>(r.Error);
        var ids = r.Value.Retenciones.Where(x => x.AccountId is not null).Select(x => x.AccountId!.Value).Distinct().ToList();
        var cuentas = ids.Count == 0 ? [] : await db.ChartOfAccounts.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        return Result.Success(new WithholdingProposalDto(
            r.Value.Retenciones.Select(x => GetServiceInvoiceQueryHandler.DeRetencion(x, x.AccountId is { } id ? cuentas.GetValueOrDefault(id) : null)).ToList(), r.Value.Notas));
    }
}

/// <summary>La cuenta, el centro y el concepto que se usaron la última vez con ese proveedor, línea por línea. (nuevo)</summary>
public sealed record SuggestServiceInvoiceAccountsQuery(Guid SupplierPublicId, IReadOnlyList<string> Descriptions) : IRequest<Result<IReadOnlyList<SuggestedLineDto>>>;

public sealed class SuggestServiceInvoiceAccountsQueryValidator : AbstractValidator<SuggestServiceInvoiceAccountsQuery>
{
    public SuggestServiceInvoiceAccountsQueryValidator()
    {
        RuleFor(x => x.SupplierPublicId).NotEmpty();
        RuleFor(x => x.Descriptions).NotNull().Must(d => d is null || d.Count <= ServiceInvoiceInputValidator.MaximoDeLineas);
    }
}

public sealed class SuggestServiceInvoiceAccountsQueryHandler(IApplicationDbContext db, PropuestasDeLaFactura propuestas)
    : IRequestHandler<SuggestServiceInvoiceAccountsQuery, Result<IReadOnlyList<SuggestedLineDto>>>
{
    public async Task<Result<IReadOnlyList<SuggestedLineDto>>> Handle(SuggestServiceInvoiceAccountsQuery request, CancellationToken ct)
    {
        var proveedor = await db.People.AsNoTracking().Where(p => p.PublicId == request.SupplierPublicId).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        return Result.Success(await ResolverAsync(db, propuestas, proveedor, request.Descriptions, ct));
    }

    internal static async Task<IReadOnlyList<SuggestedLineDto>> ResolverAsync(IApplicationDbContext db, PropuestasDeLaFactura propuestas, int? proveedor, IReadOnlyList<string> descripciones,
        CancellationToken ct)
    {
        var ultimas = await propuestas.ImputacionesAsync(proveedor, descripciones, ct);
        var ids = ultimas.Where(u => u?.AccountId is not null).Select(u => u!.AccountId!.Value).Distinct().ToList();
        if (ultimas.All(u => u is null)) return descripciones.Select((_, i) => new SuggestedLineDto(i, null, null, null)).ToList();
        var cuentas = await db.ChartOfAccounts.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var centros = await db.CostCenters.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.PublicId, ct);
        var conceptos = await db.WithholdingConcepts.AsNoTracking().Where(c => c.IsActive).ToDictionaryAsync(c => c.Id, c => c.PublicId, ct);
        return ultimas.Select((u, i) => new SuggestedLineDto(i,
            u?.AccountId is { } a ? GetServiceInvoiceQueryHandler.Cuenta(cuentas.GetValueOrDefault(a)) : null,
            u?.CostCenterId is { } c && centros.TryGetValue(c, out var centro) ? centro : null,
            u?.WithholdingConceptId is { } w && conceptos.TryGetValue(w, out var concepto) ? concepto : null)).ToList();
    }
}
