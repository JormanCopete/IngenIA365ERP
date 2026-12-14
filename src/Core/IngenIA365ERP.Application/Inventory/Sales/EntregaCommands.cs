using FluentValidation;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Notifications;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Attachments.Common;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.ElectronicInvoicing;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Application.Inventory.Integration;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Pos;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Inventory.Documents;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Sales;

/// <summary>
/// La representación en carta (PDF) de un comprobante no electrónico (feature 012, I3, T607; §20.3). La implementa la API con
/// <c>SalesDocumentReport</c> (QuestPDF, T626): Application no conoce QuestPDF. Sin implementación registrada, la carta y el correo
/// responden <c>Inventory.Document.RepresentationUnavailable</c>. (nuevo)
/// </summary>
public interface IRepresentacionDeVentaEnPdf
{
    Task<byte[]> GenerarAsync(TicketDto modelo, CancellationToken ct);
}

/// <summary>Lo que devuelve la entrega o la reimpresión: la tirilla, o el PDF de la carta, y si salió el correo. (nuevo)</summary>
public sealed record EntregaDto(Guid DocumentPublicId, CashRegisterPrintFormat Format, bool Copy, TicketDto? Ticket, byte[]? Pdf, string? FileName, bool EmailSent,
    EnlaceDeDescargaDto? Link = null)
{
    /// <summary>2026-12-12: la tirilla salió sin código único porque la espera se cumplió antes de la validación (la entrega sigue abierta).</summary>
    public bool PendingValidation { get; init; }

    /// <summary>2026-12-12: cuánto se esperó la validación (sólo con <c>waitForValidation</c>).</summary>
    public long? WaitedMs { get; init; }
}

/// <summary>
/// La <b>primera</b> entrega de una venta confirmada (<c>POST /api/inventory/sales/documents/{id}/deliver</c>, §20.3), sin la marca
/// «COPIA» y auditada como <c>Inventory.Document.Delivered</c> con su formato. Tirilla → <see cref="TicketDto"/>; carta de un comprobante
/// no electrónico → el PDF de <see cref="IRepresentacionDeVentaEnPdf"/>; <c>sendEmail</c> manda el PDF por <see cref="IEmailSender"/> al
/// correo de la copia fiscal o a <c>email</c>. Ya entregada en ese formato → <c>Inventory.Document.AlreadyDelivered</c> (se reimprime);
/// no confirmada, o un documento electrónico antes de I4 → <c>ElectronicInvoicing.Document.NotDeliverable</c>. (nuevo)
/// <para>
/// 2026-12-12 (pedido del dueño: la factura de oficina imprime tirilla esperando como el POS): con <see cref="WaitForValidation"/>, en tirilla
/// y sin correo, se espera la validación como en el cobro (<see cref="EsperaEnLineaDelPos.EsperarAsync"/>, hasta
/// <c>Dian.EsperaMaximaPosSegundos</c>). Validado o en contingencia dentro de la espera → la entrega de siempre, con código único y QR o con su
/// leyenda; espera cumplida → la tirilla igual, sin código único y con «pendiente de validación DIAN» (<see cref="EntregaDto.PendingValidation"/>),
/// <b>sin</b> anotar la entrega ni auditarla, así la entrega con CUFE sigue disponible cuando valide; rechazo → <c>NotDeliverable</c>.
/// </para>
/// <para>
/// 2026-12-14: la espera termina justo cuando el consumidor guarda los archivos de la DIAN en la misma fila; el guardado de la entrega chocaba
/// (409) y la tirilla no salía. Es <see cref="IReintentableAnteConcurrencia"/>: el handler relee todo y, ya validada, entrega sin volver a esperar.
/// </para>
/// </summary>
public sealed record DeliverSalesDocumentCommand(Guid DocumentPublicId, CashRegisterPrintFormat Format, bool SendEmail = false, string? Email = null,
    bool WaitForValidation = false)
    : IRequest<Result<EntregaDto>>, IOperacionIdempotente, IReintentableAnteConcurrencia
{
    public Guid OperationKey { get; init; }
}

