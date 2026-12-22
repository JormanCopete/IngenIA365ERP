using System.Globalization;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.CashDesk;

// 2026-11-30 (pedido del dueño): la consulta de recibos con más filtros (cajero, medio de pago, caja, canal, estado, producto, valor, descuento), paginada
// y con totales, su resumen por cajero, medio, día, caja o canal, la exportación a Excel y PDF con el mismo filtro y el detalle completo de un recibo. El
// filtro vive en un solo sitio, ConsultaDeRecibos.Filtrar: lo que se ve en la pantalla es lo que se descarga. (nuevo)

/// <summary>Los filtros de la consulta de recibos (<c>GET /api/receipts/receipts/page|summary|export</c>). (nuevo)</summary>
public sealed class FiltroDeRecibos
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    /// <summary>El número: exacto, o con ceros a la izquierda («5» encuentra «000005»).</summary>
    public string? Number { get; set; }
    /// <summary>El pagador (<c>COR_People.PublicId</c>).</summary>
    public Guid? Person { get; set; }
    /// <summary>El usuario que hizo el recibo (su nombre de usuario).</summary>
    public string? Cashier { get; set; }
    /// <summary>Los códigos de los medios de pago, separados por coma: el recibo tiene al menos uno.</summary>
    public string? Means { get; set; }
    public Guid? CashBox { get; set; }
    public ReceiptChannel? Channel { get; set; }
    public ReceiptState? Status { get; set; }
    /// <summary>El destino de alguna de sus aplicaciones (crédito, cuenta, concepto, factura, por aplicar).</summary>
    public ApplicationTarget? Target { get; set; }
    /// <summary>Parte del número del producto pagado.</summary>
    public string? Product { get; set; }
    public decimal? MinAmount { get; set; }
    public decimal? MaxAmount { get; set; }
    /// <summary>Sólo los recibos con descuento por pago anticipado.</summary>
    public bool? WithDiscount { get; set; }
    /// <summary><c>number</c>, <c>date</c>, <c>amount</c> o <c>registered</c>; por defecto el más reciente primero.</summary>
    public string? Sort { get; set; }
    public bool? Desc { get; set; }
    public int? Page { get; set; }
    public int? PageSize { get; set; }
    /// <summary>El resumen: <c>cashier</c>, <c>means</c>, <c>day</c>, <c>cashBox</c> o <c>channel</c>.</summary>
    public string? GroupBy { get; set; }
    /// <summary>La exportación: <c>list</c> (un renglón por recibo), <c>detail</c> (productos y medios) o <c>summary</c> (el resumen de <see cref="GroupBy"/>).</summary>
    public string? View { get; set; }
    public string? Format { get; set; }

    /// <summary>Los filtros que vinieron, para la auditoría de la exportación.</summary>
    public object ParaAuditoria() => new
    {
        from = From, to = To, number = Number, person = Person, cashier = Cashier, means = Means, cashBox = CashBox, channel = Channel, status = Status,
        target = Target, product = Product, minAmount = MinAmount, maxAmount = MaxAmount, withDiscount = WithDiscount, groupBy = GroupBy, view = View,
    };
}

/// <summary>Un recibo en la consulta. (nuevo)</summary>
public sealed record FilaDeReciboDto(
    Guid PublicId,
    string Number,
    ReceiptState Status,
    ReceiptChannel Channel,
    DateOnly ValueDate,
    DateTime RegisteredAt,
    Guid PayerPersonPublicId,
    string PayerName,
    string? PayerTaxId,
    bool PayerIsThirdParty,
    string? Cashier,
    string? CashBox,
    string Office,
    string MeansSummary,
    string ProductsSummary,
    decimal TotalApplied,
    decimal Discount,
    decimal TotalMeans,
    decimal ChangeGiven)
{
    /// <summary>Lo que pagó la persona: lo recibido en medios menos las vueltas.</summary>
    public decimal Received => TotalMeans - ChangeGiven;
}

/// <summary>Los totales de lo filtrado: los vigentes suman, los anulados y en anulación sólo se cuentan. (nuevo)</summary>
public sealed record TotalesDeRecibosDto(int Count, int Voided, decimal TotalApplied, decimal Discount, decimal TotalMeans, decimal ChangeGiven)
{
    public decimal Received => TotalMeans - ChangeGiven;
}

public sealed record PaginaDeRecibosDto(IReadOnlyList<FilaDeReciboDto> Items, int Page, int PageSize, int TotalCount, TotalesDeRecibosDto Totals);

/// <summary>Un grupo del resumen. (nuevo)</summary>
public sealed record GrupoDeRecibosDto(string Key, string Name, int Count, decimal TotalApplied, decimal Discount, decimal Amount);

public sealed record ResumenDeRecibosDto(string GroupBy, IReadOnlyList<GrupoDeRecibosDto> Groups, IReadOnlyList<string> Notes);

/// <summary>Las opciones de los filtros: cajeros, medios y cajas al alcance. (nuevo)</summary>
public sealed record OpcionDeFiltroDto(string Value, string Name);

public sealed record OpcionesDeFiltroDeRecibosDto(IReadOnlyList<OpcionDeFiltroDto> Cashiers, IReadOnlyList<OpcionDeFiltroDto> Means, IReadOnlyList<OpcionDeFiltroDto> CashBoxes);

