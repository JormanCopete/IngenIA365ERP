namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>El comprobante de un hecho de Cartera (feature 039). <c>State</c>: 1 en un comprobante, 2 pendiente, 3 no lleva.</summary>
public sealed record ComprobanteContableDelMovimientoDto(Guid MessagePublicId, int State, Guid? DocumentPublicId = null, string? Number = null, DateOnly? Date = null,
    int? DocumentStatus = null, string? Reason = null, bool CanOpen = false)
{
    public const int EnComprobante = 1;
    public const int Pendiente = 2;
    public const int NoAplica = 3;

    /// <summary>El comprobante está reversado (<c>DocumentStatus.Reversed</c>).</summary>
    public bool Anulado => DocumentStatus == 3;
}

/// <summary>Una línea del comprobante; <c>IsOwn</c>, de lo que se está consultando.</summary>
public sealed record LineaDeComprobanteDeMovimientoDto(int LineNumber, string AccountCode, string AccountName, string? ThirdParty, string? ThirdPartyDocument,
    string? CrossDocument, string? Description, decimal Debit, decimal Credit, bool IsOwn);

/// <summary>El comprobante con una página de sus líneas. <c>OwnBy</c>: <c>Product</c>, <c>Person</c> o nulo si ninguna línea es de lo consultado.</summary>
public sealed record DetalleDeComprobanteDeMovimientoDto(Guid DocumentPublicId, string Number, DateOnly Date, int Status, string? Description, int AllLines,
    int OwnLines, string? OwnBy, bool OnlyOwn, decimal Debit, decimal Credit,
    IngenIA365ERP.Shared.Services.Inventario.PaginaDeInventarioDto<LineaDeComprobanteDeMovimientoDto> Lines);