public sealed class DeliverSalesDocumentCommandValidator : AbstractValidator<DeliverSalesDocumentCommand>
{
    public DeliverSalesDocumentCommandValidator()
    {
        RuleFor(x => x.DocumentPublicId).NotEmpty();
        RuleFor(x => x.Format).IsInEnum();
        RuleFor(x => x.Email).EmailAddress().MaximumLength(200).When(x => !string.IsNullOrWhiteSpace(x.Email));
    }
}

public sealed class DeliverSalesDocumentCommandHandler(
    IApplicationDbContext db, EntregaDeDocumentos entrega, IAuditoriaDelPuntoDeVenta auditoria, EsperaEnLineaDelPos? espera = null)
    : IRequestHandler<DeliverSalesDocumentCommand, Result<EntregaDto>>
{
    public async Task<Result<EntregaDto>> Handle(DeliverSalesDocumentCommand request, CancellationToken ct)
    {
        var documento = await entrega.DocumentoAsync(request.DocumentPublicId, soloVentas: true, ct);
        if (documento.IsFailure) return Result.Failure<EntregaDto>(documento.Error);
        var d = documento.Value;
        if (d.Status != DocumentStatus.Confirmed) return Result.Failure<EntregaDto>(ErroresDelPos.NotDeliverable(d.Status));

        long? esperadoMs = null;
        if (request.WaitForValidation && espera is not null && request.Format != CashRegisterPrintFormat.Letter && !request.SendEmail
            && await EstadoElectronicoDeInventario.DeAsync(db, d.PublicId, ct) is { } enEspera && EsperaEnLineaDelPos.EnCurso(enEspera.Status))
        {
            esperadoMs = (long)(await espera.EsperarAsync(enEspera, d.PublicId, ct)).TotalMilliseconds;
            var estado = await db.ElectronicDocuments.AsNoTracking().Where(x => x.Id == enEspera.Id).Select(x => x.Status).FirstAsync(ct);
            if (EsperaEnLineaDelPos.EnCurso(estado))
            {
                // La espera se cumplió: la tirilla sale como la del cobro, sin código único, y la entrega queda abierta (sin DeliveredAt ni auditoría).
                var pendiente = await entrega.ElectronicoAsync(d, ct, pendienteEnTirilla: true);
                if (pendiente.IsFailure) return Result.Failure<EntregaDto>(pendiente.Error);
                var modelo = await EsperaEnLineaDelPos.TirillaElectronicaAsync(db, entrega.Tirilla, d, pendiente.Value!, request.Format, copia: false, ct);
                return Result.Success(new EntregaDto(d.PublicId, request.Format, false, modelo, null, null, false)
                {
                    PendingValidation = true,
                    WaitedMs = esperadoMs,
                });
            }
        }

        // I4 (T743): un documento electrónico se entrega después de validarse (o en contingencia); antes, NotDeliverable con su estado.
        var electronico = await entrega.ElectronicoAsync(d, ct);
        if (electronico.IsFailure) return Result.Failure<EntregaDto>(electronico.Error);
        if (await auditoria.ExisteAsync(AuditEventTypes.InventoryDocumentDelivered, d.PublicId, request.Format.ToString(), ct))
            return Result.Failure<EntregaDto>(ErroresDelPos.AlreadyDelivered(request.Format.ToString()));

        var r = electronico.Value is { } e
            ? await entrega.EntregarElectronicoAsync(d, e, request.Format, copia: false, request.SendEmail, ct)
            : await entrega.EntregarAsync(d, request.Format, copia: false, request.SendEmail, request.Email, ct);
        if (r.IsFailure) return r;
        await auditoria.AnotarAsync(AuditEventTypes.InventoryDocumentDelivered, request, d.PublicId,
            new { format = request.Format.ToString(), emailSent = r.Value.EmailSent }, ct,
            new Dictionary<string, string> { [AuditoriaDelPuntoDeVenta.ClaveDeFormato] = request.Format.ToString() });
        await db.SaveChangesAsync(ct);
        return esperadoMs is null ? r : Result.Success(r.Value with { WaitedMs = esperadoMs });
    }
}

