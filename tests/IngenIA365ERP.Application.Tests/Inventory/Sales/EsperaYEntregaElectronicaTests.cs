using FluentAssertions;
using IngenIA365ERP.Application.Attachments.Common;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Interfaces.Notifications;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.ElectronicInvoicing;
using IngenIA365ERP.Application.ElectronicInvoicing.Channels;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Application.ElectronicInvoicing.Settings;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Pos;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Domain.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.Inventory.Pos;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Enums.Parameters;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Inventory.Sales;

/// <summary>
/// Feature 012, I4, T736, T737, T743 y la ejecución después del commit (T734): la espera en línea del POS (validado → tirilla con el código y
/// entrega anotada; espera cumplida → pendiente de entrega, sin tirilla y una falla al circuito; contingencia 03 → tirilla de papel sin esperar;
/// rechazo → motivos sin tirilla), el aviso temprano al abrir la caja (todos los faltantes y el tipo de contingencia que falta, sin bloquear), la
/// entrega de un documento electrónico (no entregable antes de validarse; tirilla con el bloque electrónico; carta por el enlace firmado; la
/// lista de pendientes de entrega por su estado) y <see cref="TareasTrasElCommit"/>.
/// </summary>
public class EsperaYEntregaElectronicaTests
{
    private static CheckoutResultDto Cobro(Guid venta) =>
        new(venta, DocumentStatus.Confirmed, null, DocumentClass.SalesInvoice, "SETP", 1, 4000m, 4000m, 0m, null, null, null, []);

    private static async Task<(VentaElectronicaDePrueba E, Guid Venta)> FacturadaAsync()
    {
        var e = await VentaElectronicaDePrueba.CrearAsync();
        var (venta, r) = await e.FacturaAsync();
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        return (e, venta);
    }

    private static ElectronicTransmissionResultDto Resultado(Guid id, ElectronicDocumentStatus estado, params MensajeDelCanalDto[] mensajes) =>
        new(id, estado, null, mensajes, true);

    // ------------------------------------------------------------------------------------------------ T736 --
    // Feature 023 (D7; research R3): la espera ya no llama al canal —lo hace la cola— y siempre entrega la tirilla.

    // El reloj avanza justo lo que la espera pide: lo que se mide no depende de la carga de la máquina (2026-12-09: con el reloj del sistema
    // una espera de 1 s midió 3.047 ms en el CI y la prueba falló).
    private static EsperaEnLineaDelPos Espera(VentaElectronicaDePrueba e, int pausaMs = 20) =>
        new(e.Db, e.V.K.Lector(), e.V.Compras.C.Reloj, new ConstructorDeTirilla(e.Db))
        {
            PausaEntreConsultas = TimeSpan.FromMilliseconds(pausaMs),
            Tiempo = new RelojQueAvanzaAlEsperar(),
        };

