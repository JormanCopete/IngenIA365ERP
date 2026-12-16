using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Inventario;

namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>
/// Lo que la lógica de una compra le pide a sus líneas. Lo cumplen las de hoy (<c>LineasDeCompra</c>) y las hechas con el kit
/// (<c>ComprasConElKit/LineasDeLaCompra</c>): la clase de estado no sabe cuál de las dos está a la vista (feature 036, T431).
/// </summary>
public interface IGrillaDeCompra
{
    /// <summary>La línea donde está el cursor; −1 = ninguna.</summary>
    int LineaActiva { get; }

    /// <summary>Agrega lo elegido en el selector; nula si el producto no se pudo leer.</summary>
    Task<LineaDeCompraEnPantalla?> AgregarAsync(ProductoElegido elegido);

    /// <summary>Pone lo elegido en una línea del XML que esperaba su producto.</summary>
    Task AsignarAManoAsync(LineaDeCompraEnPantalla linea, ProductoElegido elegido);

    /// <summary>Quita la línea donde está el cursor.</summary>
    Task QuitarActivaAsync();

    /// <summary>Lleva el cursor a ese selector en el próximo dibujo.</summary>
    void Enfocar(string selector);
}
