using System.Diagnostics;
using System.Text.Json;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Mensajeria;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Personas;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Application.Platform.Modules;
using IngenIA365ERP.Application.Transport.Notifications;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Entities.Transport;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Enums.Transport;
using IngenIA365ERP.Domain.Platform;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.Integration.Inbound;

// Feature 033, I2 (plan §3.4; research R1–R5): el procesador de las transacciones entrantes. Toma la fila con su arrendamiento, factura por
// Comercial (borrador, pago, confirmación), deja que Transporte cree el cargo y decida el aviso con la decisión del cliente, y registra cada paso.

/// <summary>
/// El arrendamiento por fila de <c>COR_InboundTransactions</c>: la cola, el barrido y el reproceso no procesan la misma transacción a la vez. La
/// implementación de Persistence es un <c>UPDATE … WHERE Id = @id AND (LockedUntil IS NULL OR LockedUntil &lt; @ahora) AND Status IN (Recibido,
/// Reintentando) AND NextAttemptAt &lt;= @ahora</c> (<c>ExecuteUpdateAsync</c>, portable). Se toma <b>antes</b> de cargar la fila.
/// </summary>
public interface IArrendamientoDeEntrada
{
    Task<bool> TomarAsync(int transaccionId, DateTime ahora, DateTime hasta, CancellationToken ct);
}

/// <summary>Las esperas entre intentos por fallas transitorias: 1, 5, 15, 30 min, 1, 2, 6 h y después cada 12 h hasta el tope.</summary>
public static class EsperasDeEntrada
{
    private static readonly TimeSpan[] Esperas =
    [
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(1), TimeSpan.FromHours(2), TimeSpan.FromHours(6),
    ];

    public static readonly TimeSpan Arrendamiento = TimeSpan.FromMinutes(5);

    public static TimeSpan Tras(int intento) => intento <= 0 ? Esperas[0] : intento <= Esperas.Length ? Esperas[intento - 1] : TimeSpan.FromHours(12);
}

/// <summary>La corrección de una transacción en revisión (FR-041): lo que reemplaza a lo recibido al procesar; lo recibido no se toca.</summary>
public sealed record CorreccionDeEntradaDto(string? VehiculoReferencia, string? PlacaExterno, string? Servicio);

/// <summary>Los motivos de revisión (códigos estables; el texto va al lado).</summary>
public static class MotivosDeRevision
{
    public const string TransporteApagado = "Integracion.TransporteApagado";
    public const string ClienteSinMedio = "Integracion.ClienteSinMedio";
    public const string ClienteSinResponsable = "Integracion.ClienteSinResponsable";
    public const string ServicioSinEquivalencia = "Integracion.ServicioSinEquivalencia";
    public const string VehiculoNoResuelto = "Integracion.VehiculoNoResuelto";
    public const string FaltaPlacaDelExterno = "Integracion.FaltaPlacaDelExterno";
    public const string SinPoliticaDeFacturacion = "Integracion.SinPoliticaDeFacturacion";
    public const string ValorNoCuadra = "Integracion.ValorNoCuadra";
    public const string VentaPendienteDeAprobacion = "Integracion.VentaPendienteDeAprobacion";
    public const string CuerpoIlegible = "Integracion.CuerpoIlegible";
    public const string VentaRechazada = "Integracion.VentaRechazada";
    public const string ConceptoSinEquivalencia = "Integracion.ConceptoSinEquivalencia";
    public const string PagadorNoResuelto = "Integracion.PagadorNoResuelto";
    public const string SinSucursal = "Integracion.SinSucursal";
}

/// <summary>Lo que pasó con un intento.</summary>
public sealed record ResultadoDeEntradaDto(bool Intentado, string Estado, string? Codigo);

/// <summary>Procesa una transacción entrante si le toca (<c>Recibido</c> o <c>Reintentando</c> con su espera cumplida y libre).</summary>
public sealed record ProcessInboundTransactionCommand(Guid PublicId) : IRequest<Result<ResultadoDeEntradaDto>>;

