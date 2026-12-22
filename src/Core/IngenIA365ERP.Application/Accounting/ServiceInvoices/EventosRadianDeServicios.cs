using FluentValidation;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Inventory.Purchasing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// Los eventos RADIAN de las facturas de servicios (feature 039, D3), con la misma máquina y la misma emisión que Compras. En un servicio no hay
/// recepción de bodega: la constancia del 032 es la misma factura confirmada, con su fecha contable. (nuevo)
/// </summary>
public sealed class EventosRadianDeServicios(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario, IAlertas alertas)
{
    /// <summary>Los que nacen al confirmar: sólo una factura electrónica a crédito los lleva.</summary>
    public static IEnumerable<ServiceInvoiceRadianEvent> Iniciales(ServiceInvoice f, DateTime ahora, string quien) =>
        f is not { Kind: ServiceInvoiceKind.Invoice, IsCredit: true, Cufe: not null } ? []
            : TransicionesDeEventoRadian.Iniciales(true).Select(e => new ServiceInvoiceRadianEvent
            {
                ServiceInvoiceId = f.Id, EventCode = e.Codigo, Status = e.Estado, CreatedAt = ahora, CreatedBy = quien,
            });

    private static SupplierInvoiceEventCode CodigoDe(ElectronicDocumentKind tipo) => tipo switch
    {
        ElectronicDocumentKind.RadianEvent030 => SupplierInvoiceEventCode.Receipt030,
        ElectronicDocumentKind.RadianEvent032 => SupplierInvoiceEventCode.GoodsReceived032,
        _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Sólo los eventos RADIAN 030 y 032."),
    };

    public async Task<Result<IReadOnlyList<EventoRadianPreparado>>> PrepararAsync(Guid factura, IReadOnlyList<ElectronicDocumentKind> tipos, CancellationToken ct)
    {
        var f = await db.ServiceInvoices.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == factura, ct);
        if (f is null) return Falla(ErroresDeFacturaDeServicios.NotFound);
        var eventos = await db.ServiceInvoiceRadianEvents.Where(e => e.ServiceInvoiceId == f.Id).ToListAsync(ct);
        var foto = await FotoAsync(f.Id, ct);
        if (f.Status != ServiceInvoiceStatus.Confirmed || eventos.Count == 0 || foto is null) return Falla(ErroresDeFacturaDeServicios.Radian(TransicionesDeEventoRadian.CodigoNoAplica));

        var codigos = tipos.Select(CodigoDe).Distinct().OrderBy(c => c).ToList();
        var actuales = eventos.Select(Actual).ToList();
        foreach (var codigo in codigos)
            if (TransicionesDeEventoRadian.PedirEmision(actuales, codigo, codigos, f.IssueDate, reloj.HoyLocal, true) is { } rechazo) return Falla(ErroresDeFacturaDeServicios.Radian(rechazo));

