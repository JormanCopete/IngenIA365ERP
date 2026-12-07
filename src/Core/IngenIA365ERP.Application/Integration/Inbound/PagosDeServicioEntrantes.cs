using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Enums.Integration;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Integration.Inbound;

// Feature 033 (FR-010 a FR-013; contracts/api-integraciones.md §2): la llegada de un pago de servicio. Se guarda ANTES de responder —la
// transacción, el cuerpo tal como llegó y el evento «Recibido»— en un solo SaveChanges, y se procesa después en segundo plano (I2).

public sealed record VehiculoDelPagoDto(string? Referencia, string? PlacaExterno);

public sealed record MedioDelPagoDto(string? Codigo, string? Referencia);

public sealed record PagadorDelPagoDto(string? TipoDocumento, string? Numero, string? Nombre);

/// <summary>
/// El cuerpo de <c>POST /pagos-de-servicio</c> (y de la puerta del canal digital, FR-006). <see cref="Tipo"/> (I5): <c>Facturacion</c> (el
/// defecto: se factura por Comercial) o <c>Recaudo</c> (entra por Recaudo a un concepto vario, sin factura).
/// </summary>
public sealed record PagoDeServicioDto(
    string? TransactionId,
    VehiculoDelPagoDto? Vehiculo,
    string? Servicio,
    decimal? Valor,
    DateTimeOffset? PagadoEn,
    MedioDelPagoDto? Medio,
    PagadorDelPagoDto? Pagador,
    bool? NotificarSistemaExterno,
    string? Observacion,
    string? Tipo = null);

/// <summary>Los tipos de registro como los escribe el integrador (I5).</summary>
public static class TiposDeRegistro
{
    public const string Facturacion = "Facturacion";
    public const string Recaudo = "Recaudo";

    /// <summary>El tipo del texto; nulo o vacío es facturación; uno desconocido, nulo.</summary>
    public static InboundTransactionKind? Leer(string? tipo) => tipo?.Trim() switch
    {
        null or "" => InboundTransactionKind.ServicePayment,
        var t when string.Equals(t, Facturacion, StringComparison.OrdinalIgnoreCase) => InboundTransactionKind.ServicePayment,
        var t when string.Equals(t, Recaudo, StringComparison.OrdinalIgnoreCase) => InboundTransactionKind.Collection,
        _ => null,
    };

    public static string Nombre(InboundTransactionKind k) => k == InboundTransactionKind.Collection ? Recaudo : Facturacion;

    public static InboundKinds Mascara(InboundTransactionKind k) => k == InboundTransactionKind.Collection ? InboundKinds.Collection : InboundKinds.Invoicing;
}

/// <summary>El acuse: <see cref="Nueva"/> dice si se creó (202) o ya existía con el mismo contenido (200).</summary>
public sealed record AcuseDeTransaccionDto(string TransactionId, string Estado, string Consulta, bool Nueva);

/// <summary>Lo que se anota de la llegada, sin cabeceras de autorización (FR-050).</summary>
public sealed record OrigenDeLaPeticion(string? Ip, string? UserAgent, string? TraceId);

/// <param name="ClientPublicId">El cliente del token (nunca del cuerpo).</param>
/// <param name="CuerpoCrudo">Los bytes que llegaron, como texto: se guardan tal cual.</param>
public sealed record RegisterInboundServicePaymentCommand(Guid ClientPublicId, PagoDeServicioDto Pago, string CuerpoCrudo, OrigenDeLaPeticion Origen)
    : IRequest<Result<AcuseDeTransaccionDto>>;

public sealed class RegisterInboundServicePaymentCommandValidator : AbstractValidator<RegisterInboundServicePaymentCommand>
{
    public const int CuerpoMaximo = 64 * 1024;