/// <summary>La anulación de un recibo: quién la pidió, el motivo y la decisión. (nuevo)</summary>
public sealed record AnulacionDelReciboDto(string? Number, ReceiptVoidingState Status, string Reason, string? RequestedBy, DateTime RequestedAt, string? DecidedBy,
    DateTime? DecidedAt, string? DecisionReason);

/// <summary>Un producto pagado con lo necesario para abrirlo. (nuevo)</summary>
public sealed record ProductoDelReciboDto(int Ordinal, ApplicationTarget Target, Guid? ProductPublicId, ApplicationState Status);

/// <summary>El recibo completo para la ventana de detalle: el documento y lo que el documento no dice. (nuevo)</summary>
public sealed record DetalleDeReciboDto(
    Guid PublicId,
    ReceiptState Status,
    ReceiptChannel Channel,
    Guid PayerPersonPublicId,
    DateOnly ProposedAccountingDate,
    string? BackdateReason,
    ReciboModel Document,
    IReadOnlyList<ProductoDelReciboDto> Products,
    IReadOnlyList<AnulacionDelReciboDto> Voidings);

/// <summary>El filtro, el armado de las filas y los totales: un solo sitio para la pantalla y la exportación. (nuevo)</summary>
public static class ConsultaDeRecibos
{
    public const int TamanoPorDefecto = 50;
    public const int TamanoMaximo = 200;
    public const int MaximoAExportar = 20_000;

    private static readonly CultureInfo Colombia = FormatoDelProducto.Cultura;

    /// <summary>Un monto como se lee en pantalla: sin decimales si es entero y con sus centavos si los tiene.</summary>
    public static string Monto(decimal v) => v.ToString(v == decimal.Truncate(v) ? "N0" : "N2", Colombia);

    public static string Canal(ReceiptChannel c) => c switch
    {
        ReceiptChannel.CashDesk => "Caja",
        ReceiptChannel.Bank => "Banco",
        ReceiptChannel.Paymaster => "Pagaduría",
        ReceiptChannel.Agreement => "Convenio",
        ReceiptChannel.Online => "En línea",
        ReceiptChannel.Contingency => "Contingencia",
        ReceiptChannel.AdvanceCrossing => "Cruce de anticipo",
        _ => c.ToString(),
    };

    public static string Estado(ReceiptState e) => e switch
    {
        ReceiptState.Valid => "Vigente",
        ReceiptState.VoidPendingApproval => "Anulación por aprobar",
        ReceiptState.Voided => "Anulado",
        _ => e.ToString(),
    };

    public static string Destino(ApplicationTarget t) => t switch
    {
        ApplicationTarget.Loan => "Crédito",
        ApplicationTarget.Account => "Cuenta",
        ApplicationTarget.MiscConcept => "Concepto",
        ApplicationTarget.CommercialReceivable => "Factura",
        ApplicationTarget.PendingApplication => "Por aplicar",
        _ => t.ToString(),
    };