        var preparados = new List<EventoRadianPreparado>();
        foreach (var tipo in tipos.Distinct().OrderBy(CodigoDe))
        {
            var evento = eventos.First(e => e.EventCode == CodigoDe(tipo));
            // El reintento de un rechazado vuelve a pendiente y conserva su documento electrónico y su número.
            Guid? reintento = null;
            if (evento.Status == SupplierInvoiceEventStatus.Rejected) (evento.Status, reintento) = (SupplierInvoiceEventStatus.Pending, evento.ElectronicDocumentPublicId);
            (evento.RegisteredBy, evento.RegisteredAt) = (usuario.UserName ?? "system", reloj.UtcNow);

            var acuse = eventos.First(e => e.EventCode == SupplierInvoiceEventCode.Receipt030);
            var espera = tipo == ElectronicDocumentKind.RadianEvent032 && !codigos.Contains(SupplierInvoiceEventCode.Receipt030) && acuse.Status == SupplierInvoiceEventStatus.Pending
                ? acuse.ElectronicDocumentPublicId : null;
            preparados.Add(new EventoRadianPreparado(tipo, Entrada(f, foto, tipo, evento.RegisteredBy), reintento, espera));
        }
        return Result.Success<IReadOnlyList<EventoRadianPreparado>>(preparados);
    }

    public async Task<Result<EntradaDeEventoRadian>> LeerAsync(Guid factura, ElectronicDocumentKind tipo, CancellationToken ct)
    {
        var f = await db.ServiceInvoices.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == factura, ct);
        if (f is null) return Result.Failure<EntradaDeEventoRadian>(ErroresDeFacturaDeServicios.NotFound);
        var evento = await BuscarAsync(factura, tipo, ct);
        var foto = await FotoAsync(f.Id, ct);
        return evento?.RegisteredBy is { } quien && foto is not null
            ? Result.Success(Entrada(f, foto, tipo, quien))
            : Result.Failure<EntradaDeEventoRadian>(ErroresDeFacturaDeServicios.Radian(TransicionesDeEventoRadian.CodigoNoAplica));
    }

    public async Task<Result> EnlazarAsync(Guid factura, ElectronicDocumentKind tipo, Guid documento, CancellationToken ct)
    {
        if (await BuscarAsync(factura, tipo, ct) is not { } evento) return Result.Failure(ErroresDeFacturaDeServicios.Radian(TransicionesDeEventoRadian.CodigoNoAplica));
        evento.ElectronicDocumentPublicId = documento;
        return Result.Success();
    }

    public async Task<Result> RegistrarResultadoAsync(Guid factura, ElectronicDocumentKind tipo, ResultadoDeEventoRadian resultado, CancellationToken ct)
    {
        if (await BuscarAsync(factura, tipo, ct) is not { } evento) return Result.Failure(ErroresDeFacturaDeServicios.Radian(TransicionesDeEventoRadian.CodigoNoAplica));
        // Uno que mientras tanto se registró por fuera no cambia: la transición no existe.
        if (TransicionesDeEventoRadian.TrasLaRespuesta(evento.Status, resultado.Validado) is { } destino)
        {
            evento.Status = destino;
            if (resultado.Validado)
                (evento.Source, evento.EventDate, evento.Cude) = (Domain.Entities.Inventory.Purchasing.SupplierInvoiceEvent.FuenteErp, resultado.Fecha, Cude(resultado.Cude));
            await db.SaveChangesAsync(ct);
        }
        await AtenderSiEstanAsync(factura, evento.ServiceInvoiceId, ct);
        return Result.Success();
    }

    /// <summary>Con los dos hechos, la alerta de la factura se atiende sola.</summary>
    public async Task AtenderSiEstanAsync(Guid factura, int facturaId, CancellationToken ct)
    {
        var estados = await db.ServiceInvoiceRadianEvents.AsNoTracking().Where(e => e.ServiceInvoiceId == facturaId).Select(e => e.Status).ToListAsync(ct);
        if (estados.All(TransicionesDeEventoRadian.Hecho))
            await alertas.AtenderPorProcesoAsync(RevisionDeRadianDeServicios.ClaveDeLaAlerta(factura), "La factura ya tiene el acuse (030) y el recibo del servicio (032).", ct);
    }

    internal static string? Cude(string? cude) => string.IsNullOrWhiteSpace(cude) ? null : cude.Trim().ToLowerInvariant() is var c && c.Length <= ServiceInvoiceRadianEvent.LargoDelCude ? c
        : cude.Trim().ToLowerInvariant()[..ServiceInvoiceRadianEvent.LargoDelCude];

    internal static EventoRadianActual Actual(ServiceInvoiceRadianEvent e) =>
        new(e.EventCode, e.Status, e.EventDate, EnEmision: e.Status == SupplierInvoiceEventStatus.Pending && e.ElectronicDocumentPublicId is not null);

    private Task<ServiceInvoiceRadianEvent?> BuscarAsync(Guid factura, ElectronicDocumentKind tipo, CancellationToken ct)
    {
        var codigo = CodigoDe(tipo);
        return db.ServiceInvoiceRadianEvents.FirstOrDefaultAsync(e => e.EventCode == codigo && e.ServiceInvoice!.PublicId == factura, ct);
    }

    /// <summary>El proveedor como quedó al confirmar: el evento se vuelve a armar igual aunque su ficha cambie.</summary>
    private async Task<FotoFiscalDeEntrada?> FotoAsync(int factura, CancellationToken ct) =>
        await db.ServiceInvoicePartySnapshots.AsNoTracking().Where(c => c.ServiceInvoiceId == factura).OrderByDescending(c => c.Version).FirstOrDefaultAsync(ct) is { } copia
            ? CopiaFiscalDelProveedor.Leer(copia) : null;

    private static EntradaDeEventoRadian Entrada(ServiceInvoice f, FotoFiscalDeEntrada p, ElectronicDocumentKind tipo, string quien)
    {
        var esRecibo = tipo == ElectronicDocumentKind.RadianEvent032;
        return new EntradaDeEventoRadian(ParametrosDeFacturasDeServicios.Modulo, f.PublicId, f.Kind.ToString(), "FS", f.NumeroVisible, tipo, f.NumeroVisible, f.Cufe, f.IssueDate,
            new ProveedorDelEvento(p.TaxId, p.CheckDigit, p.IdTypeCode, p.OrganizationType, p.LegalName), esRecibo ? f.NumeroVisible : null, esRecibo ? f.PostingDate : null, quien);
    }

    private static Result<IReadOnlyList<EventoRadianPreparado>> Falla(Error error) => Result.Failure<IReadOnlyList<EventoRadianPreparado>>(error);
}

// ----------------------------------------------------------------------------------------- emitido por fuera --

