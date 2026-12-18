using IngenIA365ERP.Navegador.Tests.Infraestructura;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Los mismos recorridos del cobro de la factura de oficina, con la versión del kit (feature 036, T446): las mismas teclas y lo mismo mandado a la API.
/// Además, aquí dos Enter casi juntos no registran un pago ni confirman la venta sin querer.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class CobroDeLaFacturaConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : CobroDeLaFacturaRecorrido(producto, salida)
{
    protected override bool ConElKit => true;
}
