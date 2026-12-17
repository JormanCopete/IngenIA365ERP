using FluentAssertions;
using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Application.Tests.Inventory.Catalog;
using IngenIA365ERP.Application.Tests.Inventory.Sales;
using IngenIA365ERP.Domain.Entities.Channel;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Entities.Transport;
using IngenIA365ERP.Domain.Enums.Channel;
using IngenIA365ERP.Domain.Enums.Integration;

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
}
