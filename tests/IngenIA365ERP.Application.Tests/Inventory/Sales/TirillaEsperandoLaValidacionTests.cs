using FluentAssertions;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Domain.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Interfaces.Notifications;
using IngenIA365ERP.Application.ElectronicInvoicing;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Application.ElectronicInvoicing.Settings;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Pos;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Domain.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Enums.Parameters;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Inventory.Sales;

/// <summary>
/// 2026-12-12 (pedido del dueño: «que ventas imprima tirilla esperando como el pos»): la entrega en tirilla de la factura de oficina con
/// <c>waitForValidation</c> espera la validación como el cobro del POS. Validado dentro de la espera → tirilla con CUFE y entrega anotada; espera
/// cumplida → tirilla pendiente sin anotar ni auditar la entrega, que sigue disponible con CUFE; contingencia → su leyenda; rechazo → no entrega.
/// </summary>
public class TirillaEsperandoLaValidacionTests
{
    private static async Task<(VentaElectronicaDePrueba E, Guid Venta)> FacturadaAsync(string espera = "10")
    {
        var e = await VentaElectronicaDePrueba.CrearAsync();
        var (venta, r) = await e.FacturaAsync();
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        e.Db.ParameterVersions.Add(new ParameterVersion
        {
            Module = ParametrosDeFacturacionElectronica.Modulo, Key = ParametrosDeFacturacionElectronica.EsperaMaximaPosSegundos,
            ScopeKind = ParameterScopeKind.None, Value = espera, ValidFrom = new DateOnly(2026, 1, 1), Reason = "prueba",
        });
        await e.Db.SaveChangesAsync();
        return (e, venta);
    }

    private static EntregaDeDocumentos Entrega(VentaElectronicaDePrueba e) =>
        new(e.Db, e.V.K.Alcance, new ConstructorDeTirilla(e.Db), Substitute.For<IEmailSender>(), [], null, null, e.V.Compras.C.Reloj);

    private static EsperaEnLineaDelPos Espera(VentaElectronicaDePrueba e, RelojDePrueba reloj) =>
        new(e.Db, e.V.K.Lector(), e.V.Compras.C.Reloj, new ConstructorDeTirilla(e.Db)) { PausaEntreConsultas = TimeSpan.FromMilliseconds(500), Tiempo = reloj };

    private static DeliverSalesDocumentCommand Tirilla(Guid venta) =>
        new(venta, CashRegisterPrintFormat.Ticket80, WaitForValidation: true);