    /// <summary>Los recibos al alcance de la persona que cumplen el filtro, sin ordenar.</summary>
    public static async Task<IQueryable<Receipt>> FiltrarAsync(IApplicationDbContext db, IAlcanceDeRecaudo alcance, FiltroDeRecibos f, CancellationToken ct)
    {
        var q = db.IssuedReceipts.AsNoTracking();
        var mio = await alcance.ObtenerAsync(ct);
        if (!mio.Total)
        {
            var oficinas = mio.Oficinas.ToList();
            var cajas = mio.Cajas.ToList();
            var puntos = mio.Puntos.ToList();
            q = q.Where(r => oficinas.Contains(r.BranchId)
                             || (r.CashBoxId != null && r.CollectionPointId != null && (cajas.Contains(r.CashBoxId.Value) || puntos.Contains(r.CollectionPointId.Value))));
        }

        if (f.From is { } desde) q = q.Where(r => r.ValueDate >= desde);
        if (f.To is { } hasta) q = q.Where(r => r.ValueDate <= hasta);
        if (!string.IsNullOrWhiteSpace(f.Number))
        {
            var numero = f.Number.Trim();
            var conCeros = numero.Length is > 0 and < 6 && numero.All(char.IsDigit) ? numero.PadLeft(6, '0') : numero;
            q = q.Where(r => r.Number == numero || r.Number == conCeros);
        }
        if (f.Person is { } p)
        {
            var persona = await db.People.AsNoTracking().IgnoreQueryFilters().Where(x => x.PublicId == p).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct) ?? -1;
            q = q.Where(r => r.PayerPersonId == persona);
        }
        if (!string.IsNullOrWhiteSpace(f.Cashier))
        {
            // 2026-12-20: el usuario por su clave (lo que manda el selector) o, si se escribe, por correo, usuario o nombre (ClavesDeUsuario).
            var ids = await new IngenIA365ERP.Application.Common.Identidad.ClavesDeUsuario(db).IdsDeFiltroAsync(f.Cashier, ct);
            q = q.Where(r => r.CashierUserId != null && ids.Contains(r.CashierUserId.Value));
        }
        if (!string.IsNullOrWhiteSpace(f.Means))
        {
            var codigos = f.Means.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(c => c.ToUpper()).ToList();
            var medios = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(m => codigos.Contains(m.Code.ToUpper())).Select(m => m.Id).ToListAsync(ct);
            q = q.Where(r => db.ReceiptMeans.Any(m => m.ReceiptId == r.Id && medios.Contains(m.PaymentMeansId)));
        }
        if (f.CashBox is { } c)
        {
            var caja = await db.CashBoxes.AsNoTracking().Where(x => x.PublicId == c).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct) ?? -1;
            q = q.Where(r => r.CashBoxId == caja);
        }
        if (f.Channel is { } canal) q = q.Where(r => r.Channel == canal);
        if (f.Status is { } estado) q = q.Where(r => r.Status == estado);
        if (f.Target is not null || !string.IsNullOrWhiteSpace(f.Product))
        {
            var destino = f.Target;
            var producto = string.IsNullOrWhiteSpace(f.Product) ? null : f.Product.Trim();
            q = q.Where(r => db.ReceiptApplications.Any(a => a.ReceiptId == r.Id && (destino == null || a.Target == destino)
                                                             && (producto == null || (a.ProductNumber != null && a.ProductNumber.Contains(producto)))));
        }
        if (f.MinAmount is { } min) q = q.Where(r => r.TotalApplied >= min);
        if (f.MaxAmount is { } max) q = q.Where(r => r.TotalApplied <= max);
        if (f.WithDiscount == true) q = q.Where(r => db.ReceiptApplications.Any(a => a.ReceiptId == r.Id && a.AdvanceDiscount != null && a.AdvanceDiscount > 0));
        return q;
    }

    public static IQueryable<Receipt> Ordenar(IQueryable<Receipt> q, FiltroDeRecibos f)
    {
        var desc = f.Desc ?? true;
        return (f.Sort?.ToLowerInvariant()) switch
        {
            "number" => desc ? q.OrderByDescending(r => r.Number).ThenByDescending(r => r.Id) : q.OrderBy(r => r.Number).ThenBy(r => r.Id),
            "date" => desc ? q.OrderByDescending(r => r.ValueDate).ThenByDescending(r => r.Id) : q.OrderBy(r => r.ValueDate).ThenBy(r => r.Id),
            "amount" => desc ? q.OrderByDescending(r => r.TotalApplied).ThenByDescending(r => r.Id) : q.OrderBy(r => r.TotalApplied).ThenBy(r => r.Id),
            _ => desc ? q.OrderByDescending(r => r.Id) : q.OrderBy(r => r.Id),
        };
    }

    /// <summary>Las filas de unos recibos ya cargados, con todo lo que se resuelve en lote.</summary>
    public static async Task<IReadOnlyList<FilaDeReciboDto>> FilasAsync(IApplicationDbContext db, IReadOnlyList<Receipt> recibos, CancellationToken ct)
    {
        if (recibos.Count == 0) return [];
        var ids = recibos.Select(r => r.Id).ToList();
        var personas = recibos.Select(r => r.PayerPersonId).Distinct().ToList();
        var gente = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => personas.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var usuarios = recibos.Where(r => r.CashierUserId != null).Select(r => r.CashierUserId!.Value).Distinct().ToList();
        var nombresDeUsuario = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => usuarios.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
        var cajasIds = recibos.Where(r => r.CashBoxId != null).Select(r => r.CashBoxId!.Value).Distinct().ToList();
        var cajas = await db.CashBoxes.AsNoTracking().IgnoreQueryFilters().Where(c => cajasIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Code, ct);
        var oficinasIds = recibos.Select(r => r.BranchId).Distinct().ToList();
        var oficinas = await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => oficinasIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var medios = await (from m in db.ReceiptMeans.AsNoTracking()
                            join p in db.PaymentMeans.AsNoTracking().IgnoreQueryFilters() on m.PaymentMeansId equals p.Id
                            where ids.Contains(m.ReceiptId)
                            orderby m.Ordinal
                            select new { m.ReceiptId, p.Name, m.Amount }).ToListAsync(ct);
        var aplicaciones = await db.ReceiptApplications.AsNoTracking().Where(a => ids.Contains(a.ReceiptId)).OrderBy(a => a.Ordinal)
            .Select(a => new { a.ReceiptId, a.Target, a.ProductNumber, a.ProductName, a.InstallmentNumber, a.MiscConceptId, a.AdvanceDiscount, a.Amount }).ToListAsync(ct);
        var conceptos = await db.MiscConcepts.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Code, ct);
        var mediosPorRecibo = medios.ToLookup(m => m.ReceiptId);
        var aplicacionesPorRecibo = aplicaciones.ToLookup(a => a.ReceiptId);

        return recibos.Select(r =>
        {
            var pagador = gente.GetValueOrDefault(r.PayerPersonId);
            var masked = r.PayerIsThirdParty;
            var losMedios = string.Join(" + ", mediosPorRecibo[r.Id].GroupBy(m => m.Name).Select(g => $"{g.Key} {Monto(g.Sum(x => x.Amount))}"));
            var losProductos = string.Join(" · ", aplicacionesPorRecibo[r.Id].Select(a =>
            {
                // Decisión del dueño del 2026-12-20: el nombre del producto y el número completo, también con pagador tercero.
                var texto = a.Target == ApplicationTarget.MiscConcept && a.MiscConceptId is { } mc
                    ? a.ProductName ?? $"Concepto {conceptos.GetValueOrDefault(mc)}"
                    : $"{a.ProductName ?? Destino(a.Target)} {a.ProductNumber}".Trim();
                return a.InstallmentNumber is { } n ? $"{texto} cuota {n}" : texto;
            }));
            return new FilaDeReciboDto(r.PublicId, r.Number, r.Status, r.Channel, r.ValueDate, r.RegisteredAt, pagador?.PublicId ?? Guid.Empty,
                pagador is null ? "" : OperacionesDeCaja.Nombre(pagador), masked ? null : pagador?.TaxId, r.PayerIsThirdParty,
                r.CashierUserId is { } u ? nombresDeUsuario.GetValueOrDefault(u) : null, r.CashBoxId is { } cb ? cajas.GetValueOrDefault(cb) : null,
                oficinas.GetValueOrDefault(r.BranchId) ?? "", losMedios, losProductos, r.TotalApplied,
                aplicacionesPorRecibo[r.Id].Sum(a => a.AdvanceDiscount ?? 0m), r.TotalMeans, r.ChangeGiven);
        }).ToList();
    }

    /// <summary>Los totales de lo filtrado: suman los vigentes; los anulados y en anulación se cuentan aparte.</summary>
    public static async Task<TotalesDeRecibosDto> TotalesAsync(IApplicationDbContext db, IQueryable<Receipt> q, CancellationToken ct)
    {
        var vigentes = q.Where(r => r.Status == ReceiptState.Valid);
        var suma = await vigentes.GroupBy(_ => 1).Select(g => new
        {
            Count = g.Count(),
            Applied = g.Sum(r => r.TotalApplied),
            Means = g.Sum(r => r.TotalMeans),
            Change = g.Sum(r => r.ChangeGiven),
        }).FirstOrDefaultAsync(ct);
        var otros = await q.CountAsync(r => r.Status != ReceiptState.Valid, ct);
        var ids = vigentes.Select(r => r.Id);
        var descuento = await db.ReceiptApplications.AsNoTracking().Where(a => ids.Contains(a.ReceiptId) && a.AdvanceDiscount != null)
            .SumAsync(a => a.AdvanceDiscount ?? 0m, ct);
        return new TotalesDeRecibosDto(suma?.Count ?? 0, otros, suma?.Applied ?? 0m, descuento, suma?.Means ?? 0m, suma?.Change ?? 0m);
    }

    private sealed record DatoDelResumen(long Id, int? CashierUserId, DateOnly ValueDate, int? CashBoxId, ReceiptChannel Channel, decimal TotalApplied,
        decimal TotalMeans, decimal ChangeGiven);

    /// <summary>El resumen de los vigentes filtrados por cajero, medio, día, caja o canal.</summary>
    public static async Task<Result<ResumenDeRecibosDto>> ResumenAsync(IApplicationDbContext db, IQueryable<Receipt> q, string? agrupar, CancellationToken ct)
    {
        var por = (agrupar ?? "cashier").Trim();
        var vigentes = q.Where(r => r.Status == ReceiptState.Valid);
        if (string.Equals(por, "means", StringComparison.OrdinalIgnoreCase))
        {
            var ids = vigentes.Select(r => r.Id);
            var filas = await (from m in db.ReceiptMeans.AsNoTracking()
                               join p in db.PaymentMeans.AsNoTracking().IgnoreQueryFilters() on m.PaymentMeansId equals p.Id
                               where ids.Contains(m.ReceiptId)
                               select new { p.Code, p.Name, m.ReceiptId, m.Amount }).ToListAsync(ct);
            var vueltas = await vigentes.SumAsync(r => r.ChangeGiven, ct);
            var grupos = filas.GroupBy(f => (f.Code, f.Name)).OrderBy(g => g.Key.Name)
                .Select(g => new GrupoDeRecibosDto(g.Key.Code, g.Key.Name, g.Select(x => x.ReceiptId).Distinct().Count(), 0m, 0m, g.Sum(x => x.Amount))).ToList();
            if (vueltas != 0m) grupos.Add(new GrupoDeRecibosDto("_CHANGE", "Vueltas entregadas", 0, 0m, 0m, -vueltas));
            return Result.Success(new ResumenDeRecibosDto("means", grupos,
                ["Por medio: lo recibido en cada medio. El efectivo incluye lo que se devolvió como vueltas, que va en su propio renglón."]));
        }

        var datos = await vigentes.Select(r => new DatoDelResumen(r.Id, r.CashierUserId, r.ValueDate, r.CashBoxId, r.Channel, r.TotalApplied, r.TotalMeans, r.ChangeGiven))
            .ToListAsync(ct);
        var idsDatos = vigentes.Select(r => r.Id);
        var descuentos = (await db.ReceiptApplications.AsNoTracking().Where(a => idsDatos.Contains(a.ReceiptId) && a.AdvanceDiscount != null)
                .Select(a => new { a.ReceiptId, a.AdvanceDiscount }).ToListAsync(ct))
            .GroupBy(a => a.ReceiptId).ToDictionary(g => g.Key, g => g.Sum(x => x.AdvanceDiscount ?? 0m));
        Func<DatoDelResumen, (string Clave, string Nombre)> clave;
        switch (por.ToLowerInvariant())
        {
            case "cashier":
                var usuarios = datos.Where(d => d.CashierUserId != null).Select(d => d.CashierUserId!.Value).Distinct().ToList();
                var nombres = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => usuarios.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
                clave = d => d.CashierUserId is { } u ? (nombres.GetValueOrDefault(u) ?? "", nombres.GetValueOrDefault(u) ?? "") : ("", "Sin cajero (banco, pagaduría, convenio)");
                break;
            case "day":
                clave = d => (d.ValueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), d.ValueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                break;
            case "cashbox":
                var cajasIds = datos.Where(d => d.CashBoxId != null).Select(d => d.CashBoxId!.Value).Distinct().ToList();
                var cajas = await db.CashBoxes.AsNoTracking().IgnoreQueryFilters().Where(c => cajasIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Code + " · " + c.Name, ct);
                clave = d => d.CashBoxId is { } c ? (c.ToString(CultureInfo.InvariantCulture), cajas.GetValueOrDefault(c) ?? "") : ("", "Sin caja");
                break;
            case "channel":
                clave = d => (((int)d.Channel).ToString(CultureInfo.InvariantCulture), Canal(d.Channel));
                break;
            default:
                return Result.Failure<ResumenDeRecibosDto>(new Error("Receipts.Receipt.GroupByInvalid",
                    $"«{agrupar}» no es un resumen de recibos. Admite: cashier, means, day, cashBox, channel."));
        }
        var lista = datos.Select(d => (Dato: d, Clave: clave(d)))
            .GroupBy(x => x.Clave)
            .Select(g => new GrupoDeRecibosDto(g.Key.Clave, g.Key.Nombre, g.Count(), g.Sum(x => x.Dato.TotalApplied),
                g.Sum(x => descuentos.GetValueOrDefault(x.Dato.Id)), g.Sum(x => x.Dato.TotalMeans - x.Dato.ChangeGiven)))
            .OrderBy(g => g.Name).ToList();
        return Result.Success(new ResumenDeRecibosDto(por, lista, ["Sólo los recibos vigentes. «Valor» es lo recibido en medios menos las vueltas."]));
    }
}

