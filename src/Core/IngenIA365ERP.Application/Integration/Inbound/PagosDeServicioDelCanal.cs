using System.Text.Json;
using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Enums.Transport;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Integration.Inbound;

// Feature 033, I5 (FR-006; decisión del dueño del 2026-12-03): la app del asociado (021) paga servicios por su API de servicio con el mismo
// contrato que un integrador externo y queda registrada como el cliente de tipo «Canal» de la cooperativa: un solo procesamiento, un solo
// tablero. Por cada pago la app manda un registro por tipo —uno de facturación y otro de recaudo—, cada uno con su identificador.

/// <summary>
/// El cliente «Canal» de la cooperativa: lo busca y, la primera vez, lo crea (configuración en la cooperativa e identidad en la base
/// administrativa, sin secretos: el canal entra con su JWT de servicio). Nace admitiendo los dos tipos y sin medio de pago: hasta que la
/// cooperativa lo configure, lo que llega queda en revisión, nunca se pierde.
/// </summary>
public static class ClienteDelCanal
{
    public const string Nombre = "Canal digital";

    public static async Task<Result<InboundClient>> ObtenerAsync(IApplicationDbContext db, IAdminDbContext admin, ICurrentTenantService cooperativa,
        DateTime ahora, CancellationToken ct)
    {
        var existente = await db.InboundClients.FirstOrDefaultAsync(c => c.Kind == InboundClientKind.Channel, ct);
        if (existente is not null) return Result.Success(existente);
        if (!Guid.TryParse(cooperativa.TenantId, out var tenant)) return Result.Failure<InboundClient>(ErroresDeIntegracionEntrada.SinCooperativa());

        var publicId = Guid.NewGuid();
        var clientId = SecretosDeIntegracion.NuevoClientId();
        var cliente = new InboundClient
        {
            PublicId = publicId, ClientId = clientId, Name = Nombre, Kind = InboundClientKind.Channel, AllowedKinds = InboundKinds.All,
            NoticePolicy = InboundNoticePolicy.Never, CreatedAt = ahora, CreatedBy = "canal",
        };
        db.InboundClients.Add(cliente);
        await db.SaveChangesAsync(ct);
        admin.IntegrationClients.Add(new IntegrationClient
        {
            PublicId = publicId, ClientId = clientId, TenantId = tenant, Name = Nombre, Kind = InboundClientKind.Channel,
            Status = InboundClientStatus.Active, Scopes = InboundScopes.All, CreatedAt = ahora, CreatedBy = "canal",
        });
        await admin.SaveChangesAsync(ct);
        return Result.Success(cliente);
    }
}

/// <summary>
/// <c>POST /api/canal/v1/people/{persona}/service-payments</c>: un registro de la app del asociado. El pagador es la persona de la ruta (lo pone
/// el ERP, no la app); lo demás es el contrato de siempre, con su <c>tipo</c>.
/// </summary>
public sealed record RegisterChannelServicePaymentCommand(Guid PersonPublicId, PagoDeServicioDto Pago) : IRequest<Result<AcuseDeTransaccionDto>>;

public sealed class RegisterChannelServicePaymentCommandValidator : AbstractValidator<RegisterChannelServicePaymentCommand>
{
    public RegisterChannelServicePaymentCommandValidator()
    {
        RuleFor(x => x.PersonPublicId).NotEmpty();
        RuleFor(x => x.Pago).NotNull();
    }
}

public sealed class RegisterChannelServicePaymentCommandHandler(IApplicationDbContext db, IAdminDbContext admin, ICurrentTenantService cooperativa,
    IDateTimeService reloj, ISender sender) : IRequestHandler<RegisterChannelServicePaymentCommand, Result<AcuseDeTransaccionDto>>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Error PersonaNoExiste() => new("Integracion.Canal.PersonaNoExiste", "La persona del pago no existe en la cooperativa.");

    public async Task<Result<AcuseDeTransaccionDto>> Handle(RegisterChannelServicePaymentCommand request, CancellationToken ct)
    {
        var persona = await db.People.AsNoTracking().Where(p => p.PublicId == request.PersonPublicId)
            .Select(p => new { p.IdType, p.TaxId, p.FirstName, p.LastName, p.BusinessName }).FirstOrDefaultAsync(ct);
        if (persona is null) return Result.Failure<AcuseDeTransaccionDto>(PersonaNoExiste());
        var cliente = await ClienteDelCanal.ObtenerAsync(db, admin, cooperativa, reloj.UtcNow, ct);
        if (cliente.IsFailure) return Result.Failure<AcuseDeTransaccionDto>(cliente.Error);

        var nombre = string.IsNullOrWhiteSpace(persona.BusinessName) ? $"{persona.FirstName} {persona.LastName}".Trim() : persona.BusinessName.Trim();
        var pago = request.Pago with { Pagador = new PagadorDelPagoDto(persona.IdType, persona.TaxId, nombre.Length > 150 ? nombre[..150] : nombre) };
        return await sender.Send(new RegisterInboundServicePaymentCommand(cliente.Value.PublicId, pago, JsonSerializer.Serialize(pago, Json),
            new OrigenDeLaPeticion(null, "canal-digital", null)), ct);
    }
}

