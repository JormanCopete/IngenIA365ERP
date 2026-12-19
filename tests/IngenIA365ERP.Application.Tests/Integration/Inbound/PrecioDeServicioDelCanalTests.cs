using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.DeadLetters;
using IngenIA365ERP.Application.Common.Mensajeria;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Pricing;
using IngenIA365ERP.Application.Inventory.Pricing.Promotions;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Application.Tests.Inventory.Catalog;
using IngenIA365ERP.Application.Tests.Inventory.Sales;
using IngenIA365ERP.Application.Transport.Notifications;
using IngenIA365ERP.Domain.Entities.Channel;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Entities.Security;
using IngenIA365ERP.Domain.Entities.Transport;
using IngenIA365ERP.Domain.Enums.Channel;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Integration.Inbound;

/// <summary>
/// El precio fijo de los servicios del vehículo en la app del asociado (decisión del dueño del 2026-12-16): el pactado de la suscripción o, si no
/// hay, el de Comercial con impuestos. Nunca lo escribe el asociado; sin precio, el servicio no se puede pagar.
/// </summary>
public class PrecioDeServicioDelCanalTests
{
    private static async Task<VentasDePrueba> EscenarioAsync(decimal? pactado = null, bool conPolitica = true)
    {
        var v = await VentasDePrueba.CrearAsync();
        var db = v.Db;
        db.ChannelEnablements.Add(new ChannelEnablement { PersonId = v.Ana.Id, Status = EnablementStatus.Enabled });
        var radio = new TransportService { ProductPublicId = v.P3, ProductCode = "RADIO", Name = "Radio" };
        var sinPrecio = new TransportService { ProductPublicId = Guid.NewGuid(), ProductCode = "GPS", Name = "Rastreo" };
        var taxi = Vehicle.Registrar(v.Ana.Id, new DateOnly(2026, 1, 1));
        taxi.Plate = "ABC123";
        taxi.InternalNumber = "15";
        var cliente = new InboundClient { ClientId = "canal", Name = "Canal digital", Kind = InboundClientKind.Channel, AllowedKinds = InboundKinds.All };
        db.TransportServices.AddRange(radio, sinPrecio);
        db.Vehicles.Add(taxi);
        db.InboundClients.Add(cliente);
        if (conPolitica)
            db.TransportBillingPolicies.Add(new BillingPolicy { ValidFrom = new DateOnly(2026, 1, 1), SalesDocumentTypeCode = "FV", WarehouseCode = v.K.Principal.Code });
        await db.SaveChangesAsync();
        db.InboundServiceMappings.AddRange(
            new InboundServiceMapping { InboundClientId = cliente.Id, ExternalCode = "RADIO", TransportServiceId = radio.Id },
            new InboundServiceMapping { InboundClientId = cliente.Id, ExternalCode = "GPS", TransportServiceId = sinPrecio.Id });
        if (pactado is { } precio)
        {
            var s = new VehicleSubscription { VehicleId = taxi.Id, ServiceId = radio.Id, From = new DateOnly(2026, 1, 1) };
            s.Prices.Add(new SubscriptionPrice { Price = precio, From = new DateOnly(2026, 1, 1) });
            db.VehicleSubscriptions.Add(s);
        }
        await db.SaveChangesAsync();
        return v;
    }

    private static async Task<IReadOnlyDictionary<string, decimal>> PreciosAsync(VentasDePrueba v)
    {
        var r = await new GetChannelServiceCatalogQueryHandler(v.Db, v.Compras.C.Reloj, new PrecioDeServicioDelCanal(v.Db, v.Precificacion()))
            .Handle(new GetChannelServiceCatalogQuery(v.Ana.PublicId), default);
        r.IsSuccess.Should().BeTrue();
        r.Value.Servicios.Select(s => s.Codigo).Should().BeEquivalentTo("RADIO", "GPS");
        return r.Value.Vehiculos.Should().ContainSingle().Subject.PreciosPorServicio;
    }

    [Fact]
    public async Task Sin_suscripcion_el_precio_es_el_de_la_lista_con_impuestos()
    {
        var v = await EscenarioAsync();

        var precios = await PreciosAsync(v);

        precios["RADIO"].Should().Be(11900m);
        precios.Should().NotContainKey("GPS", "un servicio sin precio no se puede pagar");
    }

    [Fact]
    public async Task El_precio_pactado_de_la_suscripcion_manda_sobre_el_de_la_lista() =>
        (await PreciosAsync(await EscenarioAsync(pactado: 8500m)))["RADIO"].Should().Be(8500m);

