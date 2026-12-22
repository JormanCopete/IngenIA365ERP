using System.Globalization;
using System.Resources;
using Syncfusion.Blazor;

namespace IngenIA365ERP.Shared.Configuration;

/// <summary>
/// Feature 036 (etapa 3, T300): los textos de Syncfusion en español («No hay registros para mostrar», «1 de 3 páginas», «Hoy»…), sin
/// importar el idioma del navegador. Las traducciones están en <c>TextosDeSyncfusion.resx</c>, con las claves de Syncfusion; una clave
/// que no esté ahí sale con el texto de Syncfusion, en inglés, en vez de vacía. Lo registra <see cref="CulturaDelProducto"/>.
/// </summary>
public sealed class TextosDeSyncfusion : ISyncfusionStringLocalizer
{
    /// <summary>El nombre del recurso de las traducciones (el .resx junto a esta clase).</summary>
    public const string Recurso = "IngenIA365ERP.Shared.Configuration.TextosDeSyncfusion";

    // Se leen los recursos neutros (sin cultura): el archivo es uno solo y así no se buscan ensamblados satélite que no existen.
    private static readonly ResourceManager Propios = new(Recurso, typeof(TextosDeSyncfusion).Assembly);

    private static readonly ResourceManager DeSyncfusion =
        new("Syncfusion.Blazor.Core.SfResources", typeof(SfBaseComponent).Assembly);

    public ResourceManager ResourceManager => Propios;

    public string GetText(string key) => EnEspanol(key) ?? EnIngles(key)!;

    /// <summary>El texto en español, o nulo si la clave no está traducida.</summary>
    public static string? EnEspanol(string clave) => Propios.GetString(clave, CultureInfo.InvariantCulture);

    /// <summary>El texto que trae Syncfusion, o nulo si la clave no existe.</summary>
    public static string? EnIngles(string clave) => DeSyncfusion.GetString(clave, CultureInfo.InvariantCulture);
}