/// <summary>El estado de un registro del canal, como lo ve un integrador (sólo lo público).</summary>
public sealed record GetChannelServicePaymentQuery(Guid PersonPublicId, string TransactionId) : IRequest<Result<TransaccionEntranteDto>>;

public sealed class GetChannelServicePaymentQueryHandler(IApplicationDbContext db, ISender sender)
    : IRequestHandler<GetChannelServicePaymentQuery, Result<TransaccionEntranteDto>>
{
    public async Task<Result<TransaccionEntranteDto>> Handle(GetChannelServicePaymentQuery request, CancellationToken ct)
    {
        var cliente = await db.InboundClients.AsNoTracking().Where(c => c.Kind == InboundClientKind.Channel).Select(c => (Guid?)c.PublicId)
            .FirstOrDefaultAsync(ct);
        if (cliente is null) return Result.Failure<TransaccionEntranteDto>(ErroresDeTransacciones.NoExiste(request.TransactionId));
        // Sólo las de esa persona: el cuerpo guardado lleva su documento como pagador.
        var documento = await db.People.AsNoTracking().Where(p => p.PublicId == request.PersonPublicId).Select(p => p.TaxId).FirstOrDefaultAsync(ct);
        var r = await sender.Send(new GetInboundTransactionQuery(cliente, request.TransactionId), ct);
        if (r.IsFailure) return r;
        var cuerpo = await db.InboundTransactions.AsNoTracking()
            .Where(t => t.InboundClient!.PublicId == cliente && t.ExternalTransactionId == request.TransactionId.Trim()).Select(t => t.PayloadJson)
            .FirstOrDefaultAsync(ct);
        var pagador = cuerpo is null ? null : JsonSerializer.Deserialize<PagoDeServicioDto>(cuerpo, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.Pagador;
        return documento is not null && pagador?.Numero == documento
            ? r
            : Result.Failure<TransaccionEntranteDto>(ErroresDeTransacciones.NoExiste(request.TransactionId));
    }
}

/// <summary>
/// Lo que la app puede ofrecer pagar: los vehículos de la persona y los servicios o conceptos del cliente «Canal», con el destino de pasarela
/// del concepto publicado «Servicios del vehículo» (nulo: la cooperativa no publicó el pago de servicios y la app sólo los muestra).
/// </summary>
public sealed record CatalogoDeServiciosDelCanalDto(IReadOnlyList<VehiculoDelCanalDto> Vehiculos, IReadOnlyList<ServicioDelCanalDto> Servicios,
    Channel.Service.ChannelDestinationDto? Destino = null);

/// <param name="PreciosPorServicio">El precio de cada servicio de facturación para ese vehículo, por código: el pactado de su suscripción o, si no
/// tiene, el de Comercial con impuestos (2026-12-16). Un servicio de facturación sin precio aquí no se puede pagar en la app.</param>
/// <param name="Combos">Los servicios que juntos cuestan menos (promoción «Precio de paquete» de Comercial).</param>
public sealed record VehiculoDelCanalDto(string Placa, string NumeroInterno, string? Lateral,
    IReadOnlyDictionary<string, decimal> PreciosPorServicio, IReadOnlyList<ComboDelCanalDto> Combos);

/// <param name="Codigo">El que la app manda en <c>servicio</c>.</param>
/// <param name="Tipo"><c>Facturacion</c> o <c>Recaudo</c>: la app lo manda en <c>tipo</c>.</param>
/// <param name="ValorMaximo">El tope del concepto de recaudo, si lo tiene.</param>
public sealed record ServicioDelCanalDto(string Codigo, string Tipo, string Nombre, decimal? ValorMaximo);

public sealed record GetChannelServiceCatalogQuery(Guid PersonPublicId) : IRequest<Result<CatalogoDeServiciosDelCanalDto>>;

public sealed class GetChannelServiceCatalogQueryHandler(IApplicationDbContext db, IDateTimeService reloj, PrecioDeServicioDelCanal precioDeComercial)
    : IRequestHandler<GetChannelServiceCatalogQuery, Result<CatalogoDeServiciosDelCanalDto>>
{
    public async Task<Result<CatalogoDeServiciosDelCanalDto>> Handle(GetChannelServiceCatalogQuery request, CancellationToken ct)
    {
        // Como los conceptos publicados: la habilitación de la persona se verifica en vivo.
        var habilitada = await Channel.Service.PersonaDelCanal.HabilitadaAsync(db, request.PersonPublicId, ct);
        if (habilitada is null) return Result.Failure<CatalogoDeServiciosDelCanalDto>(Channel.Service.PersonaDelCanal.ErrorNoHabilitada);
        int? personaId = habilitada.Id;
        var vacio = new CatalogoDeServiciosDelCanalDto([], []);
        var cliente = await db.InboundClients.AsNoTracking().Where(c => c.Kind == InboundClientKind.Channel).Select(c => new { c.Id, c.AllowedKinds })
            .FirstOrDefaultAsync(ct);
        if (cliente is null) return Result.Success(vacio);

        var equivalencias = await db.InboundServiceMappings.AsNoTracking().Where(m => m.InboundClientId == cliente.Id && !m.IsDeleted).ToListAsync(ct);
        var servicioIds = equivalencias.Where(m => m.TransportServiceId is not null).Select(m => m.TransportServiceId!.Value).ToList();
        var servicios = await db.TransportServices.AsNoTracking().Where(s => servicioIds.Contains(s.Id) && s.IsActive)
            .ToDictionaryAsync(s => s.Id, s => new { s.Name, s.ProductPublicId }, ct);
        var conceptoIds = equivalencias.Where(m => m.MiscConceptId is not null).Select(m => m.MiscConceptId!.Value).ToList();
        var conceptos = await db.MiscConcepts.AsNoTracking()
            .Where(c => conceptoIds.Contains(c.Id) && c.Status == ReceiptsCatalogStatus.Active && c.Direction == MiscConceptDirection.Income)
            .ToDictionaryAsync(c => c.Id, c => new { c.Name, c.MaxAmount }, ct);

        var ofrecidos = new List<ServicioDelCanalDto>();
        foreach (var m in equivalencias.OrderBy(x => x.Kind).ThenBy(x => x.ExternalCode))
        {
            if ((cliente.AllowedKinds & TiposDeRegistro.Mascara(m.Kind)) == 0) continue;
            if (m.Kind == InboundTransactionKind.Collection)
            {
                if (m.MiscConceptId is int c && conceptos.TryGetValue(c, out var k))
                    ofrecidos.Add(new ServicioDelCanalDto(m.ExternalCode, TiposDeRegistro.Recaudo, k.Name, k.MaxAmount));
            }
            else if (m.TransportServiceId is int s && servicios.TryGetValue(s, out var servicio))
            {
                ofrecidos.Add(new ServicioDelCanalDto(m.ExternalCode, TiposDeRegistro.Facturacion, servicio.Name, null));
            }
        }

        // Los vehículos vivos de los que es propietaria, con el precio de cada servicio: el pactado de la suscripción o el de Comercial.
        var hoy = reloj.HoyLocal;
        var vehiculos = await db.Vehicles.AsNoTracking().Where(v => v.OwnerPersonId == personaId && v.Status != VehicleStatus.Retired)
            .OrderBy(v => v.InternalNumber).Select(v => new { v.Id, v.Plate, v.InternalNumber, v.RadioCode }).ToListAsync(ct);
        var ids = vehiculos.Select(v => v.Id).ToList();
        var suscripciones = await db.VehicleSubscriptions.AsNoTracking().Include(x => x.Prices)
            .Where(x => ids.Contains(x.VehicleId) && servicioIds.Contains(x.ServiceId) && x.From <= hoy && (x.To == null || x.To >= hoy))
            .ToListAsync(ct);
        var codigosPorServicio = equivalencias.Where(m => m.Kind == InboundTransactionKind.ServicePayment && m.TransportServiceId is not null)
            .GroupBy(m => m.TransportServiceId!.Value).ToDictionary(g => g.Key, g => g.Select(m => m.ExternalCode).ToList());

        var deComercial = vehiculos.Count == 0
            ? new Dictionary<Guid, decimal>()
            : await precioDeComercial.DeAsync(habilitada.Id, servicios.Values.Select(s => s.ProductPublicId).Distinct().ToList(), hoy, ct);

        var lista = new List<VehiculoDelCanalDto>(vehiculos.Count);
        foreach (var v in vehiculos)
        {
            var pactados = new Dictionary<int, decimal>();
            var precios = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (var (servicioId, codigos) in codigosPorServicio)
                if (servicios.TryGetValue(servicioId, out var s) && deComercial.TryGetValue(s.ProductPublicId, out var general))
                    foreach (var codigo in codigos) precios[codigo] = general;
            foreach (var s in suscripciones.Where(x => x.VehicleId == v.Id))
                if (s.Prices.FirstOrDefault(p => !p.IsDeleted && p.VigenteEn(hoy)) is { } precio && codigosPorServicio.TryGetValue(s.ServiceId, out var codigos))
                {
                    pactados[s.ServiceId] = precio.Price;
                    foreach (var codigo in codigos) precios[codigo] = precio.Price;
                }
            var porPreciar = codigosPorServicio.Where(x => servicios.ContainsKey(x.Key))
                .Select(x => new ServicioPorPreciar(x.Value[0], servicios[x.Key].Name, servicios[x.Key].ProductPublicId,
                    pactados.TryGetValue(x.Key, out var pactado) ? pactado : null)).ToList();
            var combos = await precioDeComercial.CombosAsync(habilitada.Id, porPreciar, precios, hoy, ct);
            lista.Add(new VehiculoDelCanalDto(v.Plate, v.InternalNumber, v.RadioCode, precios, combos));
        }
        var destino = await (from c in db.ChannelPublishedConcepts.AsNoTracking()
                             join d in db.ChannelPaymentDestinations.AsNoTracking() on c.DestinationId equals (int?)d.Id
                             where c.Kind == Domain.Enums.Channel.ConceptKind.VehicleService && !c.IsDeleted && d.IsActive && !d.IsDeleted
                             orderby c.Id
                             select new Channel.Service.ChannelDestinationDto(d.PublicId, d.SitePublicId, d.Name, d.OfferPse, d.OfferCard))
            .FirstOrDefaultAsync(ct);
        return Result.Success(new CatalogoDeServiciosDelCanalDto(lista, ofrecidos, destino));
    }
}

// ---------------------------------------------------------------- el pago de servicios de la app

/// <summary>
/// La clave de un renglón de servicio en un pago del canal: <c>SERVICE:{F|R}:{código}:{vehículo}</c> (F facturación, R recaudo; el vehículo es la
/// placa, el lateral o el número interno, y puede ir vacío en recaudo). Un combo lleva los códigos unidos por «+» (<see cref="CombosDeServicios"/>)
/// y es un solo renglón, un solo registro y una sola factura. Nunca va al aviso de pago de Recaudo: un pago de servicios es aparte.
/// </summary>
public static class ClaveDeServicioDelCanal
{
    public const string Prefijo = "SERVICE:";

    public static bool Es(string? clave) => clave?.StartsWith(Prefijo, StringComparison.Ordinal) == true;

    public static string Armar(InboundTransactionKind tipo, string codigo, string? vehiculo) =>
        $"{Prefijo}{(tipo == InboundTransactionKind.Collection ? "R" : "F")}:{codigo.Trim().ToUpperInvariant()}:{vehiculo?.Trim() ?? string.Empty}";

    public static (InboundTransactionKind Tipo, string Codigo, string? Vehiculo)? Leer(string? clave)
    {
        if (!Es(clave)) return null;
        var partes = clave![Prefijo.Length..].Split(':', 3);
        if (partes.Length != 3 || partes[1].Length == 0) return null;
        InboundTransactionKind? tipo = partes[0] switch
        {
            "F" => InboundTransactionKind.ServicePayment,
            "R" => InboundTransactionKind.Collection,
            _ => null,
        };
        if (tipo is null || (tipo == InboundTransactionKind.ServicePayment && partes[2].Length == 0)) return null;
        return (tipo.Value, partes[1], partes[2].Length == 0 ? null : partes[2]);
    }
}

/// <summary>Un renglón del pago de servicios de la app: su clave <c>SERVICE:…</c> y su valor en pesos enteros.</summary>
public sealed record RenglonDeServicioDelCanalDto(string ConceptKey, decimal Amount);

/// <summary>
/// El único que arma los registros de un pago de servicios de la app (lo usan el aviso del canal y la conciliación del archivo de la pasarela):
/// uno por renglón, en su orden, con el identificador <c>{referencia}-{n}</c>. Del mismo pago salen siempre los mismos registros, así el aviso
/// y el archivo no registran dos veces.
/// </summary>
public static class RegistrosDelPagoDelCanal
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Identificador(string referencia, int n) => $"{referencia}-{n}";

    public static IReadOnlyList<PagoDeServicioDto> Armar(string referencia, DateTimeOffset aprobadoEn, string? autorizacion, PagadorDelPagoDto pagador,
        IReadOnlyList<RenglonDeServicioDelCanalDto> renglones) =>
        renglones.Select((r, i) =>
        {
            var clave = ClaveDeServicioDelCanal.Leer(r.ConceptKey)!.Value;
            return new PagoDeServicioDto(Identificador(referencia, i + 1),
                clave.Vehiculo is null ? null : new VehiculoDelPagoDto(clave.Vehiculo, null), clave.Codigo, r.Amount, aprobadoEn,
                new MedioDelPagoDto("PASARELA", string.IsNullOrWhiteSpace(autorizacion) ? referencia : $"{referencia} · {autorizacion.Trim()}"),
                pagador, null, $"Pago en línea {referencia}", TiposDeRegistro.Nombre(clave.Tipo));
        }).ToList();

    public static async Task<PagadorDelPagoDto?> PagadorAsync(IApplicationDbContext db, Guid persona, CancellationToken ct)
    {
        var p = await db.People.AsNoTracking().Where(x => x.PublicId == persona)
            .Select(x => new { x.IdType, x.TaxId, x.FirstName, x.LastName, x.BusinessName }).FirstOrDefaultAsync(ct);
        if (p is null) return null;
        var nombre = string.IsNullOrWhiteSpace(p.BusinessName) ? $"{p.FirstName} {p.LastName}".Trim() : p.BusinessName.Trim();
        return new PagadorDelPagoDto(p.IdType, p.TaxId, nombre.Length > 150 ? nombre[..150] : nombre);
    }

    /// <summary>Si ya entraron registros de ese pago (cualquier <c>{referencia}-n</c> del cliente «Canal»).</summary>
    public static async Task<bool> HayRegistrosAsync(IApplicationDbContext db, string referencia, CancellationToken ct)
    {
        var prefijo = referencia + "-";
        return await db.InboundTransactions.AsNoTracking()
            .AnyAsync(t => t.InboundClient!.Kind == InboundClientKind.Channel && t.ExternalTransactionId.StartsWith(prefijo), ct);
    }

    /// <summary>
    /// Para la conciliación del archivo: agrega a la unidad de trabajo los registros que falten (no guarda; quien llama guarda en su transacción).
    /// El barrido los procesa por <c>NextAttemptAt</c>.
    /// </summary>
    public static async Task AgregarFaltantesAsync(IApplicationDbContext db, IAdminDbContext admin, ICurrentTenantService cooperativa, DateTime ahora,
        IReadOnlyList<PagoDeServicioDto> registros, CancellationToken ct)
    {
        var cliente = await ClienteDelCanal.ObtenerAsync(db, admin, cooperativa, ahora, ct);
        if (cliente.IsFailure) return;
        var ids = registros.Select(r => r.TransactionId!).ToList();
        var ya = await db.InboundTransactions.AsNoTracking().Where(t => t.InboundClientId == cliente.Value.Id && ids.Contains(t.ExternalTransactionId))
            .Select(t => t.ExternalTransactionId).ToListAsync(ct);
        foreach (var r in registros.Where(r => !ya.Contains(r.TransactionId!)))
        {
            var t = new InboundTransaction
            {
                InboundClientId = cliente.Value.Id, ExternalTransactionId = r.TransactionId!, Kind = TiposDeRegistro.Leer(r.Tipo) ?? InboundTransactionKind.ServicePayment,
                Status = InboundTransactionStatus.Received, PayloadJson = JsonSerializer.Serialize(r, Json), PayloadSha256 = HuellaDelPago.De(r), ReceivedAt = ahora,
                NextAttemptAt = ahora, CreatedAt = ahora, CreatedBy = "integracion",
            };
            db.InboundTransactions.Add(t);
            RegistroDeEntrada.Anotar(db, t, ahora, InboundEventType.Received, publico: true, a: InboundTransactionStatus.Received,
                detalle: new { origen = "conciliacion-de-la-pasarela" });
        }
    }
}

