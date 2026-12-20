using IngenIA365ERP.Navegador.Tests.Infraestructura;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Los mismos recorridos de la Caja de Recaudo, con la versión del kit (feature 036, T456): las mismas teclas y lo mismo mandado a la API. Además, aquí dos
/// Enter casi juntos no registran un pago ni confirman el recibo sin querer.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class CobroDeLaCajaConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : CobroDeLaCajaRecorrido(producto, salida)
{
    protected override bool ConElKit => true;
}

/// <inheritdoc cref="CobroDeLaCajaConElKitRecorrido"/>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class CajaDeRecaudoConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : CajaDeRecaudoRecorrido(producto, salida)
{
    protected override bool ConElKit => true;
}