    [Fact]
    public async Task Sin_politica_de_facturacion_no_hay_precio_de_lista() =>
        (await PreciosAsync(await EscenarioAsync(conPolitica: false))).Should().BeEmpty();

    [Fact]
    public async Task Lo_que_se_paga_por_ese_precio_es_lo_que_suma_la_venta()
    {
        var v = await EscenarioAsync();
        var precio = (await PreciosAsync(v))["RADIO"];

        var venta = await v.Precificacion().PrecificarAsync(new(CatalogoDePrueba.Hoy, v.Ana.Id, null, v.K.Sucursal.Id, v.K.Principal.Id, null,
            [new(1, v.K.ProductoId(v.P3), v.Compras.C.Unidad("UND").Id, 1m, 1m, ListaFijada: new(null, precio, IncludesTaxes: true))]), default);

        venta.Value.Totales.Total.Should().Be(precio);
    }

    // ------------------------------------------------------------------------------- combos («Precio de paquete») --

    /// <summary>App a 5.000 más IVA además de la radio a 10.000 más IVA (17.850 las dos) y el paquete a 12.605,04 más IVA: 15.000.</summary>
    private static async Task<VentasDePrueba> ConComboAsync(decimal? pactado = null, decimal paquete = 12605.04m)
    {
        var v = await EscenarioAsync(pactado);
        var db = v.Db;
        var c = v.Compras.C;
        var app = await c.ProductoAsync(c.Alta("APP", "Aplicación", tratamiento: VatSaleTreatment.Taxed, impuestos: c.Iva19()));
        var general = db.PriceLists.Single(l => l.Code == "GENERAL").PublicId;
        (await new SetPriceListItemsCommandHandler(db).Handle(new SetPriceListItemsCommand(general,
            [new PriceListItemInput(app.PublicId, c.Unidad("UND").PublicId, 5000m)], "Precios"), default)).IsSuccess.Should().BeTrue();
        await v.K.EntradaAsync(app.PublicId, 10m, 100m);
        var servicio = new TransportService { ProductPublicId = app.PublicId, ProductCode = "APP", Name = "App" };
        db.TransportServices.Add(servicio);
        await db.SaveChangesAsync();
        var cliente = db.InboundClients.Single();
        db.InboundServiceMappings.Remove(db.InboundServiceMappings.Single(m => m.ExternalCode == "GPS"));
        db.InboundServiceMappings.Add(new InboundServiceMapping { InboundClientId = cliente.Id, ExternalCode = "APP", TransportServiceId = servicio.Id });
        var usuario = new User { Username = "responsable", Email = "responsable@prueba.co", IsActive = true, CreatedBy = "test" };
        db.Users.Add(usuario);
        await db.SaveChangesAsync();
        cliente.ResponsibleUserId = usuario.Id;
        cliente.PaymentMeansId = v.Transferencia.Id;
        db.TransportBillingPolicies.Single().SalesDocumentTypeCode = "RV";
        await db.SaveChangesAsync();
        (await new CreatePromotionCommandHandler(db).Handle(new CreatePromotionCommand("COMBO", "Combo Radio + App", PromotionKind.BundlePrice,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "Combo", BundlePrice: paquete,
            Scopes: [new PromotionScopeInput(ProductPublicId: v.P3, RequiredQuantity: 1m), new PromotionScopeInput(ProductPublicId: app.PublicId, RequiredQuantity: 1m)]),
            default)).IsSuccess.Should().BeTrue();
        return v;
    }

    private static async Task<IReadOnlyList<ComboDelCanalDto>> CombosAsync(VentasDePrueba v) =>
        (await new GetChannelServiceCatalogQueryHandler(v.Db, v.Compras.C.Reloj, new PrecioDeServicioDelCanal(v.Db, v.Precificacion()))
            .Handle(new GetChannelServiceCatalogQuery(v.Ana.PublicId), default)).Value.Vehiculos.Single().Combos;

    [Fact]
    public async Task El_paquete_vigente_se_ofrece_como_combo_con_lo_que_ahorra() =>
        (await CombosAsync(await ConComboAsync())).Should().ContainSingle().Which.Should()
            .BeEquivalentTo(new ComboDelCanalDto("APP+RADIO", "Combo Radio + App", ["APP", "RADIO"], 17850m, 15000m));

