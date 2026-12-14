using IngenIA365ERP.Shared.Services.Inventario;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Inventario.ProductosConElKit;

/// <summary>
/// Feature 036 (T416): lo común de las pestañas de la ficha del producto con el kit. <see cref="EstadoDeLaFichaDeProducto"/> no avisa
/// cuando cambia: Blazor redibuja el componente que atendió el evento. Una pestaña que guarda recarga el producto (el título, la línea
/// de datos y las pestañas visibles cambian) o abre un diálogo que pone la página (la confirmación de quitar las unidades alternas, los
/// atributos de variante); por eso cada acción de la pestaña pasa por <see cref="HacerAsync"/>, que al terminar avisa a la página y la
/// redibuja entera. Lo que sólo cambia dentro de la pestaña (lo que se digita) no necesita el aviso.
/// </summary>
public abstract class PiezaDeLaFicha : ComponentBase
{
    /// <summary>La clase de estado que crea la página; la misma de la versión de hoy.</summary>
    [Parameter, EditorRequired] public EstadoDeLaFichaDeProducto Estado { get; set; } = default!;

    /// <summary>Redibuja la página: lo pasa la página (su StateHasChanged) a través de la ficha.</summary>
    [Parameter] public EventCallback AlCambiar { get; set; }

    /// <summary>El producto tal como quedó en la clase de estado (cada acción lo recarga: no se guarda una copia).</summary>
    protected ProductoDto Producto => Estado.Producto!;

    protected async Task HacerAsync(Func<Task> accion)
    {
        await accion();
        await AlCambiar.InvokeAsync();
    }

    protected Task HacerAsync(Action accion)
    {
        accion();
        return AlCambiar.InvokeAsync();
    }
}
