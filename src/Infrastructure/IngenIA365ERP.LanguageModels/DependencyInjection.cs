using IngenIA365ERP.Application.Assistant.Modelo;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.LanguageModels;

public static class DependencyInjection
{
    /// <summary>Registra el modelo según <c>Asistente:Proveedor</c>. Sin proveedor o sin llave, uno que dice que no está disponible.</summary>
    public static IServiceCollection AddLanguageModels(this IServiceCollection services, IConfiguration configuracion)
    {
        services.Configure<OpcionesDelModelo>(configuracion.GetSection(OpcionesDelModelo.Seccion));
        var o = configuracion.GetSection(OpcionesDelModelo.Seccion).Get<OpcionesDelModelo>() ?? new();
        if (string.Equals(o.Proveedor, "Simulado", StringComparison.OrdinalIgnoreCase)) return services.AddSingleton<IModeloDeLenguaje, ModeloSimulado>();
        return string.Equals(o.Proveedor, "Claude", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(o.LlaveDelProveedor)
            ? services.AddSingleton<IModeloDeLenguaje, ModeloClaude>()
            : services.AddSingleton<IModeloDeLenguaje, ModeloSinConfigurar>();
    }
}
