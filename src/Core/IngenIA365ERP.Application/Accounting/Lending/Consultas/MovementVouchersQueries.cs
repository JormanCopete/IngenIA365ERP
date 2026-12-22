using FluentValidation;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Paging;
using IngenIA365ERP.Application.Core.People.Services;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Integration;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Lending.Consultas;

/// <summary>En qué quedó contablemente un movimiento de Cartera, visto desde Contabilidad.</summary>
public enum MovementVoucherState
{
    /// <summary>Está en un comprobante.</summary>
    Posted = 1,

    /// <summary>El hecho espera que Contabilidad lo tome (o fue rechazado y espera corrección).</summary>
    Pending = 2,

    /// <summary>No lleva comprobante: informativo, sin valor, las mismas cuentas a los dos lados, o no pasa a Contabilidad.</summary>
    NotApplicable = 3,
}

/// <summary>
/// El comprobante de un hecho de Cartera (feature 039, B2). <see cref="Reason"/>: por qué no lleva comprobante (<c>Informational</c>,
/// <c>ZeroValue</c>, <c>SameAccounts</c>, <c>NotSent</c>) o por qué sigue pendiente (<c>Rejected</c>). <see cref="CanOpen"/>: quien consulta
/// puede ver sus líneas (permiso contable y al menos una línea en su alcance de sucursal).
/// </summary>
public sealed record MovementVoucherDto(
    Guid MessagePublicId,
    MovementVoucherState State,
    Guid? DocumentPublicId = null,
    string? Number = null,
    DateOnly? Date = null,
    DocumentStatus? DocumentStatus = null,
    string? Reason = null,
    bool CanOpen = false);

/// <summary>
/// Feature 039 (B2, pedido del dueño): el comprobante de cada movimiento del estado de cuenta, de una sola vez. Cartera no conoce Contabilidad:
/// la pantalla lee los movimientos en Cartera y pregunta aquí por sus mensajes. El mensaje es la única llave que sirve para todos los casos
/// —una operación, un recibo en un solo comprobante, la causación y los cierres en lote, los reversos con su propio mensaje, los aportes y
/// ahorros—, porque el recibo del consumidor (<see cref="LendingPosting"/>) guarda una fila por mensaje aunque varios compartan comprobante.
/// Un mensaje que no existe no sale en la respuesta.
/// </summary>
public sealed record GetMovementVouchersQuery(IReadOnlyList<Guid> MessagePublicIds) : IRequest<Result<IReadOnlyList<MovementVoucherDto>>>
{
    public const int MaximoDeMensajes = 1000;
}

public sealed class GetMovementVouchersQueryValidator : AbstractValidator<GetMovementVouchersQuery>
{
    public GetMovementVouchersQueryValidator()
    {
        RuleFor(x => x.MessagePublicIds).NotNull();
        RuleFor(x => x.MessagePublicIds.Count).LessThanOrEqualTo(GetMovementVouchersQuery.MaximoDeMensajes)
            .When(x => x.MessagePublicIds is not null)
            .WithMessage($"Se consultan a lo sumo {GetMovementVouchersQuery.MaximoDeMensajes} movimientos a la vez.");
    }
}