/// <summary>Anota (o, con <c>Correct</c>, corrige) que el acuse o el recibo se emitió en el portal de la DIAN o del proveedor (feature 039, D3). (nuevo)</summary>
public sealed record RegisterServiceInvoiceRadianEventCommand(Guid PublicId, SupplierInvoiceEventCode EventCode, DateOnly Date, string Source, string? Cude = null, string? Notes = null,
    bool Correct = false) : IRequest<Result>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class RegisterServiceInvoiceRadianEventCommandValidator : AbstractValidator<RegisterServiceInvoiceRadianEventCommand>
{
    public RegisterServiceInvoiceRadianEventCommandValidator()
    {
        RuleFor(x => x.PublicId).NotEmpty();
        RuleFor(x => x.EventCode).IsInEnum();
        RuleFor(x => x.Source).Must(s => s is Domain.Entities.Inventory.Purchasing.SupplierInvoiceEvent.FuenteDian or Domain.Entities.Inventory.Purchasing.SupplierInvoiceEvent.FuenteProveedor)
            .WithMessage("Diga si se emitió en el portal de la DIAN o en el del proveedor.");
        RuleFor(x => x.Cude).MaximumLength(ServiceInvoiceRadianEvent.LargoDelCude);
        RuleFor(x => x.Notes).MaximumLength(ServiceInvoiceRadianEvent.LargoDeLasNotas);
    }
}

public sealed class RegisterServiceInvoiceRadianEventCommandHandler(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario, EventosRadianDeServicios radian)
    : IRequestHandler<RegisterServiceInvoiceRadianEventCommand, Result>
{
    public async Task<Result> Handle(RegisterServiceInvoiceRadianEventCommand request, CancellationToken ct)
    {
        var f = await db.ServiceInvoices.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == request.PublicId, ct);
        if (f is null) return Result.Failure(ErroresDeFacturaDeServicios.NotFound);
        var eventos = await db.ServiceInvoiceRadianEvents.Where(e => e.ServiceInvoiceId == f.Id).ToListAsync(ct);
        if (f.Status != ServiceInvoiceStatus.Confirmed) return Result.Failure(ErroresDeFacturaDeServicios.Radian(TransicionesDeEventoRadian.CodigoNoAplica));
        var rechazo = TransicionesDeEventoRadian.RegistrarExterno(eventos.Select(EventosRadianDeServicios.Actual).ToList(), request.EventCode, request.Date, f.IssueDate, reloj.HoyLocal, request.Correct);
        if (rechazo is not null) return Result.Failure(ErroresDeFacturaDeServicios.Radian(rechazo));

        var evento = eventos.First(e => e.EventCode == request.EventCode);
        (evento.Status, evento.EventDate, evento.Source) = (SupplierInvoiceEventStatus.RegisteredExternally, request.Date, request.Source);
        (evento.Cude, evento.Notes) = (EventosRadianDeServicios.Cude(request.Cude), string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim());
        (evento.RegisteredBy, evento.RegisteredAt) = (usuario.UserName ?? "system", reloj.UtcNow);
        await db.SaveChangesAsync(ct);
        await radian.AtenderSiEstanAsync(f.PublicId, f.Id, ct);
        return Result.Success();
    }
}

// --------------------------------------------------------------------------------------------------- la alerta --

/// <summary>Las facturas electrónicas a crédito a las que les falta un evento cuando ya pasaron los días del parámetro (feature 039, D3): una alerta por factura; no bloquea. (nuevo)</summary>
public sealed class RevisionDeRadianDeServicios(IApplicationDbContext db, IDateTimeService reloj, ILectorDeParametros parametros, IAlertas alertas)
{
    public static string ClaveDeLaAlerta(Guid factura) => $"RadianDeServicio:{factura:D}";

    public async Task<int> RevisarAsync(CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var dias = await parametros.LeerComoAsync<int>(ParametrosDeFacturasDeServicios.Modulo, ParametrosDeFacturasDeServicios.DiasAlertaEventosRadian, hoy, ct: ct);
        if (dias.IsFailure) throw new InvalidOperationException($"No se pudo leer {ParametrosDeFacturasDeServicios.DiasAlertaEventosRadian}: {dias.Error.Message}");
        var limite = hoy.AddDays(-dias.Value);
        var faltan = await db.ServiceInvoices.AsNoTracking().Include(f => f.Supplier).Include(f => f.Branch)
            .Where(f => f.Status == ServiceInvoiceStatus.Confirmed && f.IssueDate <= limite && db.ServiceInvoiceRadianEvents.Any(e => e.ServiceInvoiceId == f.Id
                && (e.Status == SupplierInvoiceEventStatus.Pending || e.Status == SupplierInvoiceEventStatus.Rejected))).ToListAsync(ct);
        var levantadas = 0;
        foreach (var f in faltan)
        {
            var r = await alertas.LevantarAsync(new AlertaALevantar(TiposDeAlerta.RadianDeServiciosFaltantes, $"Factura {f.NumeroVisible} sin eventos RADIAN",
                $"La factura {f.NumeroVisible} de {ConstructorDeFactura.NombreDe(f.Supplier!)}, emitida el {f.IssueDate:dd/MM/yyyy} a crédito, sigue sin el acuse de recibo (030) o el recibo del servicio (032). Emítalos en Contabilidad > Facturas de servicios o anote que se emitieron por fuera.",
                "ServiceInvoice", f.PublicId, DedupKey: ClaveDeLaAlerta(f.PublicId), ScopeBranchPublicId: f.Branch?.PublicId), ct);
            if (r.IsSuccess) levantadas++;
        }
        return levantadas;
    }
}