    public RegisterInboundServicePaymentCommandValidator(IDateTimeService reloj)
    {
        RuleFor(x => x.CuerpoCrudo).MaximumLength(CuerpoMaximo);
        RuleFor(x => x.Pago.TransactionId).NotEmpty().WithName("transactionId").MaximumLength(64).Matches("^[A-Za-z0-9._:-]+$")
            .WithMessage("transactionId va sin espacios: letras, números y . _ : - (hasta 64).");
        RuleFor(x => x.Pago.Tipo).Must(t => TiposDeRegistro.Leer(t) is not null).WithName("tipo")
            .WithMessage("tipo es Facturacion o Recaudo.");
        // El vehículo es obligatorio en facturación; en recaudo basta el vehículo o el pagador (de ahí sale la persona del recibo).
        RuleFor(x => x.Pago.Vehiculo).NotNull().WithName("vehiculo").When(x => TiposDeRegistro.Leer(x.Pago.Tipo) != InboundTransactionKind.Collection);
        RuleFor(x => x.Pago.Vehiculo).NotNull().WithName("vehiculo").WithMessage("Un registro de recaudo lleva el vehículo o el pagador.")
            .When(x => TiposDeRegistro.Leer(x.Pago.Tipo) == InboundTransactionKind.Collection && string.IsNullOrWhiteSpace(x.Pago.Pagador?.Numero));
        RuleFor(x => x.Pago.Vehiculo!.Referencia).NotEmpty().MaximumLength(20).WithName("vehiculo.referencia").When(x => x.Pago.Vehiculo is not null);
        RuleFor(x => x.Pago.Vehiculo!.PlacaExterno).MaximumLength(10).WithName("vehiculo.placaExterno").When(x => x.Pago.Vehiculo is not null);
        RuleFor(x => x.Pago.Servicio).NotEmpty().MaximumLength(40).WithName("servicio");
        RuleFor(x => x.Pago.Valor).NotNull().GreaterThan(0m).LessThanOrEqualTo(999_999_999.99m).WithName("valor")
            .Must(v => v is null || decimal.Round(v.Value, 2) == v.Value).WithMessage("valor lleva a lo sumo dos decimales.");
        RuleFor(x => x.Pago.PagadoEn).NotNull().WithName("pagadoEn")
            .Must(f => f is null || f.Value.UtcDateTime <= reloj.UtcNow.AddMinutes(10)).WithMessage("pagadoEn no puede ser futuro.");
        RuleFor(x => x.Pago.Medio!.Codigo).MaximumLength(40).WithName("medio.codigo").When(x => x.Pago.Medio is not null);
        RuleFor(x => x.Pago.Medio!.Referencia).MaximumLength(80).WithName("medio.referencia").When(x => x.Pago.Medio is not null);
        RuleFor(x => x.Pago.Pagador!.TipoDocumento).MaximumLength(10).WithName("pagador.tipoDocumento").When(x => x.Pago.Pagador is not null);
        RuleFor(x => x.Pago.Pagador!.Numero).MaximumLength(20).WithName("pagador.numero").When(x => x.Pago.Pagador is not null);
        RuleFor(x => x.Pago.Pagador!.Nombre).MaximumLength(150).WithName("pagador.nombre").When(x => x.Pago.Pagador is not null);
        RuleFor(x => x.Pago.Observacion).MaximumLength(300).WithName("observacion");
    }
}