/// <summary><c>GET /api/receipts/receipts/page</c> (<c>Receipts.Receipt.View</c>): una página de recibos con los totales de todo lo filtrado. (nuevo)</summary>
public sealed record ListReceiptsPageQuery(FiltroDeRecibos Filtro) : IRequest<Result<PaginaDeRecibosDto>>;

public sealed class ListReceiptsPageQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance) : IRequestHandler<ListReceiptsPageQuery, Result<PaginaDeRecibosDto>>
{
    public async Task<Result<PaginaDeRecibosDto>> Handle(ListReceiptsPageQuery request, CancellationToken ct)
    {
        var f = request.Filtro;
        var tamano = Math.Clamp(f.PageSize ?? ConsultaDeRecibos.TamanoPorDefecto, 1, ConsultaDeRecibos.TamanoMaximo);
        var pagina = Math.Max(1, f.Page ?? 1);
        var q = await ConsultaDeRecibos.FiltrarAsync(db, alcance, f, ct);
        var total = await q.CountAsync(ct);
        var recibos = await ConsultaDeRecibos.Ordenar(q, f).Skip((pagina - 1) * tamano).Take(tamano).ToListAsync(ct);
        var filas = await ConsultaDeRecibos.FilasAsync(db, recibos, ct);
        var totales = await ConsultaDeRecibos.TotalesAsync(db, q, ct);
        return Result.Success(new PaginaDeRecibosDto(filas, pagina, tamano, total, totales));
    }
}

