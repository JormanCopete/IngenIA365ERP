using FluentValidation;
using IngenIA365ERP.Application.Common.FacturasElectronicas;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Personas;
using IngenIA365ERP.Application.Core.People.Services;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// Lee el XML o el ZIP de la factura (o de la nota crédito) del proveedor y propone la entrada completa (feature 039, D1): proveedor por su NIT, líneas
/// con sus impuestos, descuentos, cargos y anticipo de la cabecera, y la cuenta y el centro de la última vez. No guarda nada: el archivo se vuelve a
/// mandar al guardar el borrador, para dejarlo como soporte. (nuevo)
/// </summary>
public sealed record PrefillServiceInvoiceQuery(byte[] Contenido, string? FileName, Guid? SupplierPublicId = null) : IRequest<Result<ServiceInvoicePrefillDto>>;

public sealed class PrefillServiceInvoiceQueryValidator : AbstractValidator<PrefillServiceInvoiceQuery>
{
    public PrefillServiceInvoiceQueryValidator() =>
        RuleFor(x => x.Contenido).NotNull().Must(c => c is { Length: > 0 }).WithMessage("Suba el XML o el ZIP de la factura.");
}

public sealed class PrefillServiceInvoiceQueryHandler(IApplicationDbContext db, IDateTimeService reloj, LectorDeFacturaUbl lector, ConfiguracionDeFacturasDeServicios configuracion,
    PropuestasDeLaFactura propuestas, GuardaDeDuplicados duplicados) : IRequestHandler<PrefillServiceInvoiceQuery, Result<ServiceInvoicePrefillDto>>
{
    private const string CodigoDelIva = "01";

    public async Task<Result<ServiceInvoicePrefillDto>> Handle(PrefillServiceInvoiceQuery request, CancellationToken ct)
    {
        var leido = lector.LeerDocumento(request.Contenido, request.FileName);
        if (leido.IsFailure) return Result.Failure<ServiceInvoicePrefillDto>(leido.Error);
        var (f, archivos) = leido.Value;
        var config = await configuracion.LeerAsync(reloj.HoyLocal, ct);
        if (config.IsFailure) return Result.Failure<ServiceInvoicePrefillDto>(config.Error);

        var proveedor = await ProveedorAsync(request.SupplierPublicId, f.SupplierTaxId, ct);
        var avisos = new List<string>(f.Warnings ?? []);
        var impuestos = ImpuestosDeLasLineas(f, config.Value.Tolerancia, avisos);
        var descripciones = f.Lines.Select(l => l.Description ?? string.Empty).ToList();
        var sugeridas = await SuggestServiceInvoiceAccountsQueryHandler.ResolverAsync(db, propuestas, proveedor?.Id, descripciones, ct);

        // Una nota crédito nombra la factura que corrige: si está registrada aquí, queda enlazada.
        Guid? corregida = null;
        if (f.IsCreditNote && proveedor is not null)
        {
            var numero = ServiceInvoice.NormalizarNumero(f.CorrectedNumber);
            corregida = await db.ServiceInvoices.AsNoTracking()
                .Where(x => x.Status == ServiceInvoiceStatus.Confirmed && x.SupplierPersonId == proveedor.Id && x.Kind == ServiceInvoiceKind.Invoice
                    && ((f.CorrectedCufe != null && x.Cufe == f.CorrectedCufe) || x.Prefix + x.Number == numero))
                .Select(x => (Guid?)x.PublicId).FirstOrDefaultAsync(ct);
            if (corregida is null) avisos.Add($"La factura {f.CorrectedNumber} que corrige la nota no está registrada en Facturas de servicios: regístrela primero.");
        }

        var contable = f.IssueDate > reloj.HoyLocal ? reloj.HoyLocal : f.IssueDate;
        var entrada = new ServiceInvoiceInput
        {
            Kind = f.IsCreditNote ? ServiceInvoiceKind.CreditNote : ServiceInvoiceKind.Invoice,
            Source = ServiceInvoiceSource.Xml,
            SupplierPublicId = proveedor?.PublicId,
            Prefix = f.Prefix, Number = f.Number, Cufe = f.Cufe,
            IssueDate = f.IssueDate, PostingDate = contable, DueDate = f.DueDate, IsCredit = f.PaymentForm == "Credit",
            SupplierIsSelfWithholder = f.Supplier?.IsSelfWithholder == true || proveedor?.IsSelfWithholder == true,
            Description = Recortar(descripciones.FirstOrDefault()),
            HeaderDiscount = f.Totals.HeaderDiscount, HeaderCharge = f.Totals.HeaderCharges, Prepaid = f.Prepaid,
            // El anticipo ya bajó el valor a pagar del XML: el valor de la factura lo incluye.
            Total = f.Totals.Payable + f.Prepaid,
            CorrectsPublicId = corregida,
            Lines = f.Lines.Select((l, i) => new ServiceInvoiceLineInput
            {
                Description = Recortar(l.Description) is { Length: > 0 } d ? d : $"Línea {i + 1}",
                Quantity = l.Quantity, UnitPrice = l.UnitPrice, Discount = l.Discount, NetAmount = Neto(l),
                AccountCode = sugeridas[i].Account?.Code, CostCenterPublicId = sugeridas[i].CostCenterPublicId, WithholdingConceptPublicId = sugeridas[i].WithholdingConceptPublicId,
                Taxes = impuestos[i],
            }).ToList(),
        };

        if (f.Prepaid != 0m) avisos.Add($"La factura descuenta un anticipo de {f.Prepaid:N2}: revise la cuenta donde está registrado.");
        if (!entrada.IsCredit && f.DueDate is { } vence && vence > f.IssueDate)
            avisos.Add($"La factura dice contado pero vence el {vence:dd/MM/yyyy}: corrija la forma de pago si es a crédito.");
        if (entrada.IsCredit && entrada.DueDate is null) avisos.Add("La factura es a crédito y no dice cuándo vence: escriba el vencimiento.");

        // La ciudad sólo hace falta para crear a quien no existe.
        Guid? ciudad = proveedor is null && f.Supplier?.CityCode is { Length: > 0 } dane
            ? await db.Cities.AsNoTracking().Where(c => c.DaneCode == dane).Select(c => (Guid?)c.PublicId).FirstOrDefaultAsync(ct)
            : null;
        var emisor = new PrefilledSupplierDto(proveedor?.PublicId, f.SupplierTaxId, f.Supplier?.CheckDigit, f.SupplierName, f.Supplier?.IsCompany ?? true, f.Supplier?.Address,
            f.Supplier?.CityCode, ciudad, f.Supplier?.Phone, f.Supplier?.Email, f.Supplier?.IsSelfWithholder ?? false, f.Supplier?.IsLargeContributor ?? false,
            f.Supplier?.IsVatWithholdingAgent ?? false, f.Supplier?.IsSimpleTaxRegime ?? false, f.Lines.Any(l => l.Taxes.Any(t => t.Code == CodigoDelIva && t.Amount != 0m)));
        var registrada = await duplicados.RevisarAsync(new ServiceInvoice
        {
            Kind = entrada.Kind, Prefix = ServiceInvoice.NormalizarNumero(f.Prefix), Number = ServiceInvoice.NormalizarNumero(f.Number), Cufe = ServiceInvoice.NormalizarCufe(f.Cufe),
        }, proveedor?.PublicId ?? Guid.Empty, ct);
        return Result.Success(new ServiceInvoicePrefillDto(entrada, emisor, sugeridas.Where(s => s.Account is not null).Select(s => s.Account!).DistinctBy(a => a.Code).ToList(), avisos,
            registrada?.Message, archivos.Any(a => a.ContentType == "application/pdf")));
    }

    private async Task<Person?> ProveedorAsync(Guid? pedido, string nit, CancellationToken ct)
    {
        if (pedido is { } id) return await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.PublicId == id, ct);
        if (!nit.Any(char.IsDigit)) return null;
        var encontradas = await ResolutorDePersonaPorDocumento.Filtrar(db.People.AsNoTracking(), null, nit).Take(5).ToListAsync(ct);
        var elegida = ResolutorDePersonaPorDocumento.Elegir(encontradas, p => p.IdType);
        return elegida.IsSuccess ? elegida.Value : null;
    }

    private static decimal Neto(LineaLeida l) => l.LineExtension ?? decimal.Round((l.Quantity * l.UnitPrice) - l.Discount, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Los impuestos de cada línea como los trae el XML, cuadrados con el total por impuesto de la cabecera: cada línea redondea y la suma puede dar un centavo
    /// distinto (<see cref="AsientoDeFacturaDeServicios.AjustarAlTotal"/>). Una diferencia mayor que la tolerancia no se toca y se avisa.
    /// </summary>
    private static List<List<ServiceInvoiceTaxInput>> ImpuestosDeLasLineas(FacturaLeida f, decimal tolerancia, List<string> avisos)
    {
        var porLinea = f.Lines.Select(l => l.Taxes.Where(t => t.Amount != 0m).Select(t => new ServiceInvoiceTaxInput { DianTaxCode = t.Code, Rate = t.Rate, Amount = t.Amount }).ToList()).ToList();
        foreach (var total in f.HeaderTaxes.GroupBy(t => (t.Code, t.Rate)))
        {
            var sitios = porLinea.SelectMany((l, i) => l.Select((t, j) => (i, j, t))).Where(x => x.t.DianTaxCode == total.Key.Code && x.t.Rate == total.Key.Rate).ToList();
            var declarado = total.Sum(t => t.Amount);
            if (declarado == 0m) continue;
            if (sitios.Count == 0)
            {
                avisos.Add($"La factura cobra {declarado:N2} del impuesto {total.Key.Code} en la cabecera y ninguna línea lo trae: agréguelo a la línea que corresponda.");
                continue;
            }
            var valores = sitios.Select(x => x.t.Amount ?? 0m).ToList();
            var ajustados = AsientoDeFacturaDeServicios.AjustarAlTotal(valores, declarado, tolerancia);
            for (var k = 0; k < sitios.Count; k++) porLinea[sitios[k].i][sitios[k].j] = sitios[k].t with { Amount = ajustados[k] };
            if (ajustados.Sum() != declarado) avisos.Add($"El impuesto {total.Key.Code} de las líneas suma {valores.Sum():N2} y la factura dice {declarado:N2}: revíselo.");
        }
        return porLinea;
    }

    private static string Recortar(string? texto)
    {
        var limpio = (texto ?? string.Empty).Trim();
        return limpio.Length <= ServiceInvoiceLine.LargoDeDescripcion ? limpio : limpio[..ServiceInvoiceLine.LargoDeDescripcion];
    }
}