public sealed class GetMovementVouchersQueryHandler(IApplicationDbContext db, IUserBranchScope alcance, IPermissionChecker permisos)
    : IRequestHandler<GetMovementVouchersQuery, Result<IReadOnlyList<MovementVoucherDto>>>
{
    /// <summary>Con cualquiera de los dos se ven las líneas de un comprobante: el libro auxiliar y la pantalla de comprobantes.</summary>
    public static readonly string[] PermisosDelDetalle = ["Accounting.Reports.View", "Accounting.Vouchers.View"];

    public async Task<Result<IReadOnlyList<MovementVoucherDto>>> Handle(GetMovementVouchersQuery request, CancellationToken ct)
    {
        var ids = request.MessagePublicIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0) return Result.Success<IReadOnlyList<MovementVoucherDto>>([]);

        var recibos = await db.LendingPostings.AsNoTracking()
            .Where(p => !p.IsDeleted && ids.Contains(p.MessagePublicId))
            .Select(p => new
            {
                p.MessagePublicId, p.NoVoucherReason, p.AccountingDocumentId,
                Documento = p.AccountingDocument == null
                    ? null
                    : new { p.AccountingDocument.PublicId, Tipo = p.AccountingDocument.VoucherType!.Code, p.AccountingDocument.Number, p.AccountingDocument.Date, p.AccountingDocument.Status },
            })
            .ToListAsync(ct);
        var visibles = await VisiblesAsync(recibos.Where(r => r.AccountingDocumentId is not null).Select(r => r.AccountingDocumentId!.Value).Distinct().ToList(), ct);

        var respuesta = recibos.Select(r => r.Documento is { } d
            ? new MovementVoucherDto(r.MessagePublicId, MovementVoucherState.Posted, d.PublicId, $"{d.Tipo}-{d.Number}", d.Date, d.Status,
                CanOpen: visibles.Contains(r.AccountingDocumentId!.Value))
            : new MovementVoucherDto(r.MessagePublicId, MovementVoucherState.NotApplicable, Reason: r.NoVoucherReason)).ToList();

        // Lo que Contabilidad no ha tomado: lo dice la entrega del mensaje. Sin entrega para Contabilidad, el hecho no pasa.
        var tomados = recibos.Select(r => r.MessagePublicId).ToHashSet();
        var faltan = ids.Where(id => !tomados.Contains(id)).ToList();
        if (faltan.Count == 0) return Result.Success<IReadOnlyList<MovementVoucherDto>>(respuesta);
        var mensajes = await db.IntegrationMessages.AsNoTracking().Where(m => faltan.Contains(m.PublicId)).Select(m => new { m.Id, m.PublicId }).ToListAsync(ct);
        var internos = mensajes.Select(m => m.Id).ToList();
        var entregas = (await db.IntegrationMessageDeliveries.AsNoTracking()
                .Where(e => !e.IsDeleted && e.Destination == IntegrationDestinations.Accounting && internos.Contains(e.MessageId))
                .Select(e => new { e.MessageId, e.Status })
                .ToListAsync(ct))
            .GroupBy(e => e.MessageId).ToDictionary(g => g.Key, g => g.First().Status);
        respuesta.AddRange(mensajes.Select(m => entregas.TryGetValue(m.Id, out var estado) && estado is not (DeliveryStatus.NotApplicable or DeliveryStatus.Processed)
            ? new MovementVoucherDto(m.PublicId, MovementVoucherState.Pending,
                Reason: estado is DeliveryStatus.Rejected or DeliveryStatus.ValidationFailed ? "Rejected" : null)
            : new MovementVoucherDto(m.PublicId, MovementVoucherState.NotApplicable, Reason: "NotSent")));
        return Result.Success<IReadOnlyList<MovementVoucherDto>>(respuesta);
    }

    /// <summary>Los comprobantes cuyas líneas puede ver quien consulta: con un permiso del detalle y, si su alcance es limitado, con alguna línea en él.</summary>
    private async Task<HashSet<long>> VisiblesAsync(List<long> documentos, CancellationToken ct)
    {
        if (documentos.Count == 0) return [];
        var puede = false;
        foreach (var permiso in PermisosDelDetalle) puede = puede || await permisos.HasPermissionAsync(permiso, ct);
        if (!puede) return [];
        var a = await alcance.ObtenerAsync(ct);
        if (!a.Restringido) return [.. documentos];
        var sucursales = a.Sucursales.ToList();
        return [.. await db.JournalEntries.AsNoTracking().Where(e => documentos.Contains(e.DocumentId) && sucursales.Contains(e.BranchId))
            .Select(e => e.DocumentId).Distinct().ToListAsync(ct)];
    }
}

/// <summary>Una línea del comprobante; <see cref="IsOwn"/>, es del producto (o de la persona) que se está consultando.</summary>
public sealed record MovementVoucherLineDto(
    int LineNumber,
    string AccountCode,
    string AccountName,
    string? ThirdParty,
    string? ThirdPartyDocument,
    string? CrossDocument,
    string? Description,
    decimal Debit,
    decimal Credit,
    bool IsOwn);

/// <summary>
/// El comprobante con sus líneas. <see cref="OwnLines"/>: cuántas son de lo consultado, y <see cref="OwnBy"/> cómo se reconocieron
/// (<c>Product</c>, por el documento cruce; <c>Person</c>, por el tercero; nulo, ninguna: en un comprobante masivo la cuenta que no exige
/// tercero ni cruce va sumada). Los totales son los de las líneas que se muestran, en el alcance de quien consulta.
/// </summary>
public sealed record MovementVoucherDetailDto(
    Guid DocumentPublicId,
    string Number,
    DateOnly Date,
    DocumentStatus Status,
    string? Description,
    int AllLines,
    int OwnLines,
    string? OwnBy,
    bool OnlyOwn,
    decimal Debit,
    decimal Credit,
    PagedResult<MovementVoucherLineDto> Lines);

/// <summary>
/// Feature 039 (B2): las líneas de un comprobante para la ventana del estado de cuenta, por páginas porque uno masivo (la causación de un día)
/// lleva las de todos los créditos. <see cref="OnlyOwn"/> nulo: sólo las de lo consultado, si las hay. Con el alcance de sucursal de quien
/// consulta; un comprobante sin ninguna línea en su alcance responde como inexistente.
/// </summary>
public sealed record GetMovementVoucherDetailQuery(
    Guid DocumentPublicId,
    string? ProductNumber = null,
    Guid? PersonPublicId = null,
    bool? OnlyOwn = null,
    PageRequest? Pagina = null) : IRequest<Result<MovementVoucherDetailDto>>;