    [Fact]
    public async Task Si_valida_dentro_de_la_espera_sale_con_CUFE_sin_agotarla_y_la_entrega_queda_anotada()
    {
        var (e, venta) = await FacturadaAsync();
        var reloj = new RelojDePrueba { AlEsperar = n => { if (n == 3) e.Estado(venta, ElectronicDocumentStatus.Validated, new string('c', 96)); } };
        var auditoria = Substitute.For<IAuditoriaDelPuntoDeVenta>();

        var r = await new DeliverSalesDocumentCommandHandler(e.Db, Entrega(e), auditoria, Espera(e, reloj)).Handle(Tirilla(venta), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        r.Value.PendingValidation.Should().BeFalse();
        r.Value.WaitedMs.Should().Be(1500, "tres pausas de 500 ms: no agota los 10 s");
        r.Value.Ticket!.Electronic!.UniqueCode.Should().Be(new string('c', 96));
        r.Value.Ticket.Electronic.Legend.Should().NotContain(LeyendasDeRepresentacion.PendienteDeValidacion);
        e.Electronico(venta).DeliveredAt.Should().NotBeNull();
        await auditoria.Received(1).AnotarAsync(AuditEventTypes.InventoryDocumentDelivered, Arg.Any<object>(), venta, Arg.Any<object>(),
            Arg.Any<CancellationToken>(), Arg.Any<IReadOnlyDictionary<string, string>>());
    }

    // 2026-12-14: la misma carrera que en la caja. La espera termina cuando el consumidor guarda los archivos en la fila; el guardado de la
    // entrega chocaba y salía 409 sin tirilla. El comando se repite entero (ReintentoPorConcurrenciaBehavior) y, ya validada, entrega con CUFE.
    [Fact]
    public async Task Si_choca_al_guardar_la_entrega_se_repite_y_queda_anotada_una_sola_vez()
    {
        typeof(IReintentableAnteConcurrencia).IsAssignableFrom(typeof(DeliverSalesDocumentCommand)).Should().BeTrue();
        var (e, venta) = await FacturadaAsync();
        var reloj = new RelojDePrueba { AlEsperar = n => { if (n == 2) e.Estado(venta, ElectronicDocumentStatus.Validated, new string('c', 96)); } };
        var auditoria = Substitute.For<IAuditoriaDelPuntoDeVenta>();
        var handler = new DeliverSalesDocumentCommandHandler(e.Db, Entrega(e), auditoria, Espera(e, reloj));
        var servicios = new ServiceCollection().AddSingleton<IApplicationDbContext>(e.Db).BuildServiceProvider();
        var reintento = new ReintentoPorConcurrenciaBehavior<DeliverSalesDocumentCommand, Result<EntregaDto>>(servicios,
            NullLogger<ReintentoPorConcurrenciaBehavior<DeliverSalesDocumentCommand, Result<EntregaDto>>>.Instance);
        var guardados = 0;
        e.Db.AntesDeGuardar = () => ++guardados == 1 ? new ConcurrencyConflictException(nameof(ElectronicDocument)) : null;

        var r = await reintento.Handle(Tirilla(venta), ct => handler.Handle(Tirilla(venta), ct), default);
        e.Db.AntesDeGuardar = null;

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        guardados.Should().Be(2);
        r.Value.PendingValidation.Should().BeFalse();
        r.Value.Ticket!.Electronic!.UniqueCode.Should().Be(new string('c', 96));
        e.Db.DescartarCambios();
        e.Electronico(venta).DeliveredAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Cumplida_la_espera_sale_pendiente_sin_cerrar_la_entrega_y_al_validar_sale_con_CUFE()
    {
        var (e, venta) = await FacturadaAsync("2");
        var reloj = new RelojDePrueba();
        var auditoria = Substitute.For<IAuditoriaDelPuntoDeVenta>();
        var entregar = new DeliverSalesDocumentCommandHandler(e.Db, Entrega(e), auditoria, Espera(e, reloj));

        var pendiente = await entregar.Handle(Tirilla(venta), default);

        pendiente.IsSuccess.Should().BeTrue(pendiente.IsFailure ? $"{pendiente.Error.Code}: {pendiente.Error.Message}" : null);
        pendiente.Value.PendingValidation.Should().BeTrue();
        pendiente.Value.WaitedMs.Should().Be(2000, "espera el parámetro entero y nunca más");
        pendiente.Value.Ticket!.Electronic!.UniqueCode.Should().BeEmpty();
        pendiente.Value.Ticket.Electronic.QrContent.Should().BeEmpty();
        pendiente.Value.Ticket.Electronic.Legend.Should().Contain(LeyendasDeRepresentacion.PendienteDeValidacion);
        e.Electronico(venta).DeliveredAt.Should().BeNull("la tirilla pendiente no cierra la entrega");
        await auditoria.DidNotReceive().AnotarAsync(Arg.Any<string>(), Arg.Any<object>(), Arg.Any<Guid>(), Arg.Any<object>(),
            Arg.Any<CancellationToken>(), Arg.Any<IReadOnlyDictionary<string, string>>());

        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('d', 96));
        var conCufe = await entregar.Handle(new DeliverSalesDocumentCommand(venta, CashRegisterPrintFormat.Ticket80), default);

        conCufe.IsSuccess.Should().BeTrue(conCufe.IsFailure ? $"{conCufe.Error.Code}: {conCufe.Error.Message}" : "no AlreadyDelivered");
        conCufe.Value.Ticket!.Electronic!.UniqueCode.Should().Be(new string('d', 96));
        e.Electronico(venta).DeliveredAt.Should().NotBeNull();
    }

    [Fact]
    public async Task En_contingencia_sale_en_el_acto_con_su_leyenda()
    {
        var (e, venta) = await FacturadaAsync();
        e.Estado(venta, ElectronicDocumentStatus.IssuerContingency);
        e.Electronico(venta).ContingencyType = ContingencyType.Issuer03;
        await e.Db.SaveChangesAsync();

        var r = await new DeliverSalesDocumentCommandHandler(e.Db, Entrega(e), Substitute.For<IAuditoriaDelPuntoDeVenta>(), Espera(e, new RelojDePrueba()))
            .Handle(Tirilla(venta), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        r.Value.PendingValidation.Should().BeFalse();
        r.Value.WaitedMs.Should().BeNull("no hubo a quién esperar");
        r.Value.Ticket!.Electronic!.Legend.Should().Contain("contingencia");
    }

    [Fact]
    public async Task Si_la_rechazan_mientras_espera_no_entrega()
    {
        var (e, venta) = await FacturadaAsync();
        var reloj = new RelojDePrueba { AlEsperar = n => { if (n == 1) e.Estado(venta, ElectronicDocumentStatus.Rejected); } };

        var r = await new DeliverSalesDocumentCommandHandler(e.Db, Entrega(e), Substitute.For<IAuditoriaDelPuntoDeVenta>(), Espera(e, reloj))
            .Handle(Tirilla(venta), default);

        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be(ErroresDeDocumentosElectronicos.NotDeliverableCode);
        e.Electronico(venta).DeliveredAt.Should().BeNull();
    }

    [Fact]
    public async Task Sin_pedir_la_espera_la_entrega_sigue_como_siempre()
    {
        var (e, venta) = await FacturadaAsync();

        var r = await new DeliverSalesDocumentCommandHandler(e.Db, Entrega(e), Substitute.For<IAuditoriaDelPuntoDeVenta>(), Espera(e, new RelojDePrueba()))
            .Handle(new DeliverSalesDocumentCommand(venta, CashRegisterPrintFormat.Ticket80), default);

        r.Error.Code.Should().Be(ErroresDeDocumentosElectronicos.NotDeliverableCode, "sin waitForValidation, antes de validar no se entrega");
    }

    [Fact]
    public async Task La_espera_que_dice_la_pantalla_es_la_del_parametro_y_cero_si_ya_esta_resuelta()
    {
        var (e, venta) = await FacturadaAsync("10");
        var consulta = new GetValidationWaitQueryHandler(e.Db, Entrega(e), Espera(e, new RelojDePrueba()));

        (await consulta.Handle(new GetValidationWaitQuery(venta), default)).Value.Should().Be(new EsperaDeValidacionDto(venta, 10, true));

        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('c', 96));
        (await consulta.Handle(new GetValidationWaitQuery(venta), default)).Value.Should().Be(new EsperaDeValidacionDto(venta, 0, false));
    }

    /// <summary>Un reloj que avanza lo que dura cada pausa, la dispara en el acto y deja actuar a la prueba en la pausa número n.</summary>
    private sealed class RelojDePrueba : TimeProvider
    {
        private long _ticks;
        private int _pausas;

        public Action<int>? AlEsperar { get; init; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _ticks);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Interlocked.Add(ref _ticks, dueTime.Ticks);
            AlEsperar?.Invoke(++_pausas);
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
}