/// <summary>
/// <c>POST /api/canal/v1/people/{persona}/service-payment-notices</c>: el canal avisa un pago de servicios que la pasarela aprobó. El ERP arma un
/// registro por renglón (facturación o recaudo, según el servicio) y los registra; repetir el aviso devuelve los mismos acuses.
/// </summary>
public sealed record RegisterChannelServicePaymentNoticeCommand(
    Guid PersonPublicId,
    string Reference,
    decimal Total,
    DateTimeOffset ApprovedAt,
    string? Authorization,
    IReadOnlyList<RenglonDeServicioDelCanalDto> Items) : IRequest<Result<IReadOnlyList<AcuseDeTransaccionDto>>>;

public sealed class RegisterChannelServicePaymentNoticeCommandValidator : AbstractValidator<RegisterChannelServicePaymentNoticeCommand>
{
    public RegisterChannelServicePaymentNoticeCommandValidator()
    {
        RuleFor(x => x.PersonPublicId).NotEmpty();
        RuleFor(x => x.Reference).NotEmpty().Matches("^[A-Z0-9]{1,32}$").WithMessage("La referencia es alfanumérica en mayúscula, de hasta 32 caracteres.");
        RuleFor(x => x.Total).GreaterThan(0m).Must(v => decimal.Truncate(v) == v).WithMessage("El total va en pesos enteros.");
        RuleFor(x => x.Items).NotEmpty().Must(i => i.Count <= 20).WithMessage("Un pago de servicios lleva entre 1 y 20 renglones.");
        RuleForEach(x => x.Items).ChildRules(i =>
        {
            i.RuleFor(x => x.ConceptKey).Must(k => ClaveDeServicioDelCanal.Leer(k) is not null)
                .WithMessage("La clave del renglón tiene la forma SERVICE:{F|R}:{código}:{vehículo}.");
            i.RuleFor(x => x.Amount).GreaterThan(0m).Must(v => decimal.Truncate(v) == v).WithMessage("El valor va en pesos enteros.");
        });
        RuleFor(x => x).Must(x => x.Items is null || x.Items.Sum(i => i.Amount) == x.Total).WithName("items")
            .WithMessage("La suma de los renglones no coincide con el total del pago.");
        RuleFor(x => x.Authorization).MaximumLength(60);
    }
}