/// <summary>La espera de la validación que haría la entrega en tirilla de la venta, en segundos; 0 si no espera (no electrónica o ya resuelta).</summary>
public sealed record EsperaDeValidacionDto(Guid DocumentPublicId, int Seconds, bool InProgress);

/// <summary>
/// 2026-12-12: <c>GET /api/inventory/sales/documents/{id}/validation-wait</c>: cuánto esperaría <see cref="DeliverSalesDocumentCommand.WaitForValidation"/>
/// (<c>Dian.EsperaMaximaPosSegundos</c> de la fecha del documento y su punto de venta), para que la pantalla lo diga mientras espera.
/// </summary>
public sealed record GetValidationWaitQuery(Guid DocumentPublicId) : IRequest<Result<EsperaDeValidacionDto>>;

public sealed class GetValidationWaitQueryHandler(IApplicationDbContext db, EntregaDeDocumentos entrega, EsperaEnLineaDelPos espera)
    : IRequestHandler<GetValidationWaitQuery, Result<EsperaDeValidacionDto>>
{
    public async Task<Result<EsperaDeValidacionDto>> Handle(GetValidationWaitQuery request, CancellationToken ct)
    {
        var documento = await entrega.DocumentoAsync(request.DocumentPublicId, soloVentas: true, ct);
        if (documento.IsFailure) return Result.Failure<EsperaDeValidacionDto>(documento.Error);
        var e = await EstadoElectronicoDeInventario.DeAsync(db, request.DocumentPublicId, ct);
        if (e is null || !EsperaEnLineaDelPos.EnCurso(e.Status)) return Result.Success(new EsperaDeValidacionDto(request.DocumentPublicId, 0, false));
        var maxima = await espera.EsperaMaximaAsync(e, request.DocumentPublicId, ct);
        return Result.Success(new EsperaDeValidacionDto(request.DocumentPublicId, (int)Math.Ceiling(maxima.TotalSeconds), true));
    }
}

/// <summary>
/// La reimpresión (<c>POST /api/inventory/documents/{id}/reprint</c>, permiso <c>Inventory.Documents.Reprint</c>, §20.3): lo mismo que la
/// entrega pero con <c>copy = true</c> y la marca «COPIA», desde la copia fiscal vigente (FR-011). Sirve para cualquier grupo; queda
/// auditada como <c>Inventory.Document.Reprinted</c>. (nuevo)
/// </summary>
/// <remarks>
/// 2026-12-01 (pedido del dueño, POS): <c>DianRepresentation</c> devuelve la representación gráfica <b>guardada</b> al validarse —la del
/// proveedor o la del ERP, la misma del correo al comprador— como PDF, sólo de un documento validado por la DIAN
/// (<c>ElectronicInvoicing.Document.NotDeliverable</c> o <c>.RepresentationPending</c> si no); queda auditada con formato <c>Dian</c>.
/// <c>InlinePdf</c> pide la carta como archivo y no como enlace firmado, para imprimirla en el acto desde la caja.
/// </remarks>
public sealed record ReprintDocumentCommand(Guid DocumentPublicId, CashRegisterPrintFormat Format, string? Reason = null,
    bool DianRepresentation = false, bool InlinePdf = false)
    : IRequest<Result<EntregaDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ReprintDocumentCommandValidator : AbstractValidator<ReprintDocumentCommand>
{
    public ReprintDocumentCommandValidator()
    {
        RuleFor(x => x.DocumentPublicId).NotEmpty();
        RuleFor(x => x.Format).IsInEnum();
        RuleFor(x => x.Reason).MaximumLength(250);
    }
}

