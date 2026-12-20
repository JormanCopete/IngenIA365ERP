using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.CashDesk;

// Feature 015, US3 (T0118, T0119, T0121; FR-044, FR-045, FR-177, FR-190): consultar recibos con alcance, su detalle (enmascarado con pagador tercero) y el
// modelo del documento —tirilla de 80 mm o carta, «copia» al reimprimir—. (nuevo)

/// <summary>Lo común del recibo. (nuevo)</summary>
public static class RecibosDeCaja
{
    /// <summary>
    /// Un número de producto enmascarado: sólo los últimos cuatro (FR-177). Desde la decisión del dueño del 2026-12-20 el recibo ya no lo usa —con pagador
    /// tercero el renglón dice el nombre de la línea y el número completo—; queda para quien muestre productos de otra persona fuera del recibo.
    /// </summary>
    public static string? Enmascarar(string? numero) =>
        string.IsNullOrEmpty(numero) || numero.Length <= 4 ? numero : new string('•', numero.Length - 4) + numero[^4..];

    public static async Task<ReceiptDto> DtoAsync(IApplicationDbContext db, Receipt r, CancellationToken ct, bool enmascarar = false)
    {
        var pagador = await db.People.AsNoTracking().IgnoreQueryFilters().FirstAsync(p => p.Id == r.PayerPersonId, ct);
        var efectua = r.DeliveredByPersonId is { } d
            ? await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => p.Id == d).Select(p => (Guid?)p.PublicId).FirstOrDefaultAsync(ct)
            : null;
        var conceptos = await db.MiscConcepts.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(c => c.Id, c => new { c.Code, c.Name }, ct);
        var masked = enmascarar && r.PayerIsThirdParty;
        // Decisión del dueño del 2026-12-20 (cambia FR-177 para el recibo): con pagador tercero el renglón lleva el número del producto completo, junto al nombre
        // de la línea; lo que sigue oculto son los saldos, el desglose y la operación del módulo.
        var aplicaciones = (await db.ReceiptApplications.AsNoTracking().Where(a => a.ReceiptId == r.Id).OrderBy(a => a.Ordinal).ToListAsync(ct))
            .Select(a => new AplicacionDelReciboDto(a.PublicId, a.Ordinal, a.Target, a.ProductNumber, a.Amount, a.LoanModality,
                a.AccountModality, a.PrepaymentChoice, a.AdvanceNoticeAccepted, a.MiscConceptId is { } c ? conceptos.GetValueOrDefault(c)?.Code : null,
                a.ModuleVoucherNumber, a.FinalityUntil, a.Status, masked ? null : a.ModuleVoucherPublicId) {
                    AdvanceDiscount = a.AdvanceDiscount, ConceptDiscount = a.ConceptDiscount, ConceptDiscountOptionCode = a.ConceptDiscountOptionCode,
                    // 2026-12-20: el nombre guardado al confirmar; en un concepto de un recibo anterior, el del catálogo.
                    ProductName = a.ProductName ?? (a.MiscConceptId is { } n ? conceptos.GetValueOrDefault(n)?.Name : null),
                }).ToList();
        var medios = await (from m in db.ReceiptMeans.AsNoTracking()
                            join p in db.PaymentMeans.AsNoTracking().IgnoreQueryFilters() on m.PaymentMeansId equals p.Id
                            where m.ReceiptId == r.Id
                            orderby m.Ordinal
                            select new MedioDelReciboDto(m.PublicId, p.Code, m.Amount, m.Reference, m.Status, p.Name)).ToListAsync(ct);
        return new ReceiptDto(r.PublicId, r.Number, r.Status, r.Channel, r.ValueDate, r.RegisteredAt, pagador.PublicId, OperacionesDeCaja.Nombre(pagador), efectua,
            r.PayerIsThirdParty, masked, r.TotalApplied, r.TotalMeans, r.ChangeGiven, r.VerificationCode, aplicaciones, medios) { Notes = r.Notes };
    }

    /// <summary>El recibo, si su oficina o su caja está al alcance.</summary>
    public static async Task<Receipt?> VisibleAsync(IApplicationDbContext db, IAlcanceDeRecaudo alcance, Guid publicId, CancellationToken ct)
    {
        var r = await db.IssuedReceipts.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == publicId, ct);
        if (r is null) return null;
        var mio = await alcance.ObtenerAsync(ct);
        var enCaja = r.CashBoxId is { } caja && r.CollectionPointId is { } punto && mio.IncluyeCaja(caja, punto);
        return enCaja || mio.IncluyeOficina(r.BranchId) ? r : null;
    }
}

