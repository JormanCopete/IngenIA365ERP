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
/// Hasta aquí la cultura la ponía el navegador: con el navegador en español de Colombia los montos salían «1.234.567,50» y las fechas
/// «31/12/2026»; con el navegador en inglés, «1,234,567.50» y «12/31/2026», y los textos de las grillas y calendarios
/// («No records to display», «Today») en inglés en todos los casos. Desde aquí es <c>es-CO</c> para todos.
/// </para>
/// </summary>
public static class CulturaDelProducto
{
    public const string Nombre = "es-CO";

    /// <summary>
    /// La cultura sin los ajustes regionales del equipo: en la app instalable, un Windows con el separador de miles cambiado a coma
    /// mostraría «1,234,567.50», que <c>LecturaDeValor</c> lee distinto. Por eso <c>GetCultureInfo</c> y no <c>new CultureInfo</c>.
    /// </summary>
    public static CultureInfo Cultura { get; } = CultureInfo.GetCultureInfo(Nombre);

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
