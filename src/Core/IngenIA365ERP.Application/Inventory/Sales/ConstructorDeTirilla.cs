using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.ElectronicInvoicing.Catalogs;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Pos;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IngenIA365ERP.Application.Inventory.Sales;

// El modelo de la tirilla (feature 012, I3, T607; contracts/api.md §20.2 «TicketDto»). Todos (nuevo).

public sealed record TicketDto(
    CashRegisterPrintFormat Format,
    bool Copy,
    TicketHeaderDto Header,
    TicketDocumentDto Document,
    TicketPartyDto Party,
    IReadOnlyList<TicketLineDto> Lines,
    IReadOnlyList<TicketTaxDto> Taxes,
    IReadOnlyList<TicketWithholdingDto> Withholdings,
    TicketTotalsDto Totals,
    IReadOnlyList<TicketPaymentDto> Payments,
    decimal Change,
    TicketElectronicDto? Electronic,
    IReadOnlyList<string> Footer,
    IReadOnlyList<string>? Notes = null);

/// <summary>
/// El encabezado. 2026-12-03 (pedido del dueño): además teléfono, correo, municipio, logotipo opcional (data URI), la condición tributaria en
/// palabras y el pie del software, como las facturas en tirilla que reciben los clientes.
/// </summary>
public sealed record TicketHeaderDto(string CompanyName, string Nit, string BranchName, string? Address, string? ResolutionText, string RegimeText,
    string? Phone = null, string? Email = null, string? City = null, string? LogoDataUri = null, IReadOnlyList<string>? TaxConditions = null,
    string? SoftwareFooter = null);

/// <summary>El documento. 2026-12-03: la forma de pago («Contado»/«Crédito») y el vencimiento si es a crédito.</summary>
public sealed record TicketDocumentDto(string ClassLabel, string Prefix, long? Number, DateTime? IssuedAt, string? CashRegisterCode, string? CashierName,
    string? SalespersonName, string? PaymentForm = null, DateOnly? DueDate = null);

/// <summary>El comprador. 2026-12-03: también su teléfono, dirección y correo (de la copia fiscal).</summary>
public sealed record TicketPartyDto(string Name, string IdType, string IdNumber, string? Phone = null, string? Address = null, string? Email = null);

public sealed record TicketLineDto(string Code, string Description, decimal Quantity, string UnitCode, decimal UnitPrice, decimal Discount, decimal Total, string TaxMark);

/// <summary>Un impuesto: rótulo («IVA19»), base y valor. 2026-12-03: la tarifa en porcentaje (19), si la hay.</summary>
public sealed record TicketTaxDto(string Label, decimal Base, decimal Amount, decimal? RatePercent = null);

public sealed record TicketWithholdingDto(string Label, decimal Amount);

/// <summary>Los totales. 2026-12-03: venta gravada y excluida (sin impuesto), como el «detalle de valores» de las tirillas que conocen los clientes.</summary>
public sealed record TicketTotalsDto(decimal Subtotal, decimal DiscountTotal, decimal TaxTotal, decimal Total, decimal AmountDue,
    decimal? Taxable = null, decimal? NonTaxable = null);

public sealed record TicketPaymentDto(string MeansName, decimal Amount, string? Reference, string? Last4);

/// <summary>El bloque electrónico. 2026-12-03: el QR como imagen (data URI) y la fecha de validación.</summary>
public sealed record TicketElectronicDto(string UniqueCodeKind, string UniqueCode, string QrContent, string? Legend, string? QrImage = null,
    DateTime? ValidatedAt = null);

/// <summary>
/// La opción de la tirilla <b>(nuevo)</b>. La fija la API por ambiente, como <c>PuestaEnMarchaOptions</c>:
/// <c>AmbienteDePruebas = !env.IsProduction()</c>. En pruebas toda representación dice «SIN VALIDEZ FISCAL» (quickstart §5.13).
/// </summary>
public sealed class TirillaOptions
{
    public bool AmbienteDePruebas { get; set; }
}