public sealed class RegisterInboundServicePaymentCommandHandler(IApplicationDbContext db, IDateTimeService reloj,
    Common.Mensajeria.PublicacionDeAvisos? publicacion = null)
    : IRequestHandler<RegisterInboundServicePaymentCommand, Result<AcuseDeTransaccionDto>>
{
    public async Task<Result<AcuseDeTransaccionDto>> Handle(RegisterInboundServicePaymentCommand request, CancellationToken ct)
    {
        var cliente = await db.InboundClients.AsNoTracking().Where(c => c.PublicId == request.ClientPublicId).Select(c => new { c.Id, c.AllowedKinds })
            .FirstOrDefaultAsync(ct);
        if (cliente is null) return Result.Failure<AcuseDeTransaccionDto>(ErroresDeIntegracionEntrada.ClienteNoExiste());
        var tipo = TiposDeRegistro.Leer(request.Pago.Tipo) ?? InboundTransactionKind.ServicePayment;
        if ((cliente.AllowedKinds & TiposDeRegistro.Mascara(tipo)) == 0)
            return Result.Failure<AcuseDeTransaccionDto>(ErroresDeIntegracionEntrada.TipoNoAdmitido(TiposDeRegistro.Nombre(tipo)));

        var externo = request.Pago.TransactionId!.Trim();
        var huella = HuellaDelPago.De(request.Pago);
        var previa = await ExistenteAsync(cliente.Id, externo, ct);
        if (previa is not null) return await RepetidaAsync(previa, huella, request.Origen, ct);

        var ahora = reloj.UtcNow;
        var transaccion = new InboundTransaction
        {
            InboundClientId = cliente.Id, ExternalTransactionId = externo, Kind = tipo,
            Status = InboundTransactionStatus.Received, PayloadJson = request.CuerpoCrudo, PayloadSha256 = huella, ReceivedAt = ahora,
            NextAttemptAt = ahora, CreatedAt = ahora, CreatedBy = "integracion",
        };
        db.InboundTransactions.Add(transaccion);
        RegistroDeEntrada.Anotar(db, transaccion, ahora, InboundEventType.Received, publico: true, a: InboundTransactionStatus.Received,
            detalle: new { ip = request.Origen.Ip, userAgent = request.Origen.UserAgent, traceId = request.Origen.TraceId });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Dos llegadas a la vez con el mismo transactionId: el índice único deja entrar una; la otra es una repetición.
            db.DescartarCambios();
            var ganadora = await ExistenteAsync(cliente.Id, externo, ct);
            if (ganadora is null) throw;
            return await RepetidaAsync(ganadora, huella, request.Origen, ct);
        }
        // Se avisa a la cola después del commit; si el aviso se pierde, el barrido la encuentra por NextAttemptAt.
        publicacion?.AvisarTrasElCommit(Common.Mensajeria.TiposDeAviso.EntradaProcesar, transaccion.PublicId, "recepcion");
        return Result.Success(new AcuseDeTransaccionDto(externo, EstadosDeEntrada.Nombre(transaccion.Status), RutasDeEntrada.Consulta(externo), true));
    }

    private Task<InboundTransaction?> ExistenteAsync(int cliente, string externo, CancellationToken ct) =>
        db.InboundTransactions.FirstOrDefaultAsync(t => t.InboundClientId == cliente && t.ExternalTransactionId == externo, ct);

    private async Task<Result<AcuseDeTransaccionDto>> RepetidaAsync(InboundTransaction previa, string huella, OrigenDeLaPeticion origen, CancellationToken ct)
    {
        var igual = string.Equals(previa.PayloadSha256, huella, StringComparison.OrdinalIgnoreCase);
        RegistroDeEntrada.Anotar(db, previa, reloj.UtcNow, InboundEventType.DuplicateReceived, publico: false, resultado: igual ? "Igual" : "Distinto",
            codigo: igual ? null : ErroresDeTransacciones.OtroContenido(previa.ExternalTransactionId).Code,
            detalle: new { ip = origen.Ip, userAgent = origen.UserAgent, traceId = origen.TraceId });
        await db.SaveChangesAsync(ct);
        return igual
            ? Result.Success(new AcuseDeTransaccionDto(previa.ExternalTransactionId, EstadosDeEntrada.Nombre(previa.Status),
                RutasDeEntrada.Consulta(previa.ExternalTransactionId), false))
            : Result.Failure<AcuseDeTransaccionDto>(ErroresDeTransacciones.OtroContenido(previa.ExternalTransactionId));
    }
}

/// <summary>
/// La huella de un pago para la idempotencia: SHA-256 de su forma canónica (los campos en orden fijo), no de los bytes. Un reintento que
/// cambie espacios o el orden de las propiedades es el mismo pago; uno que cambie un valor, no.
/// </summary>
public static class HuellaDelPago
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public static string De(PagoDeServicioDto pago)
    {
        var canonico = pago with
        {
            TransactionId = pago.TransactionId?.Trim(),
            Servicio = pago.Servicio?.Trim().ToUpperInvariant(),
            // Facturación es el defecto: decirlo o no decirlo es el mismo pago.
            Tipo = TiposDeRegistro.Leer(pago.Tipo) == InboundTransactionKind.Collection ? TiposDeRegistro.Recaudo : null,
            PagadoEn = pago.PagadoEn?.ToUniversalTime(),
        };
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(canonico, Opciones)))).ToLowerInvariant();
    }
}

public static class ErroresDeTransacciones
{
    public static Error OtroContenido(string externo) => new("Integracion.Transaccion.Conflict",
        $"La transacción {externo} ya se recibió con otro contenido. Un transactionId identifica un solo pago.");

    public static Error NoExiste(string externo) => new("Integracion.Transaccion.NotFound", $"No hay una transacción {externo} de este cliente.");
}

/// <summary>Los nombres de los estados como los ve el integrador (contrato §3).</summary>
public static class EstadosDeEntrada
{
    public static string Nombre(InboundTransactionStatus s) => s switch
    {
        InboundTransactionStatus.Received => "Recibido",
        InboundTransactionStatus.Processing => "Procesando",
        InboundTransactionStatus.Retrying => "Reintentando",
        InboundTransactionStatus.InReview => "EnRevision",
        InboundTransactionStatus.Invoiced => "Facturado",
        InboundTransactionStatus.Stopped => "Detenido",
        InboundTransactionStatus.Applied => "Aplicado",
        _ => s.ToString(),
    };