public sealed class ProcessInboundTransactionCommandHandler(
    IApplicationDbContext db,
    ISender sender,
    FacturasDeServicios facturas,
    IReferenciaDeLineaDeVenta referencias,
    EmisionDeSolicitudDeConector emision,
    ContextoDeAvisoEntrante contexto,
    IArrendamientoDeEntrada arrendamiento,
    TopeDeIntentos topes,
    IAlertas alertas,
    IDateTimeService reloj,
    ILogger<ProcessInboundTransactionCommandHandler> logger,
    IModulosHabilitados? modulos = null,
    PublicacionDeAvisos? publicacion = null) : IRequestHandler<ProcessInboundTransactionCommand, Result<ResultadoDeEntradaDto>>
{
    public const string PrefijoDeReferencia = "INT:";

    /// <summary>La referencia externa de la venta: corta (cabe en los 60 de Comercial) y estable en todos los intentos.</summary>
    public static string Referencia(Guid transaccion) => $"{PrefijoDeReferencia}{transaccion:N}";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<ResultadoDeEntradaDto>> Handle(ProcessInboundTransactionCommand request, CancellationToken ct)
    {
        var ahora = reloj.UtcNow;
        var fila = await db.InboundTransactions.AsNoTracking().Where(t => t.PublicId == request.PublicId)
            .Select(t => new { t.Id, t.Status }).FirstOrDefaultAsync(ct);
        if (fila is null) return Result.Failure<ResultadoDeEntradaDto>(ErroresDeTransacciones.NoExiste(request.PublicId.ToString("D")));
        if (fila.Status is not (InboundTransactionStatus.Received or InboundTransactionStatus.Retrying)
            || !await arrendamiento.TomarAsync(fila.Id, ahora, ahora + EsperasDeEntrada.Arrendamiento, ct))
            return Result.Success(new ResultadoDeEntradaDto(false, EstadosDeEntrada.Nombre(fila.Status), null));

        var t = await db.InboundTransactions.Include(x => x.InboundClient).FirstAsync(x => x.Id == fila.Id, ct);
        t.Attempts++;
        t.LockedUntil = ahora + EsperasDeEntrada.Arrendamiento;
        RegistroDeEntrada.CambiarEstado(db, t, InboundTransactionStatus.Processing, ahora);
        RegistroDeEntrada.Anotar(db, t, ahora, InboundEventType.AttemptStarted, publico: false, resultado: $"Intento {t.Attempts}");
        await db.SaveChangesAsync(ct);

        var cronometro = Stopwatch.StartNew();
        Desenlace desenlace;
        try
        {
            desenlace = t.Kind == InboundTransactionKind.Collection ? await RecaudarAsync(t, ct) : await FacturarAsync(t, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "[Integracion.Entrada.FallaTransitoria] {Transaccion} intento {Intento}.", t.PublicId, t.Attempts);
            desenlace = Desenlace.Transitoria(ex.GetType().Name, Recortar(ex.Message, 400));
        }
        finally
        {
            contexto.NoAvisarPor = null;
        }

        // Lo que Comercial dejó a medias sin guardar no se arrastra; la transacción se relee para escribir el desenlace.
        db.DescartarCambios();
        t = await db.InboundTransactions.Include(x => x.InboundClient).FirstAsync(x => x.Id == fila.Id, ct);
        await RegistrarAsync(t, desenlace, (int)cronometro.ElapsedMilliseconds, ct);
        await db.SaveChangesAsync(ct);
        await ColaDeWebhooks.AvisarPendientesAsync(db, publicacion, t.Id, "entrada", ct);
        if (t.Status == InboundTransactionStatus.Retrying)
            logger.LogInformation("[Integracion.Entrada.Reintento] {Transaccion} intento {Intento}: {Codigo}; sigue {Siguiente:o}.",
                t.PublicId, t.Attempts, desenlace.Codigo, t.NextAttemptAt);
        return Result.Success(new ResultadoDeEntradaDto(true, EstadosDeEntrada.Nombre(t.Status), desenlace.Codigo));
    }

    // ------------------------------------------------------------------------------------------------ el intento --

    private sealed record Responsable(int Id, Guid PublicId, Guid? CentralUserId, string Nombre, string? Email);

    private async Task<Responsable?> ResponsableAsync(InboundClient cliente, CancellationToken ct) =>
        cliente.ResponsibleUserId is not int id ? null
            : await db.Users.AsNoTracking().Where(u => u.Id == id && u.IsActive)
                .Select(u => new Responsable(u.Id, u.PublicId, u.CentralUserId, u.Email ?? u.Username, u.Email)).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Mientras se factura, el actor es la persona responsable del cliente (en segundo plano, por <see cref="ContextoAmbiental"/>): Comercial
    /// registra y confirma a su nombre, y la auditoría dice «Proceso de integración en nombre de …». Sin contexto ambiental, nada cambia.
    /// </summary>
    private static IDisposable? EnNombreDe(Responsable r)
    {
        if (ContextoAmbiental.Cooperativa is not { } cooperativa || ContextoAmbiental.Origen is not { } origen) return null;
        var nombre = $"{Actor.NombreDelProceso} en nombre de {r.Nombre}";
        var actor = new Actor(ActorKind.Person, r.Id, r.PublicId, r.CentralUserId, nombre.Length > 150 ? nombre[..150] : nombre, r.Email,
            ExecutionChannel.Process, origen, null, "Pago recibido por integración");
        return ContextoAmbiental.Fijar(cooperativa, actor, origen);
    }

    private async Task<Desenlace> FacturarAsync(InboundTransaction t, CancellationToken ct)
    {
        PagoDeServicioDto? pago;
        try
        {
            pago = JsonSerializer.Deserialize<PagoDeServicioDto>(t.PayloadJson, Json);
        }
        catch (JsonException)
        {
            pago = null;
        }
        if (pago is null) return Desenlace.Revision(MotivosDeRevision.CuerpoIlegible, "El cuerpo guardado no se puede leer.");
        var correccion = t.CorrectionJson is null ? null : JsonSerializer.Deserialize<CorreccionDeEntradaDto>(t.CorrectionJson, Json);

        var cliente = t.InboundClient!;
        if (modulos is not null && !(await modulos.DeLaCooperativaActualAsync(ct)).Contains(ModulosHabilitables.Transporte))
            return Desenlace.Revision(MotivosDeRevision.TransporteApagado, "Transporte no está encendido en la cooperativa.");
        var medio = cliente.PaymentMeansId is int medioId
            ? await db.PaymentMeans.AsNoTracking().Where(m => m.Id == medioId && m.IsActive).Select(m => (Guid?)m.PublicId).FirstOrDefaultAsync(ct)
            : null;
        if (medio is null) return Desenlace.Revision(MotivosDeRevision.ClienteSinMedio, "El cliente no tiene un medio de pago activo configurado.");

        // Comercial factura a nombre de una persona: la responsable del cliente. El proceso no tiene usuario y no se le crea uno.
        var responsable = await ResponsableAsync(cliente, ct);
        if (responsable is null)
            return Desenlace.Revision(MotivosDeRevision.ClienteSinResponsable,
                "El cliente no tiene una persona responsable activa: las facturas se crean y confirman a su nombre.");
        using var enSuNombre = EnNombreDe(responsable);

        // El servicio: el código del integrador por su equivalencia en la cooperativa. Un combo («APP+RADIO») trae varios: una línea por servicio.
        var codigos = CombosDeServicios.Leer((correccion?.Servicio ?? pago.Servicio ?? string.Empty).Trim().ToUpperInvariant());
        var servicios = new List<TransportService>(codigos.Count);
        foreach (var codigo in codigos)
        {
            var servicioId = await db.InboundServiceMappings.AsNoTracking()
                .Where(m => m.InboundClientId == cliente.Id && m.ExternalCode == codigo).Select(m => (int?)m.TransportServiceId).FirstOrDefaultAsync(ct);
            var equivalente = servicioId is int sid ? await db.TransportServices.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid && s.IsActive, ct) : null;
            if (equivalente is null)
                return Desenlace.Revision(MotivosDeRevision.ServicioSinEquivalencia, $"El servicio «{codigo}» no tiene un servicio activo equivalente en la cooperativa.");
            if (servicios.All(s => s.Id != equivalente.Id)) servicios.Add(equivalente);
        }
        if (servicios.Count == 0) return Desenlace.Revision(MotivosDeRevision.ServicioSinEquivalencia, "El registro no trae el servicio.");
        var servicio = servicios[0];
        var esCombo = servicios.Count > 1;

        // El vehículo: la misma regla de la venta en caja (placa, lateral o número interno; un externo con su lateral y su placa).
        var referenciaDigitada = (correccion?.VehiculoReferencia ?? pago.Vehiculo?.Referencia ?? string.Empty).Trim();
        var placaExterna = (correccion?.PlacaExterno ?? pago.Vehiculo?.PlacaExterno)?.Trim();
        var texto = string.IsNullOrEmpty(placaExterna) ? referenciaDigitada : $"{referenciaDigitada}{ReferenciaDeLinea.Separador}{placaExterna}";
        var resuelta = await referencias.ResolverAsync(servicio.ProductPublicId, texto, ct);
        if (resuelta.IsFailure) return Desenlace.Revision(MotivosDeRevision.VehiculoNoResuelto, resuelta.Error.Message);
        if (resuelta.Value.FaltaComplemento is not null)
            return Desenlace.Revision(MotivosDeRevision.FaltaPlacaDelExterno, $"El lateral {referenciaDigitada} no es del parque: falta la placa del vehículo externo.");

        var referencia = Referencia(t.PublicId);
        var existente = await facturas.PorReferenciaAsync(referencia, ct);
        var decision = await DecidirAsync(cliente, pago, ct);
        if (existente is { Status: DocumentStatus.Confirmed }) return await FacturadoAsync(existente.PublicId, decision, ct);

        // La política de facturación de servicios: el tipo de documento y la bodega de la venta.
        var hoy = reloj.HoyLocal;
        var pagadoEl = pago.PagadoEn is { } p ? DateOnly.FromDateTime(p.ToOffset(reloj.AhoraLocal.Offset).DateTime) : hoy;
        var fecha = pagadoEl > hoy ? hoy : pagadoEl;
        var politica = await db.TransportBillingPolicies.AsNoTracking()
            .Where(x => x.ValidFrom <= hoy && (x.ValidTo == null || x.ValidTo >= hoy)).OrderByDescending(x => x.ValidFrom).FirstOrDefaultAsync(ct);
        var tipo = politica is null ? null
            : await db.InventoryDocumentTypes.AsNoTracking().Where(x => x.Code == politica.SalesDocumentTypeCode).Select(x => (Guid?)x.PublicId).FirstOrDefaultAsync(ct);
        var bodega = politica?.WarehouseCode is null ? null
            : await db.Warehouses.AsNoTracking().Where(w => w.Code == politica.WarehouseCode).Select(w => (Guid?)w.PublicId).FirstOrDefaultAsync(ct);
        if (tipo is null || bodega is null)
            return Desenlace.Revision(MotivosDeRevision.SinPoliticaDeFacturacion,
                "No hay una política de facturación de servicios vigente con tipo de documento y bodega válidos (Transporte › Servicios).");
        var (comprador, notaDelPagador) = await CompradorAsync(resuelta.Value.Valor, pago.Pagador, ct);
        var valor = pago.Valor ?? 0m;
        var notas = string.Join(" · ", new[]
        {
            $"Pago recibido por integración ({cliente.Name}), transacción {t.ExternalTransactionId}",
            notaDelPagador,
            string.IsNullOrWhiteSpace(pago.Observacion) ? null : pago.Observacion.Trim(),
        }.Where(x => x is not null));
        // Un servicio suelto se factura por lo pagado. En un combo lo pagado es de todos: cada línea va a su precio —el pactado o el de la lista— y
        // el descuento lo pone la promoción «Precio de paquete» de Comercial; la suma tiene que dar lo pagado.
        var pactados = esCombo ? await PactadosAsync(resuelta.Value.Valor, servicios, fecha, ct) : new Dictionary<int, decimal>();
        var lineas = new List<SaveInventoryDraftLine>(servicios.Count);
        foreach (var s in servicios)
        {
            var unidad = await facturas.UnidadBaseAsync(s.ProductPublicId, ct);
            if (unidad is null) return Desenlace.Revision(MotivosDeRevision.ServicioSinEquivalencia, $"El producto del servicio {s.Name} no existe.");
            lineas.Add(new SaveInventoryDraftLine(null, s.ProductPublicId, unidad.Value, 1m, Notes: Recortar(s.Name, 200))
            {
                AgreedPrice = !esCombo ? valor : pactados.TryGetValue(s.Id, out var pactado) ? pactado : null,
                ItemReference = resuelta.Value.Valor,
            });
        }
        SaveInventoryDraftRequest Borrador(DateOnly dia, IReadOnlyList<DocumentPaymentInput> pagos) =>
            new(tipo.Value, dia, bodega, null, null, comprador, referencia, null, null, Recortar(notas, 1000), null, null, null, lineas,
                Sales: new DatosDeVentaDelBorrador(null, null, null, pagos) { TotalCobrado = esCombo ? valor : null });

        // 1. Borrador sin pagos, para que Comercial precifique (con el día del pago; si ese mes está cerrado, con el de hoy).
        var guardado = await sender.Send(new SaveInventoryDraftCommand(existente?.PublicId, DocumentClassGroup.Sales, Borrador(fecha, [])) { OperationKey = Guid.NewGuid() }, ct);
        if (guardado.IsFailure && fecha != hoy && EsDeFecha(guardado.Error.Code))
        {
            fecha = hoy;
            guardado = await sender.Send(new SaveInventoryDraftCommand(existente?.PublicId, DocumentClassGroup.Sales, Borrador(fecha, [])) { OperationKey = Guid.NewGuid() }, ct);
        }
        if (guardado.IsFailure) return Desenlace.DeComercial(guardado.Error);
        var precificada = await facturas.PorPublicIdAsync(guardado.Value.PublicId, ct);
        if (precificada is null || Math.Abs(precificada.AmountDue - valor) > 0.005m)
            return Desenlace.Revision(MotivosDeRevision.ValorNoCuadra,
                $"La venta suma {precificada?.AmountDue:N2} y el pago fue de {valor:N2}: revise el producto y sus impuestos{(esCombo ? ", y la promoción del combo" : "")}.");

        // 2. El pago con el medio del cliente (sin arqueo: no pide caja, research R2); 3. la confirmación con la decisión del aviso.
        var pagoDelDocumento = new DocumentPaymentInput(medio.Value, valor,
            Reference: ReferenciaDelPago.Para(pago.Medio?.Referencia, t.ExternalTransactionId, t.Id, 80));
        var conPago = await sender.Send(new SaveInventoryDraftCommand(guardado.Value.PublicId, DocumentClassGroup.Sales, Borrador(fecha, [pagoDelDocumento])) { OperationKey = Guid.NewGuid() }, ct);
        if (conPago.IsFailure) return Desenlace.DeComercial(conPago.Error);

        contexto.NoAvisarPor = decision.Avisar ? null : decision.Motivo;
        var confirmada = await sender.Send(new ConfirmInventoryDocumentCommand(guardado.Value.PublicId, DocumentClassGroup.Sales) { OperationKey = Guid.NewGuid() }, ct);
        contexto.NoAvisarPor = null;
        if (confirmada.IsFailure) return Desenlace.DeComercial(confirmada.Error);
        if (confirmada.Value.Status != DocumentStatus.Confirmed)
            return Desenlace.Revision(MotivosDeRevision.VentaPendienteDeAprobacion, "La venta quedó pendiente de una aprobación en Comercial.");
        return await FacturadoAsync(guardado.Value.PublicId, decision, ct);
    }

    /// <summary>
    /// I5 (decisión del dueño del 2026-12-03): un registro de recaudo entra por Recaudo, sin factura, a un concepto vario —el de su equivalencia o
    /// el del mismo código—, con el medio de recaudo del cliente (para conciliarlo después). La persona del recibo es el propietario del vehículo
    /// del parque o, si no, el pagador por su documento. La llave del recibo es la de la transacción: reintentar no emite otro.
    /// </summary>
    private async Task<Desenlace> RecaudarAsync(InboundTransaction t, CancellationToken ct)
    {
        PagoDeServicioDto? pago;
        try
        {
            pago = JsonSerializer.Deserialize<PagoDeServicioDto>(t.PayloadJson, Json);
        }
        catch (JsonException)
        {
            pago = null;
        }
        if (pago is null) return Desenlace.Revision(MotivosDeRevision.CuerpoIlegible, "El cuerpo guardado no se puede leer.");
        var correccion = t.CorrectionJson is null ? null : JsonSerializer.Deserialize<CorreccionDeEntradaDto>(t.CorrectionJson, Json);

        var cliente = t.InboundClient!;
        var medioId = cliente.CollectionPaymentMeansId ?? cliente.PaymentMeansId;
        var medio = medioId is int mid
            ? await db.PaymentMeans.AsNoTracking().Where(m => m.Id == mid && m.IsActive).Select(m => new { m.Id, m.Class }).FirstOrDefaultAsync(ct)
            : null;
        if (medio is null) return Desenlace.Revision(MotivosDeRevision.ClienteSinMedio, "El cliente no tiene un medio de pago activo para recaudo.");

        var codigo = (correccion?.Servicio ?? pago.Servicio ?? string.Empty).Trim().ToUpperInvariant();
        var conceptoId = await db.InboundServiceMappings.AsNoTracking()
            .Where(m => m.InboundClientId == cliente.Id && m.Kind == InboundTransactionKind.Collection && m.ExternalCode == codigo)
            .Select(m => m.MiscConceptId).FirstOrDefaultAsync(ct);
        var conceptos = db.MiscConcepts.AsNoTracking()
            .Where(c => c.Status == Domain.Enums.Receipts.ReceiptsCatalogStatus.Active && c.Direction == Domain.Enums.Receipts.MiscConceptDirection.Income);
        var concepto = conceptoId is int cid
            ? await conceptos.Where(c => c.Id == cid).Select(c => new { c.PublicId, c.Code }).FirstOrDefaultAsync(ct)
            : await conceptos.Where(c => c.Code == codigo).Select(c => new { c.PublicId, c.Code }).FirstOrDefaultAsync(ct);
        if (concepto is null)
            return Desenlace.Revision(MotivosDeRevision.ConceptoSinEquivalencia,
                $"«{codigo}» no tiene un concepto de Recaudo activo y de ingreso (ni por equivalencia ni por su código).");

        var referenciaDigitada = (correccion?.VehiculoReferencia ?? pago.Vehiculo?.Referencia ?? string.Empty).Trim();
        var persona = await PersonaDelRecaudoAsync(referenciaDigitada, pago.Pagador, ct);
        if (persona is null)
            return Desenlace.Revision(MotivosDeRevision.PagadorNoResuelto,
                "El recibo necesita una persona: ni el vehículo es del parque ni el documento del pagador es de una persona de la cooperativa.");

        var sucursal = await db.AccountingSetups.AsNoTracking().Where(x => !x.IsDeleted).Select(x => (int?)x.MainBranchId).FirstOrDefaultAsync(ct)
                       ?? await db.Branches.AsNoTracking().Where(b => !b.IsDeleted).OrderBy(b => b.Id).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct);
        if (sucursal is null) return Desenlace.Revision(MotivosDeRevision.SinSucursal, "La cooperativa no tiene una sucursal para el recibo.");

        var hoy = reloj.HoyLocal;
        var pagadoEl = pago.PagadoEn is { } p ? DateOnly.FromDateTime(p.ToOffset(reloj.AhoraLocal.Offset).DateTime) : hoy;
        var fecha = pagadoEl > hoy ? hoy : pagadoEl;
        var valor = pago.Valor ?? 0m;
        var claseDelMedio = (PaymentMeansClass)medio.Class;
        var linea = new Receipts.BankItems.LineaNoInteractiva(Referencia(t.PublicId), Domain.Enums.Receipts.ReceiptChannel.Online, persona.Value, fecha, valor,
            sucursal.Value, [new Receipts.BankItems.ParteNoInteractiva(Domain.Enums.Receipts.ApplicationTarget.MiscConcept, null, persona.Value, valor, concepto.PublicId)],
            Receipts.Common.ClavesDeRecaudo.ClaseDelContrato(claseDelMedio), claseDelMedio,
            MeansReference: ReferenciaDelPago.Para(pago.Medio?.Referencia, t.ExternalTransactionId, t.Id, 60), PaymentMeansId: medio.Id);
        var r = await sender.Send(new ApplyInboundCollectionCommand(linea) { OperationKey = Guid.NewGuid() }, ct);
        if (r.IsFailure) return Desenlace.Revision(r.Error.Code, $"Recaudo: {r.Error.Message}");
        return Desenlace.Aplicado(r.Value.ReceiptPublicId, r.Value.ReceiptNumber);
    }

    /// <summary>La persona de un recibo de recaudo: el propietario del vehículo del parque (placa, lateral o número interno) o el pagador.</summary>
    private async Task<Guid?> PersonaDelRecaudoAsync(string referencia, PagadorDelPagoDto? pagador, CancellationToken ct)
    {
        if (referencia.Length > 0)
        {
            var dueño = await db.Vehicles.AsNoTracking()
                .Where(v => v.Status != VehicleStatus.Retired && (v.Plate == referencia || v.RadioCode == referencia || v.InternalNumber == referencia))
                .OrderBy(v => v.Plate == referencia ? 0 : v.RadioCode == referencia ? 1 : 2).Select(v => (int?)v.OwnerPersonId).FirstOrDefaultAsync(ct);
            if (dueño is int d) return await db.People.AsNoTracking().Where(x => x.Id == d).Select(x => (Guid?)x.PublicId).FirstOrDefaultAsync(ct);
        }
        if (string.IsNullOrWhiteSpace(pagador?.Numero)) return null;
        var encontradas = await ResolutorDePersonaPorDocumento.Filtrar(db.People.AsNoTracking(), pagador.TipoDocumento, pagador.Numero)
            .Select(x => new { x.PublicId, x.IdType }).Take(5).ToListAsync(ct);
        var elegida = ResolutorDePersonaPorDocumento.Elegir(encontradas, x => x.IdType);
        return elegida.IsSuccess && elegida.Value is { } persona ? persona.PublicId : null;
    }

    /// <summary>La decisión del aviso: el interruptor de la cooperativa, la política del cliente y la petición.</summary>
    private async Task<DecisionDeAviso> DecidirAsync(InboundClient cliente, PagoDeServicioDto pago, CancellationToken ct) =>
        DecisionDeAvisoEntrante.Decidir(await emision.AvisoEncendidoAsync(ct), cliente.NoticePolicy, pago.NotificarSistemaExterno);

    /// <summary>
    /// A quién se factura (D-01, research R4): el propietario si el vehículo es del parque; si es externo, el pagador cuando su documento es de
    /// una persona del maestro; si no, consumidor final, con el documento del pagador en la nota. No se crean personas.
    /// </summary>
    private async Task<(Guid? Comprador, string? Nota)> CompradorAsync(string guardada, PagadorDelPagoDto? pagador, CancellationToken ct)
    {
        var dueño = await db.Vehicles.AsNoTracking().Where(v => v.Plate == guardada && v.Status != VehicleStatus.Retired)
            .Select(v => (int?)v.OwnerPersonId).FirstOrDefaultAsync(ct);
        if (dueño is int d)
            return (await db.People.AsNoTracking().Where(x => x.Id == d).Select(x => (Guid?)x.PublicId).FirstOrDefaultAsync(ct), null);
        if (string.IsNullOrWhiteSpace(pagador?.Numero)) return (null, null);

        var encontradas = await ResolutorDePersonaPorDocumento.Filtrar(db.People.AsNoTracking(), pagador.TipoDocumento, pagador.Numero)
            .Select(x => new { x.PublicId, x.IdType }).Take(5).ToListAsync(ct);
        var elegida = ResolutorDePersonaPorDocumento.Elegir(encontradas, x => x.IdType);
        if (elegida.IsSuccess && elegida.Value is { } persona) return (persona.PublicId, null);
        var nombre = string.IsNullOrWhiteSpace(pagador.Nombre) ? null : $" {pagador.Nombre.Trim()}";
        return (null, $"Pagador {pagador.TipoDocumento} {pagador.Numero}{nombre}".Trim());
    }

    /// <summary>El precio pactado que las suscripciones del vehículo tienen ese día, por servicio.</summary>
    private async Task<Dictionary<int, decimal>> PactadosAsync(string placa, IReadOnlyList<TransportService> servicios, DateOnly dia, CancellationToken ct)
    {
        var ids = servicios.Select(s => s.Id).ToList();
        var suscripciones = await db.VehicleSubscriptions.AsNoTracking().Include(x => x.Prices)
            .Where(x => x.Vehicle!.Plate == placa && x.Vehicle.Status != VehicleStatus.Retired && ids.Contains(x.ServiceId)
                && x.From <= dia && (x.To == null || x.To >= dia)).ToListAsync(ct);
        var precios = new Dictionary<int, decimal>();
        foreach (var s in suscripciones)
            if (s.Prices.FirstOrDefault(p => !p.IsDeleted && p.VigenteEn(dia)) is { } precio) precios[s.ServiceId] = precio.Price;
        return precios;
    }

    /// <summary>La venta quedó confirmada: se enlaza su cargo y se dice qué pasó con el aviso. De un combo, el primero que se avisó.</summary>
    private async Task<Desenlace> FacturadoAsync(Guid documento, DecisionDeAviso decision, CancellationToken ct)
    {
        var factura = await facturas.PorPublicIdAsync(documento, ct);
        var cargo = await db.ServiceCharges.AsNoTracking().Where(c => c.InvoicePublicId == documento && c.Origin == ChargeOrigin.Sale)
            .OrderBy(c => c.NotifiedRequestPublicId == null).ThenBy(c => c.Id).Select(c => new { c.PublicId, c.Status, c.ReviewFlag, c.NotifiedRequestPublicId, ConConector = c.Service!.ConnectorId != null })
            .FirstOrDefaultAsync(ct);

        (InboundNoticeStatus Estado, string? Motivo) aviso = cargo switch
        {
            null => (InboundNoticeStatus.NotNotified, MotivosDeSinAviso.CargoNoPagado),
            { NotifiedRequestPublicId: not null } => (InboundNoticeStatus.Pending, null),
            { Status: not ChargeStatus.Paid } => (InboundNoticeStatus.NotNotified, MotivosDeSinAviso.CargoNoPagado),
            { ConConector: false } => (InboundNoticeStatus.NotNotified, MotivosDeSinAviso.ServicioSinConector),
            { ReviewFlag: ChargeReviewFlag.NoticeOff } => (InboundNoticeStatus.NotNotified, MotivosDeSinAviso.AvisoApagado),
            { ReviewFlag: ChargeReviewFlag.NoConnector } => (InboundNoticeStatus.NotNotified, MotivosDeSinAviso.SinConector),
            _ => (InboundNoticeStatus.NotNotified, decision.Motivo ?? MotivosDeSinAviso.SinConector),
        };
        return Desenlace.Facturado(documento, factura?.DisplayNumber, cargo?.PublicId, aviso.Estado, aviso.Motivo);
    }

    // ------------------------------------------------------------------------------------------------ el desenlace --

    private async Task RegistrarAsync(InboundTransaction t, Desenlace d, int duracion, CancellationToken ct)
    {
        var ahora = reloj.UtcNow;
        t.LockedUntil = null;
        switch (d.Clase)
        {
            case ClaseDeDesenlace.Aplicado:
                t.ReceiptPublicId = d.Documento;
                t.ReceiptNumber = d.Numero;
                // Un recibo de recaudo no crea cargo de servicio: no hay a quién avisar.
                t.NoticeStatus = InboundNoticeStatus.NotNotified;
                t.NoticeReason = MotivosDeSinAviso.PorRecaudo;
                t.NextAttemptAt = null;
                t.FinishedAt = ahora;
                RegistroDeEntrada.Anotar(db, t, ahora, InboundEventType.AttemptFinished, publico: false, resultado: "Aplicado", duracionMs: duracion,
                    detalle: new { recibo = d.Numero });
                RegistroDeEntrada.CambiarEstado(db, t, InboundTransactionStatus.Applied, ahora);
                await alertas.AtenderPorProcesoAsync(ClaveDeAlerta(TiposDeAlerta.IntegracionEntradaEnRevision, t), "Aplicada.", ct);
                break;

            case ClaseDeDesenlace.Facturado:
                t.SalesDocumentPublicId = d.Documento;
                t.SalesDocumentNumber = d.Numero;
                t.ServiceChargePublicId = d.Cargo;
                t.NoticeStatus = d.Aviso;
                t.NoticeReason = d.MotivoDelAviso;
                t.NextAttemptAt = null;
                t.FinishedAt = ahora;
                RegistroDeEntrada.Anotar(db, t, ahora, InboundEventType.AttemptFinished, publico: false, resultado: "Facturado", duracionMs: duracion,
                    detalle: new { factura = d.Numero });
                RegistroDeEntrada.CambiarEstado(db, t, InboundTransactionStatus.Invoiced, ahora);
                RegistroDeEntrada.Anotar(db, t, ahora, InboundEventType.Notice, publico: true, resultado: EstadosDeEntrada.Aviso(d.Aviso),
                    detalle: d.MotivoDelAviso is null ? null : new { motivo = d.MotivoDelAviso });
                await alertas.AtenderPorProcesoAsync(ClaveDeAlerta(TiposDeAlerta.IntegracionEntradaEnRevision, t), "Facturada.", ct);
                break;

            case ClaseDeDesenlace.Revision:
                t.NextAttemptAt = null;
                RegistroDeEntrada.Anotar(db, t, ahora, InboundEventType.AttemptFinished, publico: false, resultado: "EnRevision", duracionMs: duracion,
                    codigo: d.Codigo);
                RegistroDeEntrada.CambiarEstado(db, t, InboundTransactionStatus.InReview, ahora, d.Codigo, d.Mensaje);
                await AlertarAsync(TiposDeAlerta.IntegracionEntradaEnRevision, t, $"En revisión: {t.ExternalTransactionId}",
                    $"La transacción {t.ExternalTransactionId} de {t.InboundClient?.Name} quedó en revisión: {d.Mensaje} [{d.Codigo}]. " +
                    "Corríjala o reprocésela en Administración › Integraciones de entrada.", ct);
                break;

            default:
                var tope = await topes.DeIntegracionAsync(ct);
                RegistroDeEntrada.Anotar(db, t, ahora, InboundEventType.AttemptFinished, publico: false, resultado: "FallaTransitoria", duracionMs: duracion,
                    codigo: d.Codigo, detalle: new { mensaje = d.Mensaje, tope });
                if (t.Attempts >= tope)
                {
                    t.NextAttemptAt = null;
                    RegistroDeEntrada.CambiarEstado(db, t, InboundTransactionStatus.Stopped, ahora, d.Codigo,
                        $"Agotó {tope} intentos por fallas transitorias. Nadie lo intentará solo: reprocese cuando se resuelva la causa.");
                    logger.LogError("[Integracion.Entrada.Detenida] {Transaccion} agotó {Tope} intentos: {Codigo} {Mensaje}", t.PublicId, tope, d.Codigo, d.Mensaje);
                    await AlertarAsync(TiposDeAlerta.IntegracionEntradaDetenida, t, $"Detenida: {t.ExternalTransactionId}",
                        $"La transacción {t.ExternalTransactionId} de {t.InboundClient?.Name} agotó {tope} intentos: {d.Mensaje}. " +
                        "Reprocésela en Administración › Mensajes muertos o en Integraciones de entrada cuando se resuelva la causa.", ct);
                }
                else
                {
                    t.NextAttemptAt = ahora + EsperasDeEntrada.Tras(t.Attempts);
                    RegistroDeEntrada.CambiarEstado(db, t, InboundTransactionStatus.Retrying, ahora, d.Codigo, "Falla transitoria: se reintenta solo.");
                }
                break;
        }
    }

    public static string ClaveDeAlerta(string tipo, InboundTransaction t) => $"{tipo}:{t.PublicId:N}";

    private async Task AlertarAsync(string tipo, InboundTransaction t, string asunto, string cuerpo, CancellationToken ct)
    {
        var r = await alertas.LevantarAsync(new AlertaALevantar(tipo, Recortar(asunto, 200), Recortar(cuerpo, 2000), EntityType: "InboundTransaction",
            EntityPublicId: t.PublicId, DedupKey: ClaveDeAlerta(tipo, t)), ct);
        if (r.IsFailure)
            logger.LogWarning("[Integracion.Entrada.AlertaNoLevantada] {Tipo} {Transaccion}: {Codigo} {Motivo}", tipo, t.PublicId, r.Error.Code, r.Error.Message);
    }

    private static bool EsDeFecha(string codigo) =>
        codigo.StartsWith("Inventory.Period.", StringComparison.Ordinal) || codigo == "Inventory.Document.DateBeforeCutoff";

    private static string Recortar(string texto, int largo) => texto.Length <= largo ? texto : texto[..largo];

    private enum ClaseDeDesenlace
    {
        Facturado,
        Aplicado,
        Revision,
        Transitoria,
    }

    private sealed record Desenlace(ClaseDeDesenlace Clase, string? Codigo, string? Mensaje, Guid? Documento = null, string? Numero = null, Guid? Cargo = null,
        InboundNoticeStatus Aviso = InboundNoticeStatus.Pending, string? MotivoDelAviso = null)
    {
        public static Desenlace Facturado(Guid documento, string? numero, Guid? cargo, InboundNoticeStatus aviso, string? motivo) =>
            new(ClaseDeDesenlace.Facturado, null, null, documento, numero, cargo, aviso, motivo);

        public static Desenlace Aplicado(Guid recibo, string numero) => new(ClaseDeDesenlace.Aplicado, null, null, recibo, numero);

        public static Desenlace Revision(string codigo, string mensaje) => new(ClaseDeDesenlace.Revision, codigo, mensaje);

        public static Desenlace Transitoria(string codigo, string mensaje) => new(ClaseDeDesenlace.Transitoria, codigo, mensaje);

        /// <summary>Un rechazo conocido de Comercial no se arregla reintentando: va a revisión con el código y el texto de Comercial.</summary>
        public static Desenlace DeComercial(Error e) => new(ClaseDeDesenlace.Revision, e.Code, $"Comercial: {e.Message}");
    }
}

