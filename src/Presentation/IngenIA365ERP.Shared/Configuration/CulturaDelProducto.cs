using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.Blazor;

namespace IngenIA365ERP.Shared.Configuration;

/// <summary>
/// Feature 036 (etapa 3, T300): el formato colombiano y los textos de Syncfusion en español para toda la aplicación, fijados en un
/// solo sitio que llaman la web (<c>Web/Program.cs</c>, para lo que se pinta en el servidor), su cliente
/// (<c>Web.Client/Program.cs</c>) y la app instalable (<c>App/MauiProgram.cs</c>).
///
/// <para>
/// Hasta aquí la cultura la ponía el navegador y los montos, las fechas y los textos de las grillas cambiaban con su idioma.
/// Desde el 2026-12-21 (decisión del dueño) los valores van con coma de miles y punto decimal, «1,234,567.89», en todo el producto; las fechas
/// («31/12/2026»), los meses y el orden alfabético siguen siendo los de Colombia. Es el mismo formato del servidor
/// (<c>Domain/Common/Text/FormatoDelProducto</c>); lo vigila <c>ElFormatoDeLosValoresEsUno</c>.
/// </para>
/// </summary>
public static partial class CulturaDelProducto
{
    /// <summary>
    /// Fija la cultura y registra los textos de Syncfusion en español. Va <b>después</b> de <c>AddSyncfusionBlazor()</c>, para que
    /// estos textos reemplacen a los de Syncfusion.
    /// </summary>
    public static IServiceCollection AddCulturaDelProducto(this IServiceCollection servicios)
    {
        Fijar();
        servicios.AddSingleton<ISyncfusionStringLocalizer, TextosDeSyncfusion>();
        return servicios;
    }

    /// <summary>La cultura del hilo actual y la de todos los que se creen después.</summary>
    public static void Fijar()
    {
        CultureInfo.DefaultThreadCurrentCulture = Cultura;
        CultureInfo.DefaultThreadCurrentUICulture = Cultura;
        CultureInfo.CurrentCulture = Cultura;
        CultureInfo.CurrentUICulture = Cultura;
    }
}