    public static InboundTransactionStatus? Leer(string? nombre) =>
        Enum.GetValues<InboundTransactionStatus>().Cast<InboundTransactionStatus?>()
            .FirstOrDefault(s => string.Equals(Nombre(s!.Value), nombre?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string Aviso(InboundNoticeStatus s) => s switch
    {
        InboundNoticeStatus.Pending => "Pendiente",
        InboundNoticeStatus.Notified => "Avisado",
        InboundNoticeStatus.NotNotified => "SinAviso",
        InboundNoticeStatus.Rejected => "Rechazado",
        _ => s.ToString(),
    };

    public static string Evento(InboundEventType t) => t switch
    {
        InboundEventType.Received => "Recibido",
        InboundEventType.Validation => "Validacion",
        InboundEventType.AttemptStarted => "IntentoIniciado",
        InboundEventType.AttemptFinished => "IntentoTerminado",
        InboundEventType.StatusChanged => "CambioDeEstado",
        InboundEventType.Correction => "Correccion",
        InboundEventType.Reprocess => "Reproceso",
        InboundEventType.WebhookAttempt => "Webhook",
        InboundEventType.Notice => "Aviso",
        InboundEventType.DuplicateReceived => "Repetido",
        _ => t.ToString(),
    };
}

public static class RutasDeEntrada
{
    public const string Prefijo = "/api/integraciones/v1";

    public static string Consulta(string externo) => $"{Prefijo}/transacciones/{Uri.EscapeDataString(externo)}";
}

/// <summary>
/// El único que escribe el registro de una transacción (FR-050) y cambia su estado. Agrega a la unidad de trabajo, no guarda. El detalle
/// pasa por JSON: nunca se le dan cabeceras ni credenciales.
/// </summary>
public static class RegistroDeEntrada
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public static InboundTransactionEvent Anotar(IApplicationDbContext db, InboundTransaction transaccion, DateTime cuando, InboundEventType tipo,
        bool publico, InboundTransactionStatus? de = null, InboundTransactionStatus? a = null, string? resultado = null, int? duracionMs = null,
        string? codigo = null, object? detalle = null, string? actor = null)
    {
        var evento = new InboundTransactionEvent
        {
            Transaction = transaccion, At = cuando, Type = tipo, FromStatus = de, ToStatus = a, Outcome = resultado, DurationMs = duracionMs,
            ErrorCode = codigo, DetailJson = detalle is null ? null : JsonSerializer.Serialize(detalle, Opciones), Actor = actor, IsPublic = publico,
            CreatedAt = cuando, CreatedBy = actor ?? "integracion",
        };
        db.InboundTransactionEvents.Add(evento);
        return evento;
    }

    /// <summary>Cambia el estado y deja el evento <c>CambioDeEstado</c> (público: el integrador ve su transacción avanzar). Encola el webhook del
    /// estado nuevo si lo hay; para eso el cliente tiene que estar cargado (<c>Include(InboundClient)</c>).</summary>
    public static void CambiarEstado(IApplicationDbContext db, InboundTransaction transaccion, InboundTransactionStatus nuevo, DateTime cuando,
        string? codigo = null, string? motivo = null, string? actor = null)
    {
        var anterior = transaccion.Status;
        transaccion.Status = nuevo;
        transaccion.StatusReasonCode = codigo;
        transaccion.StatusReason = motivo is { Length: > 500 } ? motivo[..500] : motivo;
        transaccion.UpdatedAt = cuando;
        transaccion.UpdatedBy = actor ?? "integracion";
        Anotar(db, transaccion, cuando, InboundEventType.StatusChanged, publico: true, de: anterior, a: nuevo, codigo: codigo,
            detalle: motivo is null ? null : new { motivo }, actor: actor);
        // I4: facturada, en revisión y detenida avisan al webhook del cliente (si está cargado, tiene webhook y está suscrito).
        if (anterior != nuevo && EventosDeWebhook.DelEstado(nuevo) is { } evento)
            ColaDeWebhooks.Encolar(db, transaccion, evento, cuando, nuevo == InboundTransactionStatus.Applied ? EventosDeWebhook.Aplicada : null);
    }
}
