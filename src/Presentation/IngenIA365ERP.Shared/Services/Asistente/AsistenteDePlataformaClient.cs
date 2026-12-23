using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Ventas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IngenIA365ERP.Shared.Services.Asistente;

/// <summary>El asistente visto por el proveedor (feature 041, plan §5): <c>/api/saas/assistant</c>, sólo del maestro.</summary>
public sealed class AsistenteDePlataformaClient(HttpClient http, CentralAuthClient auth)
{
    private const string Base = "/api/saas/assistant";

    public Task<ResultadoDeInventario<AsistenteEnLaPlataforma>> ObtenerAsync(int ano, int mes, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<AsistenteEnLaPlataforma>(http, auth, HttpMethod.Get, $"{Base}/?year={ano}&month={mes}", null, null, ct);

    public Task<ResultadoDeInventario<object>> RegistrarAceptacionAsync(Guid cooperativa, string version, string quien, string cargo, DateOnly fecha, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<object>(http, auth, HttpMethod.Post, $"{Base}/tenants/{cooperativa}/acceptances",
            new { textVersion = version, acceptedBy = quien, acceptedByRole = cargo, acceptedOn = fecha }, null, ct);

    public Task<ResultadoDeInventario<object>> ConfigurarAsync(Guid cooperativa, string modelo, int nivel, decimal? tope, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<object>(http, auth, HttpMethod.Put, $"{Base}/tenants/{cooperativa}", new { model = modelo, maxLevel = nivel, hardMonthlyLimitUsd = tope }, null, ct);

    public Task<ResultadoDeInventario<object>> AgregarTarifaAsync(TarifaNueva tarifa, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<object>(http, auth, HttpMethod.Post, $"{Base}/rates", tarifa, null, ct);
}

public sealed record AsistenteEnLaPlataforma(
    string VersionDelTexto, string TextoDeAceptacion, bool ModeloDisponible, decimal? TopeGlobalUsd, decimal CostoDelMesUsd,
    List<CooperativaConAsistente> Cooperativas, List<TarifaDelModelo> Tarifas);

public sealed record CooperativaConAsistente(
    Guid PublicId, string Nombre, bool Habilitado, bool Aceptado, string? AceptadoPor, DateOnly? AceptadoEl, string Modelo, int NivelMaximo, decimal? TopeDuroUsd,
    int Preguntas, decimal CostoUsd);

public sealed record TarifaDelModelo(
    string Modelo, DateOnly Desde, decimal Entrada, decimal EscrituraDeCache, decimal LecturaDeCache, decimal Salida, int? DesdeTokensLargos, decimal FactorDeLargos);

public sealed record TarifaNueva(
    string Model, DateOnly ValidFrom, decimal InputPerMillion, decimal CacheWritePerMillion, decimal CacheReadPerMillion, decimal OutputPerMillion,
    int? LongRequestFromTokens, decimal LongRequestFactor);

public static class RegistroDelAsistente
{
    /// <summary>Los clientes del asistente para los tres anfitriones.</summary>
    public static IServiceCollection AddClientesDelAsistente(this IServiceCollection services)
    {
        services.AddScoped<AsistenteClient>();
        services.AddScoped<AsistenteDePlataformaClient>();
        services.TryAddScoped<ContextoDePantalla>();
        return services;
    }

    /// <summary>El contexto de pantalla único y el handler que lo llena. Sólo WebAssembly y MAUI: en el servidor mezclaría a varios usuarios.</summary>
    public static IServiceCollection AddContextoDePantallaUnico(this IServiceCollection services)
    {
        services.AddSingleton<ContextoDePantalla>();
        services.AddTransient<ConsultasDeInformeHandler>();
        return services;
    }
}
