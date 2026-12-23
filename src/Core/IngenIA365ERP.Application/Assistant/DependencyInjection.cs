using IngenIA365ERP.Application.Assistant.Common;
using IngenIA365ERP.Application.Assistant.Conocimiento;
using IngenIA365ERP.Application.Assistant.Conversaciones;
using IngenIA365ERP.Application.Assistant.Orquestacion;
using IngenIA365ERP.Application.Assistant.Uso;
using IngenIA365ERP.Application.Common.Execution;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.Application.Assistant;

public static class DependencyInjection
{
    /// <summary>El asistente integrado (feature 041). Faltan por fuera el modelo (<c>AddLanguageModels</c>) y el ejecutor de lecturas, que es de la API.</summary>
    public static IServiceCollection AddAsistente(this IServiceCollection services)
    {
        services.AddSingleton(sp => new LimitesDeLaPlataforma
        {
            TopeGlobalMensualUsd = decimal.TryParse(sp.GetRequiredService<IConfiguration>()["Asistente:TopeGlobalMensualUsd"],
                System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var tope) ? tope : null,
        });
        services.AddSingleton(_ => BaseDeConocimiento.DelEnsamblado());
        services.AddSingleton<InstruccionesDelAsistente>();
        services.AddSingleton<VerificadorDeEnlaces>();
        services.AddScoped<MemoriaCorta>();
        services.AddScoped<LectorDeSituacionDelAsistente>();
        services.AddScoped<ConsolidadorDeUso>();
        services.AddScoped<HerramientasDelAsistente>();
        services.AddScoped<OrquestadorDelAsistente>();
        services.AddSingleton<ITareaProgramada, TareaDeMantenimientoDelAsistente>();
        return services;
    }
}