public sealed class RegisterChannelServicePaymentNoticeCommandHandler(IApplicationDbContext db, IAdminDbContext admin, ICurrentTenantService cooperativa,
    IDateTimeService reloj, ISender sender) : IRequestHandler<RegisterChannelServicePaymentNoticeCommand, Result<IReadOnlyList<AcuseDeTransaccionDto>>>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<IReadOnlyList<AcuseDeTransaccionDto>>> Handle(RegisterChannelServicePaymentNoticeCommand request, CancellationToken ct)
    {
        // La persona puede haber perdido la habilitación después de pagar: el pago igual se registra.
        var pagador = await RegistrosDelPagoDelCanal.PagadorAsync(db, request.PersonPublicId, ct);
        if (pagador is null) return Result.Failure<IReadOnlyList<AcuseDeTransaccionDto>>(RegisterChannelServicePaymentCommandHandler.PersonaNoExiste());
        var cliente = await ClienteDelCanal.ObtenerAsync(db, admin, cooperativa, reloj.UtcNow, ct);
        if (cliente.IsFailure) return Result.Failure<IReadOnlyList<AcuseDeTransaccionDto>>(cliente.Error);

        var acuses = new List<AcuseDeTransaccionDto>();
        foreach (var pago in RegistrosDelPagoDelCanal.Armar(request.Reference, request.ApprovedAt, request.Authorization, pagador, request.Items))
        {
            var r = await sender.Send(new RegisterInboundServicePaymentCommand(cliente.Value.PublicId, pago, JsonSerializer.Serialize(pago, Json),
                new OrigenDeLaPeticion(null, "canal-digital", null)), ct);
            if (r.IsFailure) return Result.Failure<IReadOnlyList<AcuseDeTransaccionDto>>(r.Error);
            acuses.Add(r.Value);
        }
        return Result.Success<IReadOnlyList<AcuseDeTransaccionDto>>(acuses);
    }
}
