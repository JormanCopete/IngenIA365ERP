using IngenIA365ERP.Navegador.Tests.Infraestructura;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Los mismos recorridos del punto de venta, con la versión del kit (feature 036, T451): las mismas teclas y lo mismo mandado a la API. Además, aquí dos
/// Enter casi juntos no registran un pago ni cierran la venta sin querer.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class CobroDelPuntoDeVentaConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : CobroDelPuntoDeVentaRecorrido(producto, salida)
{
    protected override bool ConElKit => true;
}

/// <inheritdoc cref="CobroDelPuntoDeVentaConElKitRecorrido"/>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class PuntoDeVentaConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : PuntoDeVentaRecorrido(producto, salida)
{
    protected override bool ConElKit => true;
}