public sealed class GetMovementVoucherDetailQueryValidator : AbstractValidator<GetMovementVoucherDetailQuery>
{
    public GetMovementVoucherDetailQueryValidator() => RuleFor(x => x.DocumentPublicId).NotEmpty();
}

public sealed class GetMovementVoucherDetailQueryHandler(IApplicationDbContext db, IUserBranchScope alcance)
    : IRequestHandler<GetMovementVoucherDetailQuery, Result<MovementVoucherDetailDto>>
{
    public async Task<Result<MovementVoucherDetailDto>> Handle(GetMovementVoucherDetailQuery request, CancellationToken ct)
    {
        var doc = await db.AccountingDocuments.AsNoTracking().Where(d => d.PublicId == request.DocumentPublicId)
            .Select(d => new { d.Id, d.PublicId, Tipo = d.VoucherType!.Code, d.Number, d.Date, d.Status, d.Description }).FirstOrDefaultAsync(ct);
        if (doc is null) return Result.Failure<MovementVoucherDetailDto>(AccountingErrors.DocumentNotFound);

        var todas = db.JournalEntries.AsNoTracking().Where(e => e.DocumentId == doc.Id && e.IsPosted);
        var a = await alcance.ObtenerAsync(ct);
        if (a.Restringido)
        {
            var sucursales = a.Sucursales.ToList();
            todas = todas.Where(e => sucursales.Contains(e.BranchId));
        }
        var total = await todas.CountAsync(ct);
        if (total == 0) return Result.Failure<MovementVoucherDetailDto>(AccountingErrors.DocumentNotFound);

        // Primero por el documento cruce, que es el número del crédito o de la cuenta; si la cuenta contable no lo pide, por el tercero.
        var numero = string.IsNullOrWhiteSpace(request.ProductNumber) ? null : request.ProductNumber.Trim();
        var propias = 0;
        string? por = null;
        var suyas = todas;
        if (numero is not null)
        {
            suyas = todas.Where(e => e.CrossDocumentNumber == numero);
            propias = await suyas.CountAsync(ct);
            if (propias > 0) por = "Product";
        }
        if (propias == 0 && request.PersonPublicId is { } persona)
        {
            suyas = todas.Where(e => e.Person != null && e.Person.PublicId == persona);
            propias = await suyas.CountAsync(ct);
            if (propias > 0) por = "Person";
        }

        var soloSuyas = propias > 0 && (request.OnlyOwn ?? true);
        var mostradas = soloSuyas ? suyas : todas;
        var debito = await mostradas.SumAsync(e => e.Debit, ct);
        var credito = await mostradas.SumAsync(e => e.Credit, ct);

        var pagina = request.Pagina ?? new PageRequest();
        var filas = await mostradas.OrderBy(e => e.LineNumber).ThenBy(e => e.Id)
            .Skip((pagina.SafePage - 1) * pagina.SafePageSize).Take(pagina.SafePageSize)
            .Select(e => new
            {
                e.LineNumber, Codigo = e.Account!.Code, Nombre = e.Account!.Name,
                Persona = e.Person == null
                    ? null
                    : new { e.Person.PublicId, e.Person.TaxId, e.Person.FirstName, e.Person.OtherNames, e.Person.LastName, e.Person.SecondLastName, e.Person.BusinessName },
                Cruce = e.CrossDocumentType == null ? null : e.CrossDocumentType.Code, e.CrossDocumentNumber, e.Description, e.Debit, e.Credit,
            })
            .ToListAsync(ct);
        var lineas = filas.Select(l => new MovementVoucherLineDto(l.LineNumber, l.Codigo, l.Nombre,
            l.Persona is { } p ? PersonFactory.NombreVisible(p.FirstName, p.OtherNames, p.LastName, p.SecondLastName, p.BusinessName) : null, l.Persona?.TaxId,
            l.CrossDocumentNumber is null ? null : string.Join(" ", new[] { l.Cruce, l.CrossDocumentNumber }.Where(s => !string.IsNullOrWhiteSpace(s))),
            l.Description, l.Debit, l.Credit,
            por switch { "Product" => l.CrossDocumentNumber == numero, "Person" => l.Persona?.PublicId == request.PersonPublicId, _ => false })).ToList();

        return Result.Success(new MovementVoucherDetailDto(doc.PublicId, $"{doc.Tipo}-{doc.Number}", doc.Date, doc.Status, doc.Description, total, propias, por,
            soloSuyas, debito, credito, new PagedResult<MovementVoucherLineDto>(lineas, pagina.SafePage, pagina.SafePageSize, soloSuyas ? propias : total)));
    }
}
