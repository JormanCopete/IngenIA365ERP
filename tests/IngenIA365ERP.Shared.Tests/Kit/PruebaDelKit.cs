using System.Globalization;
using Bunit;
using IngenIA365ERP.Shared.Configuration;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.Blazor;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T301 y T322): la base de las pruebas de componente del kit. Pone lo que pone la aplicación al arrancar —los
/// servicios de Syncfusion y sus textos en español— y la cultura del producto en el hilo de la prueba, que se devuelve al terminar
/// para no cambiarle la cultura a otras pruebas. El JavaScript de Syncfusion no corre aquí (modo flojo): se prueba lo que el
/// componente pinta y lo que hace con los clics y los cambios; lo que hace el navegador lo prueban los recorridos y el catálogo.
/// </summary>
public abstract class PruebaDelKit : BunitContext
{
    private readonly CultureInfo _cultura = CultureInfo.CurrentCulture;
    private readonly CultureInfo _culturaDeTextos = CultureInfo.CurrentUICulture;

    /// <param name="servicios">Lo que la prueba agrega a los servicios: va antes del Renderer, que cierra la lista.</param>
    protected PruebaDelKit(Action<IServiceCollection>? servicios = null)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSyncfusionBlazor();
        Services.AddSingleton<ISyncfusionStringLocalizer, TextosDeSyncfusion>();
        servicios?.Invoke(Services);
        // Como en el navegador: WebAssembly e interactivo; el diálogo y las pestañas de Syncfusion lo preguntan. Va después de los
        // servicios porque pedir el Renderer cierra la lista de servicios.
        Renderer.SetRendererInfo(new RendererInfo("WebAssembly", isInteractive: true));
        CultureInfo.CurrentCulture = CulturaDelProducto.Cultura;
        CultureInfo.CurrentUICulture = CulturaDelProducto.Cultura;
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentCulture = _cultura;
        CultureInfo.CurrentUICulture = _culturaDeTextos;
        base.Dispose(disposing);
    }
}