/// <summary>
/// Arma la tirilla de un documento confirmado (feature 012, I3, T607; §20.2, §20.3; T52, FR-011): el comprador sale de la <b>copia
/// fiscal vigente</b> (<c>INV_DocumentPartySnapshots</c>, la de mayor versión), no del maestro de hoy; sin copia es el consumidor final
/// de la Res. 202/2025. Los impuestos y retenciones son los guardados al confirmar (<c>INV_DocumentTaxLines</c>) y los pagos, los de
/// <c>INV_DocumentPayments</c> (nunca el número de la tarjeta: sólo <c>last4</c>). Con <c>copy</c> lleva la marca «COPIA»; en el ambiente
/// de pruebas, «SIN VALIDEZ FISCAL». El bloque electrónico lo agrega I4. (nuevo)
/// </summary>
public sealed class ConstructorDeTirilla(IApplicationDbContext db, IOptions<TirillaOptions>? opciones = null, IngenIA365ERP.Application.Common.Impresos.UsuarioEnImpresos? usuarios = null,
    IngenIA365ERP.Application.Common.Impresos.MembreteDeImpresos? membrete = null, IngenIA365ERP.Application.Common.Impresos.IGeneradorDeQr? qr = null)
{
    public const string LeyendaDePruebas = "SIN VALIDEZ FISCAL";
    public const string MarcaDeCopia = "COPIA";

    public async Task<TicketDto> ConstruirAsync(InventoryDocument documento, CashRegisterPrintFormat formato, bool copia, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var empresa = await db.Companies.AsNoTracking().Where(c => !c.IsDeleted).OrderBy(c => c.Id)
            .Select(c => new { c.Name, c.TaxId, c.TaxIdCheckDigit, c.Address }).FirstOrDefaultAsync(ct);
        var sucursal = await db.Branches.AsNoTracking().Where(b => b.Id == documento.BranchId).Select(b => b.Name).FirstOrDefaultAsync(ct) ?? string.Empty;
        var punto = documento.PointOfSaleId is int pid
            ? await db.PointsOfSale.AsNoTracking().Where(p => p.Id == pid).Select(p => new { p.Address }).FirstOrDefaultAsync(ct)
            : null;
        var caja = documento.CashRegisterId is int cid ? await db.CashRegisters.AsNoTracking().Where(c => c.Id == cid).Select(c => c.Code).FirstOrDefaultAsync(ct) : null;
        var cajero = documento.CashSessionId is int sid ? await db.CashSessions.AsNoTracking().Where(s => s.Id == sid).Select(s => s.CashierName).FirstOrDefaultAsync(ct) : null;
        if (usuarios is not null && cajero is not null) cajero = (await usuarios.FormateadorAsync([cajero], ct)).Texto(cajero);
        string? vendedor = null;
        if (documento.SalespersonId is int vid)
        {
            var persona = await db.Salespeople.AsNoTracking().Where(s => s.Id == vid).Select(s => s.Person).FirstOrDefaultAsync(ct);
            if (persona is not null) vendedor = BorradorDelPos.Nombre(persona);
        }

        // El comprador: la copia fiscal vigente (T52).
        var foto = await db.DocumentPartySnapshots.AsNoTracking().Where(s => s.DocumentId == documento.Id).OrderByDescending(s => s.Version).FirstOrDefaultAsync(ct);
        TicketPartyDto comprador;
        if (foto is not null)
            comprador = new TicketPartyDto(foto.LegalName, foto.DianIdTypeCode, foto.CheckDigit is { Length: > 0 } dv ? $"{foto.TaxId}-{dv}" : foto.TaxId,
                foto.Phone, string.Join(" · ", new[] { foto.Address, foto.CityName }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } dir ? dir : null,
                foto.Email);
        else
        {
            var final = CatalogoDian.Embebido.ConsumidorFinal(documento.OperationDate);
            comprador = new TicketPartyDto(final?.Nombre ?? "Consumidor final", final?.TipoDeIdentificacion ?? string.Empty, final?.Numero ?? string.Empty);
        }

        // Líneas, impuestos, retenciones y pagos.
        var lineas = documento.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList();
        var productoIds = lineas.Select(l => l.ProductId).Distinct().ToList();
        var productos = await db.Products.AsNoTracking().Where(p => productoIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => new { p.Code, p.Name }, ct);
        var unidadIds = lineas.Select(l => l.UnitId).Distinct().ToList();
        var unidades = await db.UnitsOfMeasure.AsNoTracking().Where(u => unidadIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Code, ct);
        var tributos = await db.DocumentTaxLines.AsNoTracking().Where(t => t.DocumentId == documento.Id).ToListAsync(ct);
        var generados = tributos.Where(t => t.Treatment == TaxTreatment.Generated).ToList();
        var pagos = await db.DocumentPayments.AsNoTracking().Where(p => p.DocumentId == documento.Id && !p.IsDeleted).OrderBy(p => p.LineNumber).ToListAsync(ct);

        var renglones = lineas.Select(l =>
        {
            var suyos = generados.Where(t => t.DocumentLineId == l.Id).ToList();
            var p = productos.GetValueOrDefault(l.ProductId);
            return new TicketLineDto(p?.Code ?? string.Empty, p?.Name ?? string.Empty, l.Quantity, unidades.GetValueOrDefault(l.UnitId) ?? string.Empty,
                l.UnitPrice, l.DiscountAmount, l.NetAmount + suyos.Sum(t => t.Amount), suyos.FirstOrDefault()?.TaxRateCode ?? string.Empty);
        }).ToList();

        // 2026-11-18: los campos adicionales que se imprimen («Placa: ABC123») y las notas del documento, como en la representación gráfica.
        IReadOnlyList<string> notas = [.. await CamposAdicionales.CamposAdicionalesDeVenta.NotasAsync(db, documento.Id, ct),
            .. string.IsNullOrWhiteSpace(documento.Notes) ? Array.Empty<string>() : [documento.Notes!.Trim()]];

        var pie = new List<string>();
        if (copia) pie.Add(MarcaDeCopia);
        if (opciones?.Value.AmbienteDePruebas == true) pie.Add(LeyendaDePruebas);

        // 2026-12-03 (pedido del dueño): lo que las tirillas de los clientes llevan además: membrete completo, forma de pago, gravado y excluido.
        var datos = membrete is null
            ? IngenIA365ERP.Application.Common.Impresos.DatosDelMembrete.Vacio
            : await membrete.LeerAsync(documento.OperationDate, ct);
        var credito = pagos.Any(p => p.MeansClass is PaymentMeansClass.AssociateCredit or PaymentMeansClass.CustomerCredit);
        var gravado = generados.Where(t => t.Amount != 0m).Sum(t => t.Base);
        var netoDeLineas = lineas.Sum(l => l.NetAmount);

        var nit = empresa is null ? string.Empty : empresa.TaxIdCheckDigit is { Length: > 0 } dvEmpresa ? $"{empresa.TaxId}-{dvEmpresa}" : empresa.TaxId;
        return new TicketDto(
            formato == CashRegisterPrintFormat.Ticket58 ? CashRegisterPrintFormat.Ticket58 : formato == CashRegisterPrintFormat.Letter ? CashRegisterPrintFormat.Letter : CashRegisterPrintFormat.Ticket80,
            copia,
            new TicketHeaderDto(empresa?.Name ?? string.Empty, nit, sucursal, punto?.Address ?? empresa?.Address, null,
                datos.CondicionTributaria.FirstOrDefault() ?? string.Empty, datos.Telefono, datos.Correo, datos.Municipio, datos.LogotipoDataUri,
                datos.CondicionTributaria.Skip(1).ToList(), datos.PieDelSoftware),
            new TicketDocumentDto(Etiqueta(documento.Class), documento.Prefix, documento.Number, documento.ConfirmedAt, caja, cajero, vendedor,
                pagos.Count == 0 ? null : credito ? "Crédito" : "Contado", credito ? documento.DueDate : null),
            comprador,
            renglones,
            generados.GroupBy(t => t.TaxRateCode).Select(g => new TicketTaxDto(g.Key, g.Sum(t => t.Base), g.Sum(t => t.Amount),
                g.Select(t => t.Rate).FirstOrDefault() is { } tarifa ? decimal.Round(tarifa * 100m, 2) : null)).ToList(),
            tributos.Where(t => t.Treatment == TaxTreatment.WithholdingSuffered).GroupBy(t => t.TaxRateCode)
                .Select(g => new TicketWithholdingDto(g.Key, g.Sum(t => t.Amount))).ToList(),
            new TicketTotalsDto(documento.Subtotal, documento.DiscountTotal, documento.TaxTotal, documento.Total, documento.AmountDue,
                gravado, Math.Max(0m, netoDeLineas - gravado)),
            pagos.Select(p => new TicketPaymentDto(p.MeansName, p.Amount, p.Reference, p.Last4)).ToList(),
            pagos.Sum(p => p.ChangeGiven ?? 0m),
            null,
            pie,
            notas);
    }

    /// <summary>El QR como imagen (data URI) para la tirilla HTML; nulo sin generador o sin contenido.</summary>
    public string? QrComoImagen(string? contenido) => IngenIA365ERP.Application.Common.Impresos.GeneradorDeQrExtensions.DataUri(qr, contenido);

    /// <summary>El nombre que la tirilla da a la clase del documento.</summary>
    public static string Etiqueta(DocumentClass clase) => clase switch
    {
        DocumentClass.NonElectronicSalesReceipt => "Comprobante de venta",
        DocumentClass.NonElectronicSalesNote => "Nota al comprobante de venta",
        DocumentClass.PosEquivalentDocument => "Documento equivalente electrónico POS",
        DocumentClass.PosAdjustmentNote => "Nota de ajuste al documento equivalente POS",
        DocumentClass.SalesInvoice => "Factura electrónica de venta",
        DocumentClass.CreditNote => "Nota crédito",
        DocumentClass.NonElectronicDebitNote => "Nota débito al comprobante de venta",
        // 2026-11-13: reimprimir una anulación respondía «error inesperado»: el grupo de una anulación es el de su original y sin él lanza.
        DocumentClass.Voiding => "Anulación",
        _ => VistaDeDocumentos.GrupoDe(clase, null).ToString(),
    };
}
