namespace IngenIA365ERP.Shared.Services.Recaudo;

// 2026-11-30 (pedido del dueño): lo que trae la consulta de recibos (/api/receipts/receipts/page|summary|filter-options|{id}/detail). (nuevo)

/// <summary>Los filtros de la consulta de recibos; los nulos no se envían.</summary>
public sealed class FiltroDeRecibos
{
    public DateOnly? Desde { get; set; }
    public DateOnly? Hasta { get; set; }
    public string? Numero { get; set; }
    public Guid? Pagador { get; set; }
    public string? Cajero { get; set; }
    /// <summary>Los códigos de los medios elegidos.</summary>
    public List<string> Medios { get; set; } = [];
    public Guid? Caja { get; set; }
    public int? Canal { get; set; }
    public int? Estado { get; set; }
    public int? Destino { get; set; }
    public string? Producto { get; set; }
    public decimal? ValorDesde { get; set; }
    public decimal? ValorHasta { get; set; }
    public bool ConDescuento { get; set; }
    public string? Orden { get; set; }
    public bool Descendente { get; set; } = true;

    public (string, string?)[] Pares() =>
    [
        ("from", Desde?.ToString("yyyy-MM-dd")), ("to", Hasta?.ToString("yyyy-MM-dd")), ("number", string.IsNullOrWhiteSpace(Numero) ? null : Numero.Trim()),
        ("person", Pagador?.ToString()), ("cashier", string.IsNullOrWhiteSpace(Cajero) ? null : Cajero), ("means", Medios.Count == 0 ? null : string.Join(',', Medios)),
        ("cashBox", Caja?.ToString()), ("channel", Canal?.ToString()), ("status", Estado?.ToString()), ("target", Destino?.ToString()),
        ("product", string.IsNullOrWhiteSpace(Producto) ? null : Producto.Trim()),
        ("minAmount", ValorDesde?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ("maxAmount", ValorHasta?.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("withDiscount", ConDescuento ? "true" : null),
        ("sort", Orden), ("desc", Descendente ? "true" : "false"),
    ];
}

public sealed record FilaDeReciboDto(Guid PublicId, string Number, int Status, int Channel, DateOnly ValueDate, DateTime RegisteredAt, Guid PayerPersonPublicId,
    string PayerName, string? PayerTaxId, bool PayerIsThirdParty, string? Cashier, string? CashBox, string Office, string MeansSummary, string ProductsSummary,
    decimal TotalApplied, decimal Discount, decimal TotalMeans, decimal ChangeGiven)
{
    public decimal Received => TotalMeans - ChangeGiven;
}

public sealed record TotalesDeRecibosDto(int Count, int Voided, decimal TotalApplied, decimal Discount, decimal TotalMeans, decimal ChangeGiven)
{
    public decimal Received => TotalMeans - ChangeGiven;
}

public sealed record PaginaDeRecibosDto(IReadOnlyList<FilaDeReciboDto> Items, int Page, int PageSize, int TotalCount, TotalesDeRecibosDto Totals);

public sealed record GrupoDeRecibosDto(string Key, string Name, int Count, decimal TotalApplied, decimal Discount, decimal Amount);

public sealed record ResumenDeRecibosDto(string GroupBy, IReadOnlyList<GrupoDeRecibosDto> Groups, IReadOnlyList<string> Notes);

public sealed record OpcionDeFiltroDto(string Value, string Name);

public sealed record OpcionesDeFiltroDeRecibosDto(IReadOnlyList<OpcionDeFiltroDto> Cashiers, IReadOnlyList<OpcionDeFiltroDto> Means, IReadOnlyList<OpcionDeFiltroDto> CashBoxes);

public sealed record AnulacionDelReciboDto(string? Number, int Status, string Reason, string? RequestedBy, DateTime RequestedAt, string? DecidedBy, DateTime? DecidedAt,
    string? DecisionReason);

public sealed record ProductoDelReciboDto(int Ordinal, int Target, Guid? ProductPublicId, int Status);

public sealed record LineaDelDocumentoDeReciboDto(int Ordinal, string Description, string? Product, decimal Amount, string? ModuleVoucher, string? Choice,
    bool NoticeAccepted, DateOnly? FinalityUntil, DesgloseDelPagoDto? Breakdown, decimal? AdvanceDiscount, string? Modality,
    decimal? ConceptDiscount = null, string? ConceptDiscountOption = null, string? ProductName = null);

public sealed record MedioDelDocumentoDeReciboDto(string Code, decimal Amount, string? Reference, string? Name, string? Last4);

public sealed record DocumentoDeReciboDto(string Number, string VerificationCode, string Office, string? CollectionPoint, string? CashBox, string? Cashier,
    DateOnly ValueDate, DateTime RegisteredAt, string Payer, string? DeliveredBy, bool PayerIsThirdParty, bool Voided, decimal TotalApplied, decimal TotalMeans,
    decimal ChangeGiven, string? SourceOfFunds, IReadOnlyList<LineaDelDocumentoDeReciboDto> Lines, IReadOnlyList<MedioDelDocumentoDeReciboDto> Means,
    string? PayerTaxId, decimal TotalDiscount, string? Notes = null);

public sealed record DetalleDeReciboDto(Guid PublicId, int Status, int Channel, Guid PayerPersonPublicId, DateOnly ProposedAccountingDate, string? BackdateReason,
    DocumentoDeReciboDto Document, IReadOnlyList<ProductoDelReciboDto> Products, IReadOnlyList<AnulacionDelReciboDto> Voidings);

/// <summary>Los textos de los códigos de la consulta.</summary>
public static class TextosDeRecibos
{
    public static string Canal(int c) => c switch
    {
        1 => "Caja", 2 => "Banco", 3 => "Pagaduría", 4 => "Convenio", 5 => "En línea", 6 => "Contingencia", 7 => "Cruce de anticipo", _ => "—",
    };

    public static string Estado(int e) => e switch { 1 => "Vigente", 2 => "Anulación por aprobar", 3 => "Anulado", _ => "—" };

    public static string EstadoDeAnulacion(int e) => e switch { 1 => "Por aprobar", 2 => "Aplicada", 3 => "Rechazada", _ => "—" };

    public static IReadOnlyList<(int Valor, string Nombre)> Canales { get; } =
        [(1, "Caja"), (2, "Banco"), (3, "Pagaduría"), (4, "Convenio"), (5, "En línea"), (6, "Contingencia"), (7, "Cruce de anticipo")];

    public static IReadOnlyList<(int Valor, string Nombre)> Destinos { get; } =
        [(1, "Crédito"), (2, "Aportes y ahorros"), (3, "Concepto"), (4, "Factura"), (5, "Por aplicar")];
}