    /// <summary>Un reloj que avanza lo que dura cada temporizador que se le pide y lo dispara en el acto.</summary>
    private sealed class RelojQueAvanzaAlEsperar : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _ticks);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Interlocked.Add(ref _ticks, dueTime.Ticks);
            callback(state);
            return new Disparado();
        }

        private sealed class Disparado : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private static async Task EsperaDeAsync(VentaElectronicaDePrueba e, string segundos)
    {
        e.Db.ParameterVersions.Add(new ParameterVersion
        {
            Module = ParametrosDeFacturacionElectronica.Modulo, Key = ParametrosDeFacturacionElectronica.EsperaMaximaPosSegundos,
            ScopeKind = ParameterScopeKind.None, Value = segundos, ValidFrom = new DateOnly(2026, 1, 1), Reason = "prueba",
        });
        await e.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task Validado_por_la_cola_devuelve_la_tirilla_con_el_codigo_y_anota_la_entrega()
    {
        var (e, venta) = await FacturadaAsync();
        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('c', 96));
        e.Electronico(venta).QrContent = "https://qr/simulado";
        await e.Db.SaveChangesAsync();

        var r = await Espera(e).CompletarAsync(Cobro(venta), CashRegisterPrintFormat.Ticket80, default);

        var bloque = r.Electronic.Should().BeOfType<ElectronicoDeLaVentaDto>().Subject;
        bloque.Status.Should().Be(ElectronicDocumentStatus.Validated);
        bloque.Deliverable.Should().BeTrue();
        bloque.PendingDelivery.Should().BeFalse();
        bloque.DisplayStatus.Should().Be(nameof(EstadoVisible.Validated));
        r.Ticket.Should().NotBeNull();
        r.Ticket!.Electronic!.UniqueCode.Should().Be(new string('c', 96));
        r.Ticket.Electronic.QrContent.Should().Be("https://qr/simulado");
        r.Ticket.Electronic.Legend.Should().Contain(LeyendasDeRepresentacion.SinValidezFiscal, "ambiente de pruebas");
        r.Ticket.Electronic.Legend.Should().NotContain(LeyendasDeRepresentacion.PendienteDeValidacion);
        e.Electronico(venta).DeliveredAt.Should().NotBeNull();
    }

    // 2026-12-14 (PDN, COOFLOPAL): la caja termina de esperar justo cuando el consumidor guarda los archivos de la DIAN en la misma fila; sin correo
    // del comprador nadie más anota la entrega y la venta quedaba pendiente de entrega con la tirilla ya impresa con CUFE.
    [Fact]
    public async Task Si_otro_proceso_escribe_la_fila_al_anotar_la_entrega_se_relee_y_queda_anotada()
    {
        var (e, venta) = await FacturadaAsync();
        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('c', 96));
        await e.Db.SaveChangesAsync();
        var guardados = 0;
        e.Db.AntesDeGuardar = () => ++guardados <= 2
            ? new Domain.Exceptions.ConcurrencyConflictException(nameof(Domain.Entities.ElectronicInvoicing.ElectronicDocument))
            : null;

        var r = await Espera(e).CompletarAsync(Cobro(venta), CashRegisterPrintFormat.Ticket80, default);
        e.Db.AntesDeGuardar = null;

        guardados.Should().Be(3, "dos choques y el tercer intento guarda");
        r.Ticket!.Electronic!.UniqueCode.Should().Be(new string('c', 96));
        var bloque = r.Electronic.Should().BeOfType<ElectronicoDeLaVentaDto>().Subject;
        bloque.PendingDelivery.Should().BeFalse();
        e.Db.DescartarCambios();
        e.Electronico(venta).DeliveredAt.Should().NotBeNull("la entrega se anota aunque no haya correo del comprador");
    }

    [Fact]
    public async Task Si_la_fila_sigue_cambiando_el_cobro_no_falla_y_la_venta_queda_pendiente_de_entrega()
    {
        var (e, venta) = await FacturadaAsync();
        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('c', 96));
        await e.Db.SaveChangesAsync();
        var guardados = 0;
        e.Db.AntesDeGuardar = () => { guardados++; return new Domain.Exceptions.ConcurrencyConflictException(nameof(Domain.Entities.ElectronicInvoicing.ElectronicDocument)); };

        var r = await Espera(e).CompletarAsync(Cobro(venta), CashRegisterPrintFormat.Ticket80, default);
        e.Db.AntesDeGuardar = null;

        guardados.Should().Be(EsperaEnLineaDelPos.IntentosDeAnotarLaEntrega);
        r.Ticket!.Electronic!.UniqueCode.Should().Be(new string('c', 96), "la tirilla ya salió");
        r.Electronic.Should().BeOfType<ElectronicoDeLaVentaDto>().Which.PendingDelivery.Should().BeTrue();
        e.Db.DescartarCambios();
        e.Electronico(venta).DeliveredAt.Should().BeNull();
    }

    [Fact]
    public async Task Cumplida_la_espera_entrega_la_tirilla_sin_codigo_con_la_leyenda_de_pendiente()
    {
        var (e, venta) = await FacturadaAsync();
        await EsperaDeAsync(e, "1");

        var r = await Espera(e).CompletarAsync(Cobro(venta), CashRegisterPrintFormat.Ticket80, default);

        var bloque = (ElectronicoDeLaVentaDto)r.Electronic!;
        bloque.PendingDelivery.Should().BeTrue();
        bloque.Deliverable.Should().BeFalse();
        bloque.WaitedMs.Should().Be(1000, "espera el parámetro entero y nunca más");
        bloque.DisplayStatus.Should().Be(nameof(EstadoVisible.PendingSend));
        r.Ticket.Should().NotBeNull("D7: nunca hay cobro sin tirilla");
        r.Ticket!.Electronic!.UniqueCode.Should().BeEmpty();
        r.Ticket.Electronic.QrContent.Should().BeEmpty();
        r.Ticket.Electronic.Legend.Should().Contain(LeyendasDeRepresentacion.PendienteDeValidacion);
        e.V.Documento(venta).Number.Should().Be(1, "la venta no se renumera");
        e.Electronico(venta).DeliveredAt.Should().BeNull("la entrega al comprador llega cuando valide");
    }

    [Fact]
    public async Task La_ultima_pausa_se_recorta_para_no_pasarse_del_parametro()
    {
        var (e, venta) = await FacturadaAsync();
        await EsperaDeAsync(e, "1");

        // 300 + 300 + 300 + 100: la cuarta consulta no espera los 300 enteros.
        var r = await Espera(e, pausaMs: 300).CompletarAsync(Cobro(venta), CashRegisterPrintFormat.Ticket80, default);

        ((ElectronicoDeLaVentaDto)r.Electronic!).WaitedMs.Should().Be(1000);
        ((ElectronicoDeLaVentaDto)r.Electronic!).PendingDelivery.Should().BeTrue();
    }

    [Fact]
    public async Task Con_espera_cero_no_espera()
    {
        var (e, venta) = await FacturadaAsync();
        await EsperaDeAsync(e, "0");

        var r = await Espera(e).CompletarAsync(Cobro(venta), CashRegisterPrintFormat.Ticket80, default);

        ((ElectronicoDeLaVentaDto)r.Electronic!).WaitedMs.Should().Be(0);
        r.Ticket!.Electronic!.Legend.Should().Contain(LeyendasDeRepresentacion.PendienteDeValidacion);
    }

    [Fact]
    public async Task En_contingencia_03_entrega_la_tirilla_de_papel_en_el_acto_y_el_rechazo_no_entrega()
    {
        var (e, venta) = await FacturadaAsync();
        e.Estado(venta, ElectronicDocumentStatus.IssuerContingency);
        e.Electronico(venta).ContingencyType = ContingencyType.Issuer03;
        await e.Db.SaveChangesAsync();

        var papel = await Espera(e).CompletarAsync(Cobro(venta), CashRegisterPrintFormat.Ticket80, default);

        ((ElectronicoDeLaVentaDto)papel.Electronic!).Deliverable.Should().BeTrue();
        ((ElectronicoDeLaVentaDto)papel.Electronic!).WaitedMs.Should().Be(0, "la 03 no espera: no hay a quién");
        papel.Ticket!.Electronic!.Legend.Should().Contain("contingencia");

        var (e2, rechazada) = await FacturadaAsync();
        e2.Estado(rechazada, ElectronicDocumentStatus.Rejected);
        e2.Electronico(rechazada).LastMessagesJson =
            """[{"regla":"FAK24","tipo":"Rejection","texto":"NIT inválido","traduccion":"La identificación no es válida"}]""";
        await e2.Db.SaveChangesAsync();
        var r = await Espera(e2).CompletarAsync(Cobro(rechazada), CashRegisterPrintFormat.Ticket80, default);
        r.Ticket.Should().BeNull();
        var bloque = (ElectronicoDeLaVentaDto)r.Electronic!;
        bloque.Status.Should().Be(ElectronicDocumentStatus.Rejected);
        bloque.Messages!.Single().Translation.Should().Be("La identificación no es válida");
        bloque.PendingDelivery.Should().BeFalse();
    }

    // ------------------------------------------------------------------------------------------------ T735 --

    [Fact]
    public async Task Con_la_03_abierta_la_venta_de_la_caja_toma_el_tipo_del_rol_de_contingencia()
    {
        var (e, _) = await FacturadaAsync();
        var contingencia = new Domain.Entities.Inventory.Documents.InventoryDocumentType
        {
            Code = "FVC", Name = "Factura de contingencia", Class = DocumentClass.SalesInvoice, FiscalPrefix = "CFE", IsContingency = true, IsActive = true, AllWarehouses = true,
        };
        e.Db.InventoryDocumentTypes.Add(contingencia);
        await e.Db.SaveChangesAsync();
        var fv = e.V.K.Tipo("FV");
        var caja = e.V.Caja;
        e.Db.CashRegisterDocumentTypes.Add(new CashRegisterDocumentType { CashRegisterId = caja.Id, Role = CashRegisterDocumentRole.InvoiceOnRequest, DocumentTypeId = fv.Id });
        e.Db.CashRegisterDocumentTypes.Add(new CashRegisterDocumentType { CashRegisterId = caja.Id, Role = CashRegisterDocumentRole.InvoiceContingency, DocumentTypeId = contingencia.Id });
        await e.Db.SaveChangesAsync();
        var venta = new Domain.Entities.Inventory.Documents.InventoryDocument { Class = DocumentClass.SalesInvoice, DocumentTypeId = fv.Id, OperationDate = VentaElectronicaDePrueba.Hoy };
        var cajaConRoles = e.Db.CashRegisters.Single(c => c.Id == caja.Id);

        (await TipoDeVentaEnContingencia.AplicarAsync(e.Db, venta, cajaConRoles, default)).Should().BeFalse("sin 03 abierta no cambia");
        e.Contingencia03();
        (await TipoDeVentaEnContingencia.AplicarAsync(e.Db, venta, cajaConRoles, default)).Should().BeTrue();
        venta.DocumentTypeId.Should().Be(contingencia.Id);

        venta.Number = 5;
        venta.DocumentTypeId = fv.Id;
        (await TipoDeVentaEnContingencia.AplicarAsync(e.Db, venta, cajaConRoles, default)).Should().BeFalse("un documento numerado nunca cambia");
    }

    // ------------------------------------------------------------------------------------------------ T737 --

    [Fact]
    public async Task Al_abrir_la_caja_avisa_todo_lo_que_falta_sin_bloquear()
    {
        var e = await VentaElectronicaDePrueba.CrearAsync();
        e.Db.ElectronicEmissionSettings.Remove(e.Configuracion);
        // 2026-11-26: Caja.UnaSesionPorCajero es el de Recaudo, común a las dos cajas.
        e.V.Compras.Parametro(Domain.Receipts.Parameters.ParametrosDeRecaudoYTesoreria.ModuloRecaudo,
            Domain.Receipts.Parameters.ParametrosDeRecaudoYTesoreria.CajaUnaSesionPorCajero, "false");
        var fv = e.V.K.Tipo("FV");
        var caja = new CashRegister { PointOfSaleId = e.V.Punto.Id, Code = "CJ9", Name = "Caja 9", WarehouseId = e.V.K.Principal.Id, ReceiptWidthMm = 80 };
        e.Db.CashRegisters.Add(caja);
        await e.Db.SaveChangesAsync();
        e.Db.CashRegisterDocumentTypes.Add(new CashRegisterDocumentType { CashRegisterId = caja.Id, Role = CashRegisterDocumentRole.PosSale, DocumentTypeId = fv.Id });
        await e.Db.SaveChangesAsync();

        var abrir = new OpenCashSessionCommandHandler(e.Db, e.V.K.Actor, e.V.Compras.C.Reloj, e.V.K.Alcance, e.V.K.Lector(), Substitute.For<ICerrojoPorClave>(),
            e.Guardia(), new SesionesDeCaja(e.Db, e.V.K.Actor, e.V.K.Alcance, e.V.K.Permisos,
                new IngenIA365ERP.Application.Receipts.Common.ParametrosDeCaja(e.V.K.Lector()), e.V.Compras.C.Reloj),
            e.V.Confirmacion(), Substitute.For<IAuditoriaDelPuntoDeVenta>());
        var r = await abrir.Handle(new OpenCashSessionCommand(caja.PublicId, 100_000m), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        var codigos = r.Value.Warnings.Select(w => w.Code).ToList();
        codigos.Should().Contain(ErroresDeVentas.NotReadyCode);
        codigos.Should().Contain(GuardiaDeEmisionFiscal.DocumentTypeMissingCode, "falta el tipo de contingencia del rol de venta");
        System.Text.Json.JsonSerializer.Serialize(r.Value.Warnings.First(w => w.Code == ErroresDeVentas.NotReadyCode).Data)
            .Should().Contain(GuardiaDeEmisionFiscal.NoSettingsCode);
    }

    // ------------------------------------------------------------------------------------------------ T743 --

    private static EntregaDeDocumentos Entrega(VentaElectronicaDePrueba e, ISender? sender = null) =>
        new(e.Db, e.V.K.Alcance, new ConstructorDeTirilla(e.Db), Substitute.For<IEmailSender>(), [], sender, null, e.V.Compras.C.Reloj);

    [Fact]
    public async Task Un_documento_electronico_se_entrega_solo_despues_de_validarse()
    {
        var (e, venta) = await FacturadaAsync();
        var auditoria = Substitute.For<IAuditoriaDelPuntoDeVenta>();
        var entregar = new DeliverSalesDocumentCommandHandler(e.Db, Entrega(e), auditoria);

        var antes = await entregar.Handle(new DeliverSalesDocumentCommand(venta, CashRegisterPrintFormat.Ticket80), default);
        antes.IsFailure.Should().BeTrue();
        antes.Error.Code.Should().Be(ErroresDeDocumentosElectronicos.NotDeliverableCode);
        System.Text.Json.JsonSerializer.Serialize(((ErrorConDatos)antes.Error).Data).Should().Contain("\"status\":0", "el estado del documento electrónico: Pending");

        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('d', 96));
        var despues = await entregar.Handle(new DeliverSalesDocumentCommand(venta, CashRegisterPrintFormat.Ticket80), default);
        despues.IsSuccess.Should().BeTrue(despues.IsFailure ? $"{despues.Error.Code}: {despues.Error.Message}" : null);
        despues.Value.Ticket!.Electronic!.UniqueCode.Should().Be(new string('d', 96));
        e.Electronico(venta).DeliveredAt.Should().NotBeNull();

        var copia = await new ReprintDocumentCommandHandler(e.Db, Entrega(e), auditoria)
            .Handle(new ReprintDocumentCommand(venta, CashRegisterPrintFormat.Ticket80), default);
        copia.Value.Copy.Should().BeTrue();
        copia.Value.Ticket!.Footer.Should().Contain(ConstructorDeTirilla.MarcaDeCopia);
    }

    [Fact]
    public async Task En_carta_devuelve_el_enlace_firmado_de_la_representacion_guardada()
    {
        var (e, venta) = await FacturadaAsync();
        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('d', 96));
        var sender = Substitute.For<ISender>();
        var enlace = new EnlaceDeDescargaDto(true, "https://firmado/pdf", DateTimeOffset.UtcNow.AddSeconds(60));
        sender.Send(Arg.Any<GetElectronicArtifactLinkQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(enlace));

        var r = await new DeliverSalesDocumentCommandHandler(e.Db, Entrega(e, sender), Substitute.For<IAuditoriaDelPuntoDeVenta>())
            .Handle(new DeliverSalesDocumentCommand(venta, CashRegisterPrintFormat.Letter), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        r.Value.Link.Should().Be(enlace);
        await sender.Received(1).Send(Arg.Is<GetElectronicArtifactLinkQuery>(q => q.Artifact == ArtefactosElectronicos.GraphicRepresentation), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Los_pendientes_de_entrega_del_POS_salen_del_estado_electronico()
    {
        var (e, venta) = await FacturadaAsync();
        e.V.Documento(venta).PointOfSaleId = e.V.Punto.Id;
        await e.Db.SaveChangesAsync();
        var listar = new ListSalesDocumentsQueryHandler(e.Db, e.V.K.Alcance);

        var pendientes = await listar.Handle(new ListSalesDocumentsQuery(PendingDelivery: true), default);
        pendientes.Value.Items.Select(i => i.DocumentPublicId).Should().Contain(venta);
        pendientes.Value.Items.Single(i => i.DocumentPublicId == venta).ElectronicStatus.Should().Be(nameof(ElectronicDocumentStatus.Pending));

        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('d', 96));
        e.Electronico(venta).DeliveredAt = DateTime.UtcNow;
        await e.Db.SaveChangesAsync();
        (await listar.Handle(new ListSalesDocumentsQuery(PendingDelivery: true), default)).Value.Items.Should().NotContain(i => i.DocumentPublicId == venta);
        (await listar.Handle(new ListSalesDocumentsQuery(ElectronicStatus: "Validated"), default)).Value.Items.Should().Contain(i => i.DocumentPublicId == venta);
    }

    // ------------------------------------------------------------------------------------------ tras el commit --

    [Fact]
    public async Task Lo_anotado_corre_despues_de_la_peticion_mas_externa_y_se_descarta_si_falla()
    {
        var tareas = new TareasTrasElCommit();
        var corridas = 0;
        tareas.Agregar(_ => { corridas++; return Task.CompletedTask; });
        tareas.Completar<Result<int>>((r, _) => Task.FromResult(r.IsSuccess ? Result.Success(r.Value + 1) : r));

        tareas.Entrar();
        tareas.Entrar();
        tareas.Salir().Should().BeFalse("la anidada no ejecuta");
        tareas.Salir().Should().BeTrue();
        var respuesta = await tareas.EjecutarAsync(Result.Success(41), default);
        ((Result<int>)respuesta!).Value.Should().Be(42);
        corridas.Should().Be(1);
        tareas.HayPendientes.Should().BeFalse();

        tareas.Agregar(_ => throw new InvalidOperationException("una tarea que falla no tumba la respuesta"));
        (await tareas.EjecutarAsync("hecho", default)).Should().Be("hecho");

        tareas.Agregar(_ => { corridas++; return Task.CompletedTask; });
        tareas.Descartar();
        await tareas.EjecutarAsync(null, default);
        corridas.Should().Be(1, "lo de una petición fallida se descarta");
    }
    [Fact]
    public async Task El_behavior_corre_lo_anotado_al_volver_la_peticion_y_no_si_fallo()
    {
        var servicios = new ServiceCollection();
        servicios.AddScoped<TareasTrasElCommit>();
        using var proveedor = servicios.BuildServiceProvider();
        using var ambito = proveedor.CreateScope();
        var tareas = ambito.ServiceProvider.GetRequiredService<TareasTrasElCommit>();
        var behavior = new TrasElCommitBehavior<string, Result<int>>(ambito.ServiceProvider);

        var bien = await behavior.Handle("pedido", _ =>
        {
            tareas.Completar<Result<int>>((r, _) => Task.FromResult(Result.Success(r.Value * 2)));
            return Task.FromResult(Result.Success(21));
        }, default);
        bien.Value.Should().Be(42, "la respuesta se completa después de la petición");

        var corrio = false;
        var mal = await behavior.Handle("pedido", _ =>
        {
            tareas.Agregar(_ => { corrio = true; return Task.CompletedTask; });
            return Task.FromResult(Result.Failure<int>("X", "falló"));
        }, default);
        mal.IsFailure.Should().BeTrue();
        corrio.Should().BeFalse("lo anotado por una petición que falló se descarta");
        tareas.HayPendientes.Should().BeFalse();
    }
}