public sealed class ReprintDocumentCommandHandler(IApplicationDbContext db, EntregaDeDocumentos entrega, IAuditoriaDelPuntoDeVenta auditoria)
    : IRequestHandler<ReprintDocumentCommand, Result<EntregaDto>>
{
    /// <summary>El formato que anota la auditoría para la copia de la representación gráfica guardada.</summary>
    public const string FormatoDian = "Dian";

    public async Task<Result<EntregaDto>> Handle(ReprintDocumentCommand request, CancellationToken ct)
    {
        var documento = await entrega.DocumentoAsync(request.DocumentPublicId, soloVentas: false, ct);
        if (documento.IsFailure) return Result.Failure<EntregaDto>(documento.Error);
        var d = documento.Value;
        if (d.Status is not (DocumentStatus.Confirmed or DocumentStatus.Voided)) return Result.Failure<EntregaDto>(InventoryErrors.NotConfirmed(d.Status));

        if (request.DianRepresentation)
        {
            var dian = await entrega.RepresentacionDianAsync(d, ct);
            if (dian.IsFailure) return dian;
            await auditoria.AnotarAsync(AuditEventTypes.InventoryDocumentReprinted, request, d.PublicId,
                new { format = FormatoDian, reason = request.Reason }, ct,
                new Dictionary<string, string> { [AuditoriaDelPuntoDeVenta.ClaveDeFormato] = FormatoDian });
            await db.SaveChangesAsync(ct);
            return dian;
        }

        // I4 (T743): la copia de un electrónico sale del PDF guardado o, en tirilla, de su copia fiscal con el bloque electrónico y «COPIA».
        var electronico = d.Status == DocumentStatus.Confirmed
            ? await entrega.ElectronicoAsync(d, ct, pendienteEnTirilla: request.Format != CashRegisterPrintFormat.Letter)
            : Result.Success<Domain.Entities.ElectronicInvoicing.ElectronicDocument?>(null);
        if (electronico.IsFailure) return Result.Failure<EntregaDto>(electronico.Error);
        var r = electronico.Value is { } e
            ? await entrega.EntregarElectronicoAsync(d, e, request.Format, copia: true, enviarCorreo: false, ct, pdfEnLinea: request.InlinePdf)
            : await entrega.EntregarAsync(d, request.Format, copia: true, enviarCorreo: false, null, ct);
        if (r.IsFailure) return r;
        await auditoria.AnotarAsync(AuditEventTypes.InventoryDocumentReprinted, request, d.PublicId,
            new { format = request.Format.ToString(), reason = request.Reason }, ct,
            new Dictionary<string, string> { [AuditoriaDelPuntoDeVenta.ClaveDeFormato] = request.Format.ToString() });
        await db.SaveChangesAsync(ct);
        return r;
    }
}