/// <summary><c>GET /api/receipts/receipts?from=&amp;to=&amp;person=&amp;number=&amp;session=</c> (<c>Receipts.Receipt.View</c>): los recibos al alcance. (nuevo)</summary>
public sealed record ListReceiptsQuery(DateOnly? From = null, DateOnly? To = null, Guid? PersonPublicId = null, string? Number = null, Guid? SessionPublicId = null)
    : IRequest<Result<IReadOnlyList<ReceiptDto>>>;

public sealed class ListReceiptsQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance) : IRequestHandler<ListReceiptsQuery, Result<IReadOnlyList<ReceiptDto>>>
{
    private const int Maximo = 200;

    public async Task<Result<IReadOnlyList<ReceiptDto>>> Handle(ListReceiptsQuery request, CancellationToken ct)
    {
        var mio = await alcance.ObtenerAsync(ct);
        var persona = request.PersonPublicId is { } p
            ? await db.People.AsNoTracking().Where(x => x.PublicId == p).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct)
            : null;
        var sesion = request.SessionPublicId is { } s
            ? await db.ReceiptsCashSessions.AsNoTracking().Where(x => x.PublicId == s).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct)
            : null;
        var numero = request.Number?.Trim();
        var filas = await db.IssuedReceipts.AsNoTracking()
            .Where(r => (request.From == null || r.ValueDate >= request.From) && (request.To == null || r.ValueDate <= request.To)
                        && (persona == null || r.PayerPersonId == persona) && (sesion == null || r.CashSessionId == sesion)
                        && (string.IsNullOrEmpty(numero) || r.Number == numero))
            .OrderByDescending(r => r.Id).Take(Maximo * 2).ToListAsync(ct);
        var lista = new List<ReceiptDto>();
        foreach (var r in filas.Where(r => mio.IncluyeOficina(r.BranchId)
                     || (r.CashBoxId is { } caja && r.CollectionPointId is { } punto && mio.IncluyeCaja(caja, punto))).Take(Maximo))
            lista.Add(await RecibosDeCaja.DtoAsync(db, r, ct, enmascarar: true));
        return Result.Success<IReadOnlyList<ReceiptDto>>(lista);
    }
}

/// <summary><c>GET /api/receipts/receipts/{id}</c> (<c>Receipts.Receipt.View</c>): el detalle; con pagador tercero, enmascarado. (nuevo)</summary>
public sealed record GetReceiptQuery(Guid PublicId) : IRequest<Result<ReceiptDto>>;

public sealed class GetReceiptQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance) : IRequestHandler<GetReceiptQuery, Result<ReceiptDto>>
{
    public async Task<Result<ReceiptDto>> Handle(GetReceiptQuery request, CancellationToken ct) =>
        await RecibosDeCaja.VisibleAsync(db, alcance, request.PublicId, ct) is { } r
            ? Result.Success(await RecibosDeCaja.DtoAsync(db, r, ct, enmascarar: true))
            : Result.Failure<ReceiptDto>(ErroresDeRecaudo.NoEncontrado("El recibo"));
}

/// <summary>El formato del documento del recibo. (nuevo)</summary>
public enum FormatoDeRecibo
{
    Thermal = 1,
    Letter = 2,
}

/// <summary>Una línea del documento del recibo. (nuevo)</summary>
public sealed record LineaDelReciboModel(int Ordinal, string Description, string? Product, decimal Amount, string? ModuleVoucher, string? Choice, bool NoticeAccepted,
    DateOnly? FinalityUntil)
{
    /// <summary>2026-11-17 (pedido del dueño): qué pagó de cada rubro o período y cómo quedó el producto, de la simulación confirmada; nulo si no la hay.</summary>
    public DesgloseDelPagoDto? Breakdown { get; init; }

    /// <summary>2026-11-26 (pedido del dueño): el descuento por pago anticipado que asumió la cooperativa en esta línea; nulo sin descuento. (nuevo)</summary>
    public decimal? AdvanceDiscount { get; init; }

    /// <summary>Feature 032 (2026-12-03): el descuento de la opción del concepto vario que asumió el fondo; nulo sin descuento. (nuevo)</summary>
    public decimal? ConceptDiscount { get; init; }

    /// <summary>Feature 032: el código de la opción de descuento del concepto. (nuevo)</summary>
    public string? ConceptDiscountOption { get; init; }

    /// <summary>La modalidad del pago a un crédito, en palabras (la cuota, lo vencido, la cancelación…).</summary>
    public string? Modality { get; init; }

    /// <summary>
    /// 2026-12-20 (pedido del dueño): el nombre del producto —la línea de crédito, la de ahorro o aportes, o el concepto—, que también es la
    /// <see cref="Description"/> cuando se conoce; nulo si no. (nuevo)
    /// </summary>
    public string? ProductName { get; init; }
}