/// <summary><c>GET /api/receipts/receipts/summary?groupBy=</c> (<c>Receipts.Receipt.View</c>): el resumen de lo filtrado. (nuevo)</summary>
public sealed record GetReceiptsSummaryQuery(FiltroDeRecibos Filtro) : IRequest<Result<ResumenDeRecibosDto>>;

public sealed class GetReceiptsSummaryQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance) : IRequestHandler<GetReceiptsSummaryQuery, Result<ResumenDeRecibosDto>>
{
    public async Task<Result<ResumenDeRecibosDto>> Handle(GetReceiptsSummaryQuery request, CancellationToken ct) =>
        await ConsultaDeRecibos.ResumenAsync(db, await ConsultaDeRecibos.FiltrarAsync(db, alcance, request.Filtro, ct), request.Filtro.GroupBy, ct);
}

/// <summary>
/// <c>GET /api/receipts/receipts/export?view=list|detail|summary&amp;format=xlsx|pdf</c> (<c>Receipts.Receipt.View</c> y <c>Receipts.Reports.Export</c>): lo
/// filtrado como tabla, hasta <see cref="ConsultaDeRecibos.MaximoAExportar"/> recibos. (nuevo)
/// </summary>
public sealed record ExportReceiptsQuery(FiltroDeRecibos Filtro) : IRequest<Result<TablaExportable>>;