    [Fact]
    public async Task Un_paquete_que_no_ahorra_o_que_no_da_pesos_enteros_no_se_ofrece()
    {
        (await CombosAsync(await ConComboAsync(paquete: 15000m))).Should().BeEmpty();
        (await CombosAsync(await ConComboAsync(paquete: 12605.40m))).Should().BeEmpty("con IVA da 15.000,43 y la app cobra pesos enteros");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(9520.0)]
    public async Task El_pago_del_combo_sale_en_una_factura_con_los_dos_servicios_y_suma_lo_pagado(double? pactado)
    {
        var v = await ConComboAsync((decimal?)pactado);
        var combo = (await CombosAsync(v)).Single();

        var r = await PagarAsync(v, combo.Codigo, combo.Precio);

        r.StatusReason.Should().BeNull();
        r.Status.Should().Be(InboundTransactionStatus.Invoiced);
        var factura = v.Documento(r.SalesDocumentPublicId!.Value);
        factura.Status.Should().Be(DocumentStatus.Confirmed);
        factura.AmountDue.Should().Be(15000m);
        factura.Lines.Where(l => !l.IsDeleted).Should().HaveCount(2).And.OnlyContain(l => l.DiscountAmount > 0m && l.ItemReference == "ABC123");
    }

    [Fact]
    public async Task Si_el_combo_ya_no_vale_lo_pagado_queda_en_revision()
    {
        var v = await ConComboAsync();
        v.Db.Promotions.Single().IsActive = false;
        await v.Db.SaveChangesAsync();

        var r = await PagarAsync(v, "APP+RADIO", 15000m);

        r.Status.Should().Be(InboundTransactionStatus.InReview);
        r.StatusReasonCode.Should().Be(MotivosDeRevision.ValorNoCuadra);
    }

    private static async Task<InboundTransaction> PagarAsync(VentasDePrueba v, string servicio, decimal valor)
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var ahora = v.Compras.C.Reloj.UtcNow;
        var pago = new PagoDeServicioDto("CPC1-1", new VehiculoDelPagoDto("ABC123", null), servicio, valor, new DateTimeOffset(ahora, TimeSpan.Zero),
            new MedioDelPagoDto("PASARELA", "CPC1"), new PagadorDelPagoDto("CC", "31999888", "Ana Pérez"), null, "Pago en línea", TiposDeRegistro.Facturacion);
        var t = new InboundTransaction
        {
            InboundClientId = v.Db.InboundClients.Single().Id, ExternalTransactionId = "CPC1-1", PayloadJson = JsonSerializer.Serialize(pago, json),
            PayloadSha256 = new string('c', 64), ReceivedAt = ahora, NextAttemptAt = ahora,
        };
        v.Db.InboundTransactions.Add(t);
        await v.Db.SaveChangesAsync();

        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<SaveInventoryDraftCommand>(), Arg.Any<CancellationToken>()).Returns(c => v.Guardar().Handle(c.Arg<SaveInventoryDraftCommand>(), default));
        sender.Send(Arg.Any<ConfirmInventoryDocumentCommand>(), Arg.Any<CancellationToken>())
            .Returns(c => v.Confirmar().Handle(c.Arg<ConfirmInventoryDocumentCommand>(), default));
        var referencias = Substitute.For<IReferenciaDeLineaDeVenta>();
        referencias.ResolverAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ReferenciaDeLineaResuelta("ABC123", "ABC123")));
        var arrendamiento = Substitute.For<IArrendamientoDeEntrada>();
        arrendamiento.TomarAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(true);
        var alertas = Substitute.For<IAlertas>();
        alertas.LevantarAsync(Arg.Any<AlertaALevantar>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<AlertaLevantada>("Prueba.SinAlerta", "no"));
        var parametros = Substitute.For<ILectorDeParametros>();
        parametros.LeerAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<DateOnly>(), ct: Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ValorDeParametro>("Parametros.NoExiste", "sin valor"));
        var reloj = v.Compras.C.Reloj;
        var facturas = new FacturasDeServicios(v.Db);
        var procesador = new ProcessInboundTransactionCommandHandler(v.Db, sender, facturas, referencias,
            new EmisionDeSolicitudDeConector(v.Db, new EmisorDeMensajes(v.Db, v.K.Actor, reloj), facturas, reloj, NullLogger<EmisionDeSolicitudDeConector>.Instance, parametros),
            new ContextoDeAvisoEntrante(), arrendamiento, new TopeDeIntentos(parametros, reloj), alertas, reloj,
            NullLogger<ProcessInboundTransactionCommandHandler>.Instance);
        (await procesador.Handle(new ProcessInboundTransactionCommand(t.PublicId), default)).IsSuccess.Should().BeTrue();
        return v.Db.InboundTransactions.AsNoTracking().Single(x => x.PublicId == t.PublicId);
    }
}