/// <summary>Un medio del documento del recibo, con lo que cubre de cada aplicación. (nuevo)</summary>
public sealed record MedioDelReciboModel(string Code, decimal Amount, string? Reference, IReadOnlyList<(int Aplicacion, decimal Valor)> Covers)
{
    /// <summary>2026-11-17: el nombre del medio (Efectivo, Tarjeta débito…) y los cuatro últimos dígitos de la tarjeta, si los hay.</summary>
    public string? Name { get; init; }

    public string? Last4 { get; init; }
}

/// <summary>El modelo del documento del recibo (FR-044, FR-045, FR-177, FR-190). (nuevo)</summary>
public sealed record ReciboModel(
    EmpresaDelDocumentoDto Company,
    FormatoDeRecibo Format,
    bool Copy,
    string Number,
    string VerificationCode,
    string Office,
    string? CollectionPoint,
    string? CashBox,
    string? Cashier,
    DateOnly ValueDate,
    DateTime RegisteredAt,
    string Payer,
    string? DeliveredBy,
    bool PayerIsThirdParty,
    bool Voided,
    decimal TotalApplied,
    decimal TotalMeans,
    decimal ChangeGiven,
    string? SourceOfFunds,
    IReadOnlyList<LineaDelReciboModel> Lines,
    IReadOnlyList<MedioDelReciboModel> Means)
{
    /// <summary>2026-11-17: el documento del pagador (enmascarado si es un tercero).</summary>
    public string? PayerTaxId { get; init; }

    /// <summary>
    /// 2026-11-26 (pedido del dueño): el descuento por pago anticipado que asumió la cooperativa: lo aplicado a los productos (<see cref="TotalApplied"/>) menos
    /// esto es lo que pagó la persona. Cero sin descuento. (nuevo)
    /// </summary>
    public decimal TotalDiscount { get; init; }

    /// <summary>
    /// 2026-12-10 (pedido del dueño): el logotipo de los impresos (<see cref="IngenIA365ERP.Application.Common.Impresos.MembreteDeImpresos"/>), arriba
    /// del nombre de la empresa, como en la tirilla de la factura. Nulo sin logotipo o donde el modelo no se imprime (el detalle del recibo). (nuevo)
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[]? Logo { get; init; }

    /// <summary>
    /// 2026-12-20 (pedido del dueño): las observaciones que el cajero escribió («Observaciones (F8)»), hasta 500 caracteres; se imprimen al final, antes de
    /// «Conserve este recibo», en todas las salidas. Nulas sin observaciones. (nuevo)
    /// </summary>
    public string? Notes { get; init; }
}

/// <summary><c>GET /api/receipts/receipts/{id}/document?format=thermal|letter&amp;copy=</c> (<c>Receipts.Receipt.View</c>): el modelo del documento. (nuevo)</summary>
public sealed record GetReceiptDocumentQuery(Guid PublicId, FormatoDeRecibo Format, bool Copy) : IRequest<Result<ReciboModel>>;