public sealed class ExportReceiptsQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance) : IRequestHandler<ExportReceiptsQuery, Result<TablaExportable>>
{
    public async Task<Result<TablaExportable>> Handle(ExportReceiptsQuery request, CancellationToken ct)
    {
        var f = request.Filtro;
        var q = await ConsultaDeRecibos.FiltrarAsync(db, alcance, f, ct);
        var subtitulo = Subtitulo(f);
        var vista = (f.View ?? "list").Trim().ToLowerInvariant();
        if (vista == "summary")
        {
            var resumen = await ConsultaDeRecibos.ResumenAsync(db, q, f.GroupBy, ct);
            if (resumen.IsFailure) return Result.Failure<TablaExportable>(resumen.Error);
            var esMedio = resumen.Value.GroupBy == "means";
            var columnas = esMedio
                ? new List<ColumnaExportable> { new("Medio"), new("Recibos", TipoDeColumna.Entero), new("Valor", TipoDeColumna.Moneda) }
                : [new("Grupo"), new("Recibos", TipoDeColumna.Entero), new("Aplicado", TipoDeColumna.Moneda), new("Descuento", TipoDeColumna.Moneda), new("Recibido", TipoDeColumna.Moneda)];
            var filas = resumen.Value.Groups.Select(g => new FilaExportable(esMedio
                ? [g.Name, g.Count, g.Amount]
                : [g.Name, g.Count, g.TotalApplied, g.Discount, g.Amount])).ToList();
            var totales = new FilaExportable(esMedio
                ? ["Total", resumen.Value.Groups.Sum(g => g.Count), resumen.Value.Groups.Sum(g => g.Amount)]
                : ["Total", resumen.Value.Groups.Sum(g => g.Count), resumen.Value.Groups.Sum(g => g.TotalApplied), resumen.Value.Groups.Sum(g => g.Discount),
                    resumen.Value.Groups.Sum(g => g.Amount)]);
            return Result.Success(new TablaExportable($"Resumen de recibos por {NombreDelResumen(resumen.Value.GroupBy)}", subtitulo, columnas, filas, totales,
                resumen.Value.Notes));
        }

        var total = await q.CountAsync(ct);
        var recibos = await ConsultaDeRecibos.Ordenar(q, f).Take(ConsultaDeRecibos.MaximoAExportar).ToListAsync(ct);
        var notas = new List<string>();
        if (total > recibos.Count) notas.Add($"Se exportaron {recibos.Count:N0} de {total:N0} recibos: acote el filtro para traer el resto.");
        notas.Add("Los totales suman sólo los recibos vigentes.");
        var lineas = new List<FilaDeReciboDto>();
        foreach (var tanda in recibos.Chunk(500)) lineas.AddRange(await ConsultaDeRecibos.FilasAsync(db, tanda, ct));

        if (vista == "detail") return Result.Success(await DetalleAsync(lineas, recibos, subtitulo, notas, ct));

        var cols = new List<ColumnaExportable>
        {
            new("Número"), new("Fecha valor", TipoDeColumna.Fecha), new("Registrado"), new("Pagador"), new("Documento"), new("Cajero"), new("Caja"),
            new("Oficina"), new("Canal"), new("Medios"), new("Productos"), new("Aplicado", TipoDeColumna.Moneda), new("Descuento", TipoDeColumna.Moneda),
            new("Recibido", TipoDeColumna.Moneda), new("Vueltas", TipoDeColumna.Moneda), new("Estado"),
        };
        var rows = lineas.Select(l => new FilaExportable([l.Number, l.ValueDate, l.RegisteredAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            l.PayerName + (l.PayerIsThirdParty ? " (tercero)" : ""), l.PayerTaxId, l.Cashier, l.CashBox, l.Office, ConsultaDeRecibos.Canal(l.Channel), l.MeansSummary,
            l.ProductsSummary, l.TotalApplied, l.Discount, l.Received, l.ChangeGiven, ConsultaDeRecibos.Estado(l.Status)], Resaltada: l.Status != ReceiptState.Valid)).ToList();
        var vig = lineas.Where(l => l.Status == ReceiptState.Valid).ToList();
        var tot = new FilaExportable(["Total", null, null, $"{vig.Count:N0} vigentes", null, null, null, null, null, null, null, vig.Sum(l => l.TotalApplied),
            vig.Sum(l => l.Discount), vig.Sum(l => l.Received), vig.Sum(l => l.ChangeGiven), null]);
        return Result.Success(new TablaExportable("Recibos", subtitulo, cols, rows, tot, notas));
    }