/// <summary>Qué transacciones le tocan al barrido: recibidas o reintentando con la espera cumplida y libres, las más viejas primero.</summary>
public static class TransaccionesEntrantesPorProcesar
{
    public static async Task<IReadOnlyList<Guid>> ElegiblesAsync(IApplicationDbContext db, DateTime ahora, int tanda, CancellationToken ct) =>
        await db.InboundTransactions.AsNoTracking()
            .Where(t => (t.Status == InboundTransactionStatus.Received || t.Status == InboundTransactionStatus.Retrying)
                        && t.NextAttemptAt != null && t.NextAttemptAt <= ahora && (t.LockedUntil == null || t.LockedUntil < ahora))
            .OrderBy(t => t.NextAttemptAt).Select(t => t.PublicId).Take(Math.Max(1, tanda)).ToListAsync(ct);

    /// <summary>Pendientes, edad de la más vieja y detenidas, para las métricas.</summary>
    public static async Task<(int Pendientes, double EdadSegundos, int Detenidas)> EstadoAsync(IApplicationDbContext db, DateTime ahora, CancellationToken ct)
    {
        var pendientes = db.InboundTransactions.AsNoTracking().Where(t => t.Status == InboundTransactionStatus.Received
                                                                           || t.Status == InboundTransactionStatus.Retrying
                                                                           || t.Status == InboundTransactionStatus.Processing);
        var cuantas = await pendientes.CountAsync(ct);
        var vieja = cuantas == 0 ? null : await pendientes.MinAsync(t => (DateTime?)t.ReceivedAt, ct);
        var detenidas = await db.InboundTransactions.AsNoTracking().CountAsync(t => t.Status == InboundTransactionStatus.Stopped, ct);
        return (cuantas, vieja is { } v ? Math.Max(0, (ahora - v).TotalSeconds) : 0, detenidas);
    }
}