public sealed class GetReceiptDocumentQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, IngenIA365ERP.Application.Common.Impresos.UsuarioEnImpresos? usuarios = null,
    IngenIA365ERP.Application.Common.Impresos.MembreteDeImpresos? membrete = null, NombresDeProductosDeRecaudo? nombres = null)
    : IRequestHandler<GetReceiptDocumentQuery, Result<ReciboModel>>
{
    public async Task<Result<ReciboModel>> Handle(GetReceiptDocumentQuery request, CancellationToken ct)
    {
        var r = await RecibosDeCaja.VisibleAsync(db, alcance, request.PublicId, ct);
        if (r is null) return Result.Failure<ReciboModel>(ErroresDeRecaudo.NoEncontrado("El recibo"));
        return Result.Success(await ConLogotipoAsync(await ModeloAsync(db, r, request.Format, request.Copy, ct, usuarios, nombres), membrete, ct));
    }

    /// <summary>
    /// 2026-12-10 (pedido del dueño): el documento con el logotipo de los impresos, el mismo de la factura. Sin lector o sin logotipo, el documento sale como
    /// siempre: un logotipo que no se lee no impide imprimir.
    /// </summary>
    public static async Task<ReciboModel> ConLogotipoAsync(ReciboModel modelo, IngenIA365ERP.Application.Common.Impresos.MembreteDeImpresos? membrete,
        CancellationToken ct) =>
        membrete is null ? modelo : modelo with { Logo = (await membrete.LogotipoAsync(ct))?.Bytes };

    /// <summary>El documento de un recibo ya autorizado por quien llama (la caja por su alcance; el canal digital por el aviso de la persona).</summary>
    public static async Task<ReciboModel> ModeloAsync(IApplicationDbContext db, Receipt r, FormatoDeRecibo formato, bool copia, CancellationToken ct,
        IngenIA365ERP.Application.Common.Impresos.UsuarioEnImpresos? usuarios = null, NombresDeProductosDeRecaudo? nombres = null)
    {
        var dto = await RecibosDeCaja.DtoAsync(db, r, ct, enmascarar: true);
        var oficina = await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => b.Id == r.BranchId).Select(b => b.Name).FirstAsync(ct);
        string? punto = null, caja = null;
        if (r.CashBoxId is { } c) (punto, caja) = await DocumentosDeCajaDeRecaudo.PuntoYCajaAsync(db, c, ct);
        var cajero = r.CashierUserId is { } u ? await SesionesDeCaja.NombreImpresoAsync(db, usuarios, u, ct) : null;
        var efectua = r.DeliveredByPersonId is { } d
            ? OperacionesDeCaja.Nombre(await db.People.AsNoTracking().IgnoreQueryFilters().FirstAsync(p => p.Id == d, ct))
            : null;
        var origen = r.SourceOfFundsDeclarationId is { } s
            ? await db.SourceOfFundsDeclarations.AsNoTracking().Where(x => x.Id == s).Select(x => x.Origin).FirstOrDefaultAsync(ct)
            : null;
        var aplicaciones = await db.ReceiptApplications.AsNoTracking().Where(a => a.ReceiptId == r.Id).ToListAsync(ct);
        var ids = aplicaciones.Select(a => a.Id).ToList();
        var porciones = await db.ReceiptApplicationPortions.AsNoTracking().Where(p => ids.Contains(p.ReceiptApplicationId)).ToListAsync(ct);
        var medios = await db.ReceiptMeans.AsNoTracking().Where(m => m.ReceiptId == r.Id).OrderBy(m => m.Ordinal).ToListAsync(ct);
        // 2026-11-17 (pedido del dueño): el desglose de cada aplicación sale de la simulación que se confirmó (la operación de caja del recibo; el
        // ordinal es la posición del ítem). Con pagador tercero no se imprime: el producto va enmascarado y sin saldos (FR-177).
        var operacionDeCaja = await db.CashOperations.AsNoTracking().Where(o => o.ReceiptId == r.Id).FirstOrDefaultAsync(ct);
        var itemsDeLaOperacion = operacionDeCaja is null || r.PayerIsThirdParty ? [] : OperacionesDeCaja.Items(operacionDeCaja);
        // 2026-12-20 (pedido del dueño): el renglón dice el nombre del producto. Un recibo anterior que no lo guardó lo pregunta a Cartera al imprimir; si no lo
        // encuentra, cae al texto genérico.
        var nombresConsultados = new Dictionary<Guid, string>();
        var sinNombre = aplicaciones.Where(a => a.ProductName is null && a.ProductPublicId is not null && a.Target is ApplicationTarget.Loan or ApplicationTarget.Account)
            .ToList();
        if (nombres is not null && sinNombre.Count > 0)
        {
            var personas = sinNombre.Select(a => a.BeneficiaryPersonId).Distinct().ToList();
            var publicos = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => personas.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.PublicId, ct);
            nombresConsultados = new Dictionary<Guid, string>(await nombres.NombresAsync(sinNombre.Where(a => publicos.ContainsKey(a.BeneficiaryPersonId))
                .Select(a => new NombresDeProductosDeRecaudo.Producto(a.Target, a.ProductPublicId!.Value, publicos[a.BeneficiaryPersonId])).ToList(), r.ValueDate, ct));
        }
        var productoDe = aplicaciones.ToDictionary(a => a.PublicId, a => a.ProductPublicId);
        var lineas = dto.Applications.Select(a => a with
        {
            ProductName = a.ProductName ?? (productoDe.GetValueOrDefault(a.PublicId) is { } pp ? nombresConsultados.GetValueOrDefault(pp) : null),
        }).Select(a => new LineaDelReciboModel(a.Ordinal, Descripcion(a), a.ProductNumber, a.Amount, a.ModuleVoucherNumber,
            a.Choice switch { 1 => "Reducir el plazo", 2 => "Reducir la cuota", _ => null }, a.AdvanceNoticeAccepted, a.FinalityUntil)
        {
            Breakdown = a.Ordinal >= 1 && a.Ordinal <= itemsDeLaOperacion.Count ? itemsDeLaOperacion[a.Ordinal - 1].Breakdown : null,
            // 2026-12-01 (Caja.RedondeoAlPeso): los centavos que la caja sumó para cobrar el crédito en pesos enteros se leen como tales.
            Modality = a.Target != ApplicationTarget.Loan ? null
                : a.Ordinal >= 1 && a.Ordinal <= itemsDeLaOperacion.Count && itemsDeLaOperacion[a.Ordinal - 1].IsRounding ? "Redondeo al peso"
                : Modalidad(a.LoanModality),
            AdvanceDiscount = a.AdvanceDiscount,
            ConceptDiscount = a.ConceptDiscount, ConceptDiscountOption = a.ConceptDiscountOptionCode,
            ProductName = a.ProductName,
        }).ToList();
        var nombresDeMedios = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(p => medios.Select(m => m.PaymentMeansId).Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var mediosDelDocumento = medios.Select((m, i) => new MedioDelReciboModel(dto.Means[i].MeansCode, m.Amount, m.Reference,
            porciones.Where(p => p.ReceiptMeansId == m.Id)
                .Select(p => (aplicaciones.First(a => a.Id == p.ReceiptApplicationId).Ordinal, p.Amount)).ToList())
        {
            Name = nombresDeMedios.GetValueOrDefault(m.PaymentMeansId),
            Last4 = m.Last4,
        }).ToList();
        var documento = r.PayerIsThirdParty ? null
            : await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => p.Id == r.PayerPersonId).Select(p => p.TaxId).FirstOrDefaultAsync(ct);
        return new ReciboModel(await DocumentosDeCajaDeRecaudo.EmpresaAsync(db, ct), formato, copia, r.Number, r.VerificationCode,
            oficina, punto, caja, cajero, r.ValueDate, r.RegisteredAt, dto.PayerName, efectua, r.PayerIsThirdParty, r.Status == ReceiptState.Voided, r.TotalApplied,
            r.TotalMeans, r.ChangeGiven, origen, lineas, mediosDelDocumento)
        {
            PayerTaxId = documento, TotalDiscount = dto.Applications.Sum(a => (a.AdvanceDiscount ?? 0m) + (a.ConceptDiscount ?? 0m)),
            Notes = r.Notes,
        };
    }

    /// <summary>La modalidad de un pago a crédito en palabras (<c>ModalidadDePago</c>).</summary>
    private static string? Modalidad(int? modalidad) => modalidad switch
    {
        1 => "Cancelación total",
        2 => "Lo vencido y exigible",
        3 => "Cuota del período",
        4 => "Cuotas anticipadas",
        5 => "Abono extraordinario a capital",
        6 => "Cuota específica",
        7 => "Valor libre",
        _ => null,
    };

    /// <summary>2026-12-20 (pedido del dueño): el nombre del producto; sin nombre, el texto genérico del destino en español.</summary>
    private static string Descripcion(AplicacionDelReciboDto a) =>
        NombresDeProductosDeRecaudo.Descripcion(a.Target, a.ProductName, a.ProductNumber, a.MiscConceptCode);
}