    private async Task<TablaExportable> DetalleAsync(List<FilaDeReciboDto> lineas, IReadOnlyList<Receipt> recibos, string subtitulo, List<string> notas, CancellationToken ct)
    {
        var porId = recibos.ToDictionary(r => r.Id);
        var ids = recibos.Select(r => r.Id).ToList();
        var aplicaciones = new List<ReceiptApplication>();
        var medios = new List<(long ReceiptId, int Ordinal, string Nombre, decimal Valor, string? Referencia, string? Last4)>();
        foreach (var tanda in ids.Chunk(1000))
        {
            var t = tanda.ToList();
            aplicaciones.AddRange(await db.ReceiptApplications.AsNoTracking().Where(a => t.Contains(a.ReceiptId)).ToListAsync(ct));
            medios.AddRange((await (from m in db.ReceiptMeans.AsNoTracking()
                                    join p in db.PaymentMeans.AsNoTracking().IgnoreQueryFilters() on m.PaymentMeansId equals p.Id
                                    where t.Contains(m.ReceiptId)
                                    select new { m.ReceiptId, m.Ordinal, p.Name, m.Amount, m.Reference, m.Last4 }).ToListAsync(ct))
                .Select(m => (m.ReceiptId, m.Ordinal, m.Name, m.Amount, m.Reference, m.Last4)));
        }
        var conceptos = await db.MiscConcepts.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Code, ct);
        var aplicacionesPorRecibo = aplicaciones.ToLookup(a => a.ReceiptId);
        var mediosPorRecibo = medios.ToLookup(m => m.ReceiptId);
        var porPublico = recibos.ToDictionary(r => r.PublicId, r => r.Id);
        var cols = new List<ColumnaExportable>
        {
            new("Número"), new("Fecha valor", TipoDeColumna.Fecha), new("Pagador"), new("Cajero"), new("Estado"), new("Renglón"), new("Descripción"),
            new("Comprobante / referencia"), new("Valor", TipoDeColumna.Moneda), new("Descuento", TipoDeColumna.Moneda),
        };
        var filas = new List<FilaExportable>();
        foreach (var l in lineas)
        {
            var id = porPublico[l.PublicId];
            var resaltar = l.Status != ReceiptState.Valid;
            foreach (var a in aplicacionesPorRecibo[id].OrderBy(a => a.Ordinal))
            {
                // Decisión del dueño del 2026-12-20: el nombre del producto y el número completo, también con pagador tercero.
                var texto = a.Target == ApplicationTarget.MiscConcept && a.MiscConceptId is { } mc
                    ? a.ProductName ?? $"Concepto {conceptos.GetValueOrDefault(mc)}"
                    : $"{a.ProductName ?? ConsultaDeRecibos.Destino(a.Target)} {a.ProductNumber}{(a.InstallmentNumber is { } n ? $" cuota {n}" : "")}".Trim();
                filas.Add(new FilaExportable([l.Number, l.ValueDate, l.PayerName, l.Cashier, ConsultaDeRecibos.Estado(l.Status), "Producto", texto,
                    a.ModuleVoucherNumber, a.Amount, a.AdvanceDiscount ?? 0m], Resaltada: resaltar));
            }
            foreach (var m in mediosPorRecibo[id].OrderBy(m => m.Ordinal))
                filas.Add(new FilaExportable([l.Number, l.ValueDate, l.PayerName, l.Cashier, ConsultaDeRecibos.Estado(l.Status), "Medio",
                    m.Nombre + (string.IsNullOrEmpty(m.Last4) ? "" : $" ****{m.Last4}"), m.Referencia, m.Valor, null], Resaltada: resaltar));
            if (l.ChangeGiven != 0m)
                filas.Add(new FilaExportable([l.Number, l.ValueDate, l.PayerName, l.Cashier, ConsultaDeRecibos.Estado(l.Status), "Vueltas", "Vueltas entregadas", null,
                    -l.ChangeGiven, null], Resaltada: resaltar));
        }
        notas.Add("Un renglón por producto pagado y por medio de pago de cada recibo.");
        return new TablaExportable("Recibos con su detalle", subtitulo, cols, filas, null, notas);
    }

    private static string NombreDelResumen(string g) => g switch
    {
        "means" => "medio de pago",
        "day" => "día",
        "cashBox" or "cashbox" => "caja",
        "channel" => "canal",
        _ => "cajero",
    };

    private static string Subtitulo(FiltroDeRecibos f)
    {
        var partes = new List<string>();
        if (f.From is not null || f.To is not null) partes.Add($"Fecha valor {f.From?.ToString("yyyy-MM-dd") ?? "…"} a {f.To?.ToString("yyyy-MM-dd") ?? "…"}");
        if (!string.IsNullOrWhiteSpace(f.Number)) partes.Add($"número {f.Number}");
        if (!string.IsNullOrWhiteSpace(f.Cashier)) partes.Add($"cajero {f.Cashier}");
        if (!string.IsNullOrWhiteSpace(f.Means)) partes.Add($"medios {f.Means}");
        if (f.Channel is { } c) partes.Add($"canal {ConsultaDeRecibos.Canal(c)}");
        if (f.Status is { } s) partes.Add(ConsultaDeRecibos.Estado(s).ToLowerInvariant());
        if (f.Target is { } t) partes.Add($"destino {ConsultaDeRecibos.Destino(t).ToLowerInvariant()}");
        if (!string.IsNullOrWhiteSpace(f.Product)) partes.Add($"producto {f.Product}");
        if (f.MinAmount is not null || f.MaxAmount is not null) partes.Add($"valor {f.MinAmount?.ToString("N0") ?? "…"} a {f.MaxAmount?.ToString("N0") ?? "…"}");
        if (f.WithDiscount == true) partes.Add("con descuento por anticipo");
        return partes.Count == 0 ? "Todos los recibos al alcance" : string.Join(" · ", partes);
    }
}

/// <summary><c>GET /api/receipts/receipts/filter-options</c> (<c>Receipts.Receipt.View</c>): cajeros, medios y cajas para los filtros. (nuevo)</summary>
public sealed record GetReceiptFilterOptionsQuery : IRequest<Result<OpcionesDeFiltroDeRecibosDto>>;

public sealed class GetReceiptFilterOptionsQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance)
    : IRequestHandler<GetReceiptFilterOptionsQuery, Result<OpcionesDeFiltroDeRecibosDto>>
{
    public async Task<Result<OpcionesDeFiltroDeRecibosDto>> Handle(GetReceiptFilterOptionsQuery request, CancellationToken ct)
    {
        var mio = await alcance.ObtenerAsync(ct);
        var usuarios = await db.IssuedReceipts.AsNoTracking().Where(r => r.CashierUserId != null).Select(r => r.CashierUserId!.Value).Distinct().ToListAsync(ct);
        // 2026-12-20: el cajero se lee con su nombre y apellido y viaja su clave (el correo; sin correo, el usuario del documento).
        var cajeros = (await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => usuarios.Contains(u.Id))
                .Select(u => new { u.Email, u.Username, Nombre = u.Person != null ? u.Person.FirstName : null, Apellido = u.Person != null ? u.Person.LastName : null })
                .ToListAsync(ct))
            .Select(u => new { Clave = IngenIA365ERP.Application.Common.Identidad.ClavesDeUsuario.Clave(u.Email, u.Username), Texto = IngenIA365ERP.Application.Common.Identidad.ClavesDeUsuario.NombreYApellido(u.Nombre, u.Apellido) })
            .Select(u => new OpcionDeFiltroDto(u.Clave, u.Texto.Length > 0 ? u.Texto : u.Clave))
            .OrderBy(o => o.Name, StringComparer.Create(FormatoDelProducto.Cultura, true)).ToList();
        var mediosUsados = await db.ReceiptMeans.AsNoTracking().Select(m => m.PaymentMeansId).Distinct().ToListAsync(ct);
        var medios = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(m => mediosUsados.Contains(m.Id)).OrderBy(m => m.Name)
            .Select(m => new OpcionDeFiltroDto(m.Code, m.Name + " (" + m.Code + ")")).ToListAsync(ct);
        var cajas = (await db.CashBoxes.AsNoTracking().OrderBy(c => c.Code).Select(c => new { c.Id, c.PublicId, c.Code, c.Name, c.CollectionPointId }).ToListAsync(ct))
            .Where(c => mio.IncluyeCaja(c.Id, c.CollectionPointId))
            .Select(c => new OpcionDeFiltroDto(c.PublicId.ToString(), $"{c.Code} · {c.Name}")).ToList();
        return Result.Success(new OpcionesDeFiltroDeRecibosDto(cajeros, medios, cajas));
    }
}

/// <summary><c>GET /api/receipts/receipts/{id}/detail</c> (<c>Receipts.Receipt.View</c>): el recibo completo para la ventana de detalle. (nuevo)</summary>
public sealed record GetReceiptDetailQuery(Guid PublicId) : IRequest<Result<DetalleDeReciboDto>>;

public sealed class GetReceiptDetailQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, IngenIA365ERP.Application.Common.Impresos.UsuarioEnImpresos? usuarios = null,
    NombresDeProductosDeRecaudo? nombresDeProductos = null)
    : IRequestHandler<GetReceiptDetailQuery, Result<DetalleDeReciboDto>>
{
    public async Task<Result<DetalleDeReciboDto>> Handle(GetReceiptDetailQuery request, CancellationToken ct)
    {
        var r = await RecibosDeCaja.VisibleAsync(db, alcance, request.PublicId, ct);
        if (r is null) return Result.Failure<DetalleDeReciboDto>(ErroresDeRecaudo.NoEncontrado("El recibo"));
        var documento = await GetReceiptDocumentQueryHandler.ModeloAsync(db, r, FormatoDeRecibo.Letter, false, ct, usuarios, nombresDeProductos);
        var pagador = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => p.Id == r.PayerPersonId).Select(p => p.PublicId).FirstAsync(ct);
        var productos = await db.ReceiptApplications.AsNoTracking().Where(a => a.ReceiptId == r.Id).OrderBy(a => a.Ordinal)
            .Select(a => new ProductoDelReciboDto(a.Ordinal, a.Target, a.ProductPublicId, a.Status)).ToListAsync(ct);
        if (r.PayerIsThirdParty) productos = productos.Select(p => p with { ProductPublicId = null }).ToList();
        var anulaciones = await db.ReceiptVoidings.AsNoTracking().Where(v => v.ReceiptId == r.Id).OrderBy(v => v.RequestedAt).ToListAsync(ct);
        var ids = anulaciones.Select(v => v.RequestedByUserId).Concat(anulaciones.Where(v => v.ApprovedByUserId != null).Select(v => v.ApprovedByUserId!.Value))
            .Distinct().ToList();
        var nombres = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
        var lasAnulaciones = anulaciones.Select(v => new AnulacionDelReciboDto(v.Number, v.Status, v.Reason, nombres.GetValueOrDefault(v.RequestedByUserId),
            v.RequestedAt, v.ApprovedByUserId is { } a ? nombres.GetValueOrDefault(a) : null, v.DecidedAt, v.DecisionReason)).ToList();
        return Result.Success(new DetalleDeReciboDto(r.PublicId, r.Status, r.Channel, pagador, r.ProposedAccountingDate, r.BackdatedReason, documento, productos,
            lasAnulaciones));
    }
}
