using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.Shared.Configuration;

/// <summary>
/// Feature 036 (etapa 3, T323): el ambiente en que corre la interfaz, para lo que sólo existe fuera de producción (el catálogo del kit
/// en <c>/dev/kit</c>). Lo registra cada host con el ambiente del servidor: la web con el suyo y el cliente WebAssembly con el que el
/// servidor le pasa al arrancar, que es el mismo. La app instalable no lo registra y cuenta como producción; un host que lo olvide,
/// también: lo que es sólo para pruebas no aparece por omisión.
/// </summary>
public sealed record AmbienteDelProducto(string Nombre)
{
    /// <summary>Producción, o un ambiente que no se sabe (nunca se supone que no es producción).</summary>
    public bool EsProduccion => string.IsNullOrWhiteSpace(Nombre) || string.Equals(Nombre, "Production", StringComparison.OrdinalIgnoreCase);

    /// <summary>Lo registrado por el host, o producción si no registró nada.</summary>
    public static AmbienteDelProducto De(IServiceProvider servicios) =>
        servicios.GetService<AmbienteDelProducto>() ?? new AmbienteDelProducto("Production");
}

public static class ServiciosDelAmbiente
{
    public static IServiceCollection AddAmbienteDelProducto(this IServiceCollection servicios, string nombre) =>
        servicios.AddSingleton(new AmbienteDelProducto(nombre));
}
