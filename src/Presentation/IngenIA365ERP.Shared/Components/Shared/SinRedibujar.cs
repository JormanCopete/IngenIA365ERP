using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Shared;

/// <summary>
/// Feature 036 (T416): un manejador de evento que no redibuja al componente que lo escribe. Blazor redibuja al dueño del manejador
/// cuando el evento termina; con éste el dueño es un receptor aparte, y el componente se redibuja sólo si llama a StateHasChanged.
/// Es el patrón <c>EventUtil.AsNonRenderingEventHandler</c> de la guía de rendimiento de Blazor. Sirve para lo que se avisa con cada
/// tecla en una ventana pesada (la búsqueda de una lista con grilla y filtros): sin él, cada tecla redibujaba la ventana entera.
/// </summary>
public static class SinRedibujar
{
    public static Func<T, Task> Con<T>(Func<T, Task> accion) => new Receptor<T>(accion).Invocar;

    private sealed record Receptor<T>(Func<T, Task> Accion) : IHandleEvent
    {
        public Task Invocar(T valor) => Accion(valor);

        public Task HandleEventAsync(EventCallbackWorkItem item, object? arg) => item.InvokeAsync(arg);
    }
}