/// <summary><c>entrada.procesar</c>: un intento de la transacción del aviso, en la cooperativa del aviso. Idempotente: si no le toca, nada.</summary>
public sealed class ManejadorDeAvisoDeEntrada(ILogger<ManejadorDeAvisoDeEntrada> logger) : IManejadorDeAviso
{
    public string Tipo => TiposDeAviso.EntradaProcesar;

    public async Task ManejarAsync(Aviso aviso, IServiceProvider servicios, CancellationToken ct)
    {
        if (aviso.EntidadComoGuid is not { } transaccion) return;
        var r = await servicios.GetRequiredService<ISender>().Send(new ProcessInboundTransactionCommand(transaccion), ct);
        if (r.IsFailure)
            logger.LogInformation("[Integracion.Entrada.Cola.SinIntento] {TenantPublicId} {Transaccion}: {Codigo}", aviso.Cooperativa, transaccion, r.Error.Code);
    }
}

/// <summary>Lo que dejó un registro de recaudo: su recibo.</summary>
public sealed record ReciboDeEntradaDto(Guid ReceiptPublicId, string ReceiptNumber);

/// <summary>
/// I5: aplica la línea de un registro de recaudo por la aplicación no interactiva de Recaudo, en la transacción del pipeline (idempotencia) y con la
/// regla de Recaudo activo. La llave de la línea hace que repetirla devuelva el mismo recibo.
/// </summary>
public sealed record ApplyInboundCollectionCommand(Receipts.BankItems.LineaNoInteractiva Linea)
    : IRequest<Result<ReciboDeEntradaDto>>, Common.Behaviors.IOperacionIdempotente, Common.Behaviors.IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class ApplyInboundCollectionCommandHandler(Receipts.BankItems.AplicacionNoInteractiva aplicacion)
    : IRequestHandler<ApplyInboundCollectionCommand, Result<ReciboDeEntradaDto>>
{
    public async Task<Result<ReciboDeEntradaDto>> Handle(ApplyInboundCollectionCommand request, CancellationToken ct)
    {
        var r = await aplicacion.AplicarAsync(request.Linea, ct);
        if (r.Outcome is Domain.Enums.Receipts.ProcessingLineOutcome.Applied or Domain.Enums.Receipts.ProcessingLineOutcome.AlreadyApplied && r.Receipt is { } recibo)
            return Result.Success(new ReciboDeEntradaDto(recibo.PublicId, recibo.Number));
        return Result.Failure<ReciboDeEntradaDto>(new Error(r.Code ?? "Integracion.RecaudoRechazado", r.Message ?? "Recaudo no aplicó el pago."));
    }
}