/// <summary>Lo que comparten la entrega y la reimpresión: el documento en el alcance, la tirilla, el PDF y el correo. (nuevo)</summary>
public sealed class EntregaDeDocumentos(
    IApplicationDbContext db,
    IAlcanceDeInventario alcanceDeLaPeticion,
    ConstructorDeTirilla tirilla,
    IEmailSender correo,
    IEnumerable<IRepresentacionDeVentaEnPdf> representaciones,
    ISender? sender = null,
    ElectronicInvoicing.Documents.EntregaAlComprador? entregaAlComprador = null,
    IDateTimeService? reloj = null,
    ElectronicInvoicing.Documents.GeneracionDeRepresentacion? representacionElectronica = null,
    IngenIA365ERP.Application.Common.Impresos.UsuarioEnImpresos? usuarios = null)
{
    /// <summary>El constructor de la tirilla (2026-12-12: lo usa la entrega que espera la validación).</summary>
    public ConstructorDeTirilla Tirilla => tirilla;

    public const string RepresentationUnavailableCode = "Inventory.Document.RepresentationUnavailable";

    /// <summary>
    /// El documento electrónico (seguido) de una venta de clase electrónica, si está en un estado que se entrega; nulo si la clase no emite. Una
    /// clase electrónica sin documento o todavía sin validar → <c>ElectronicInvoicing.Document.NotDeliverable</c> con <c>data.status</c> (T743).
    /// </summary>
    public async Task<Result<ElectronicDocument?>> ElectronicoAsync(InventoryDocument d, CancellationToken ct, bool pendienteEnTirilla = false)
    {
        if (GuardiaDeEmisionFiscal.TipoElectronicoDe(d.Class) is null) return Result.Success<ElectronicDocument?>(null);
        var e = await db.ElectronicDocuments
            .FirstOrDefaultAsync(x => x.SourceModule == FuenteDeEmisionDeInventario.Modulo && x.SourceDocumentPublicId == d.PublicId, ct);
        if (e is null) return Result.Failure<ElectronicDocument?>(ErroresDelPos.NotDeliverable(d.Status));
        // Feature 023 (D7): la copia en tirilla de un documento todavía en curso sale igual, sin código único y con la leyenda de pendiente,
        // como salió la original. La carta y el correo siguen esperando la validación.
        var enCurso = e.Status is Domain.Enums.ElectronicInvoicing.ElectronicDocumentStatus.Pending or Domain.Enums.ElectronicInvoicing.ElectronicDocumentStatus.Sent;
        if (!EntregaAlComprador.Entregable(e.Status) && !(pendienteEnTirilla && enCurso))
            return Result.Failure<ElectronicDocument?>(ErroresDeDocumentosElectronicos.NotDeliverable(e.Status));
        return Result.Success<ElectronicDocument?>(e);
    }

    /// <summary>
    /// La entrega de un documento electrónico (§20.3, T743): tirilla desde su copia fiscal con el bloque electrónico (código único, QR, leyenda y,
    /// en una copia, «COPIA»); carta → el enlace firmado de 60 s a la representación gráfica guardada (sin ella,
    /// <c>ElectronicInvoicing.Document.ArtifactNotFound</c>); <paramref name="enviarCorreo"/> reenvía por <see cref="EntregaAlComprador"/>. La
    /// primera entrega anota <c>DeliveredAt</c> (deja de estar pendiente de entrega).
    /// </summary>
    public async Task<Result<EntregaDto>> EntregarElectronicoAsync(InventoryDocument d, ElectronicDocument e, CashRegisterPrintFormat formato, bool copia,
        bool enviarCorreo, CancellationToken ct, bool pdfEnLinea = false)
    {
        TicketDto? modelo = null;
        EnlaceDeDescargaDto? enlace = null;
        byte[]? pdf = null;
        string? archivo = null;
        // La representación del proveedor (028, 2026-11-30) no se rearma: la carta baja la guardada, que es la suya.
        if (formato == CashRegisterPrintFormat.Letter && !enviarCorreo && representacionElectronica is not null
            && e.GraphicRepresentationBy != GraphicRepresentationBy.Channel
            && await db.ElectronicDocumentVersions.Where(v => v.ElectronicDocumentId == e.Id).OrderByDescending(v => v.VersionNumber).FirstOrDefaultAsync(ct)
                is { } vigente
            && await representacionElectronica.RenderizarAsync(e, vigente, ct, await AtencionAsync(d, copia, ct)) is { } fresco)
        {
            // 2026-11-30 (pedido del dueño): la carta se arma con la plantilla de hoy, así los medios de pago salen con su nombre también en las
            // facturas cuya representación se guardó antes (decía «Medio 10»). La guardada sigue siendo la del correo (con correo la respuesta
            // es el sobre, no el archivo); si no se puede armar, baja ésa.
            pdf = fresco;
            archivo = $"{e.Number}{(copia ? "-copia" : string.Empty)}.pdf";
        }
        else if (formato == CashRegisterPrintFormat.Letter && pdfEnLinea && !enviarCorreo && entregaAlComprador is not null
                 && await entregaAlComprador.RepresentacionGuardadaAsync(e, ct) is { } guardada)
        {
            // 2026-12-01 (POS): la caja imprime la carta en el acto; el enlace firmado obliga a guardar el archivo antes de imprimirlo.
            pdf = guardada;
            archivo = $"{e.Number}{(copia ? "-copia" : string.Empty)}.pdf";
        }
        else if (formato == CashRegisterPrintFormat.Letter)
        {
            if (sender is null)
                return Result.Failure<EntregaDto>(new Error(RepresentationUnavailableCode, "La representación en carta todavía no está disponible en este despliegue."));
            var link = await sender.Send(new GetElectronicArtifactLinkQuery(e.PublicId, ArtefactosElectronicos.GraphicRepresentation), ct);
            if (link.IsFailure) return Result.Failure<EntregaDto>(link.Error);
            enlace = link.Value;
        }
        else
        {
            modelo = await EsperaEnLineaDelPos.TirillaElectronicaAsync(db, tirilla, d, e, formato, copia, ct);
        }

        var enviado = false;
        if (enviarCorreo)
        {
            if (entregaAlComprador is null) return Result.Failure<EntregaDto>(ErroresDelPos.EmailRequired());
            var version = await db.ElectronicDocumentVersions.Where(v => v.ElectronicDocumentId == e.Id).OrderByDescending(v => v.VersionNumber).FirstAsync(ct);
            var r = await entregaAlComprador.EntregarAsync(e, version, null, null, forzar: true, ct);
            if (r.IsFailure) return Result.Failure<EntregaDto>(r.Error);
            enviado = r.Value;
        }
        if (!copia && e.DeliveredAt is null) e.DeliveredAt = reloj?.UtcNow ?? DateTime.UtcNow;
        return Result.Success(new EntregaDto(d.PublicId, formato, copia, modelo, pdf, archivo, enviado, enlace));
    }

    /// <summary>
    /// 2026-12-01 (pedido del dueño, POS): la representación gráfica guardada de un documento <b>validado</b> por la DIAN —la del proveedor o la
    /// del ERP, la misma que recibió el comprador—, como PDF. Una venta sin documento electrónico, o uno sin validar, responde
    /// <c>NotDeliverable</c> con su estado; validado sin la representación guardada todavía, <c>RepresentationPending</c>.
    /// </summary>
    public async Task<Result<EntregaDto>> RepresentacionDianAsync(InventoryDocument d, CancellationToken ct)
    {
        var e = GuardiaDeEmisionFiscal.TipoElectronicoDe(d.Class) is null
            ? null
            : await db.ElectronicDocuments.AsNoTracking()
                .FirstOrDefaultAsync(x => x.SourceModule == FuenteDeEmisionDeInventario.Modulo && x.SourceDocumentPublicId == d.PublicId, ct);
        if (e is null) return Result.Failure<EntregaDto>(ErroresDelPos.NotDeliverable(d.Status));
        if (!RepresentacionDianDisponible.Validado(e.Status))
            return Result.Failure<EntregaDto>(ErroresDeDocumentosElectronicos.NotDeliverable(e.Status));
        if (entregaAlComprador is null || await entregaAlComprador.RepresentacionGuardadaAsync(e, ct) is not { } pdf)
            return Result.Failure<EntregaDto>(ErroresDeDocumentosElectronicos.RepresentationPending());
        return Result.Success(new EntregaDto(d.PublicId, CashRegisterPrintFormat.Letter, true, null, pdf, $"{e.Number}-dian.pdf", false));
    }

    /// <summary>
    /// 2026-11-30 (pedido del dueño): la caja con su cajero y el vendedor de la venta, como los pone la tirilla, para la carta. Sin sesión de caja
    /// (la factura de oficina), quien la elaboró.
    /// </summary>
    private async Task<IReadOnlyList<string>> AtencionAsync(InventoryDocument d, bool copia, CancellationToken ct)
    {
        var t = (await tirilla.ConstruirAsync(d, CashRegisterPrintFormat.Letter, copia, ct)).Document;
        var renglones = new List<string>();
        if (!string.IsNullOrWhiteSpace(t.CashRegisterCode)) renglones.Add($"Caja {t.CashRegisterCode}");
        if (!string.IsNullOrWhiteSpace(t.CashierName)) renglones.Add($"Cajero {t.CashierName}");
        else if (!string.IsNullOrWhiteSpace(d.CreatedBy))
            renglones.Add($"Elaboró {(usuarios is null ? d.CreatedBy : (await usuarios.FormateadorAsync([d.CreatedBy], ct)).Texto(d.CreatedBy))}");
        if (!string.IsNullOrWhiteSpace(t.SalespersonName)) renglones.Add($"Vendedor {t.SalespersonName}");
        return renglones;
    }

    /// <summary>El documento, si está en el alcance del usuario (por su bodega o su punto); si no, el 404 del documento.</summary>
    public async Task<Result<InventoryDocument>> DocumentoAsync(Guid publicId, bool soloVentas, CancellationToken ct)
    {
        var d = await db.InventoryDocuments.Include(x => x.Lines).FirstOrDefaultAsync(x => x.PublicId == publicId, ct);
        if (d is null) return Result.Failure<InventoryDocument>(InventoryErrors.DocumentNotFound());
        if (soloVentas && VistaDeDocumentos.GrupoDe(d.Class, null) != DocumentClassGroup.Sales) return Result.Failure<InventoryDocument>(InventoryErrors.DocumentNotFound());
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        var visible = d.PointOfSaleId is int punto ? alcance.IncluyePunto(punto) : FiltroDeAlcance.DocumentoVisible(alcance, d, []);
        return visible ? Result.Success(d) : Result.Failure<InventoryDocument>(InventoryErrors.DocumentNotFound());
    }

    public async Task<Result<EntregaDto>> EntregarAsync(InventoryDocument d, CashRegisterPrintFormat formato, bool copia, bool enviarCorreo, string? correoPedido,
        CancellationToken ct)
    {
        var modelo = await tirilla.ConstruirAsync(d, formato, copia, ct);
        byte[]? pdf = null;
        var archivo = $"{(string.IsNullOrEmpty(d.Prefix) ? "DOC" : d.Prefix)}-{d.Number?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? d.PublicId.ToString("N")[..8]}{(copia ? "-copia" : string.Empty)}.pdf";
        if (formato == CashRegisterPrintFormat.Letter || enviarCorreo)
        {
            var generador = representaciones.FirstOrDefault();
            if (generador is null)
                return Result.Failure<EntregaDto>(new Error(RepresentationUnavailableCode, "La representación en carta todavía no está disponible en este despliegue."));
            pdf = await generador.GenerarAsync(modelo with { Format = CashRegisterPrintFormat.Letter }, ct);
        }

        var enviado = false;
        if (enviarCorreo)
        {
            var destino = !string.IsNullOrWhiteSpace(correoPedido)
                ? correoPedido.Trim()
                : await db.DocumentPartySnapshots.AsNoTracking().Where(s => s.DocumentId == d.Id).OrderByDescending(s => s.Version)
                    .Select(s => s.Email).FirstOrDefaultAsync(ct);
            if (string.IsNullOrWhiteSpace(destino)) return Result.Failure<EntregaDto>(ErroresDelPos.EmailRequired());
            var titulo = $"{modelo.Document.ClassLabel} {VistaDeDocumentos.NumeroVisible(d.Prefix, d.Number)}";
            await correo.SendAsync(new EmailMessage(destino, titulo,
                $"<p>Adjuntamos su {System.Net.WebUtility.HtmlEncode(modelo.Document.ClassLabel.ToLowerInvariant())} de {System.Net.WebUtility.HtmlEncode(modelo.Header.CompanyName)}.</p>",
                Attachments: [new EmailAttachment(archivo, "application/pdf", pdf!)]), ct);
            enviado = true;
        }
        return Result.Success(new EntregaDto(d.PublicId, formato, copia,
            formato == CashRegisterPrintFormat.Letter ? null : modelo,
            formato == CashRegisterPrintFormat.Letter ? pdf : null,
            formato == CashRegisterPrintFormat.Letter ? archivo : null, enviado));
    }
}

/// <summary>
/// 2026-12-01 (pedido del dueño, POS): cuándo se ofrece «Formato DIAN» —la representación gráfica guardada—: sólo con el documento validado
/// por la DIAN (con o sin notificaciones). Lo usan la reimpresión y la lista de ventas, para que el botón y el servidor digan lo mismo.
/// </summary>
public static class RepresentacionDianDisponible
{
    public static bool Validado(ElectronicDocumentStatus estado) =>
        estado is ElectronicDocumentStatus.Validated or ElectronicDocumentStatus.ValidatedWithNotices;
}
