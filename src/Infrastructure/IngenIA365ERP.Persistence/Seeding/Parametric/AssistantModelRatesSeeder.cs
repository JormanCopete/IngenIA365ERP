using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Persistence.Seeding.Parametric;

/// <summary>
/// La tarifa inicial del modelo del asistente (feature 041, FR-062), en la base administrativa. Sólo inserta lo que falta: una tarifa que el
/// proveedor registre después manda desde su fecha. Los precios son los publicados el 2026-12-10.
/// </summary>
public sealed class AssistantModelRatesSeeder : IDataSeeder
{
    public const string Migracion = "AsistenteIntegradoAdmin";

    public int Order => 7;
    public SeedCategory Category => SeedCategory.Parametric;
    public SeedScope Scope => SeedScope.Admin;

    public static IReadOnlyList<AssistantModelRate> Iniciales() =>
    [
        new()
        {
            Model = AssistantTenantSetting.ModeloDeFabrica, ValidFrom = new DateOnly(2026, 12, 1),
            InputPerMillion = 0.10m, CacheWritePerMillion = 0.125m, CacheReadPerMillion = 0.01m, OutputPerMillion = 0.50m,
            LongRequestFromTokens = 100_000, LongRequestFactor = 5m, CreatedBy = "Seed",
        },
    ];

    public async Task<int> SeedAsync(SeedContext context, CancellationToken ct)
    {
        var admin = context.Admin!;
        var aplicadas = await admin.Database.GetAppliedMigrationsAsync(ct);
        if (!aplicadas.Any(m => m.EndsWith("_" + Migracion, StringComparison.Ordinal)))
        {
            context.Logger.LogInformation("[Asistente.SinTablas] La base administrativa no tiene todavía la migración {Migracion}: no se siembran tarifas.", Migracion);
            return 0;
        }
        return await AplicarAsync(admin, ct);
    }

    public static async Task<int> AplicarAsync(IAdminDbContext admin, CancellationToken ct)
    {
        var nuevas = 0;
        foreach (var tarifa in Iniciales())
        {
            if (await admin.AssistantModelRates.IgnoreQueryFilters().AnyAsync(t => t.Model == tarifa.Model, ct)) continue;
            admin.AssistantModelRates.Add(tarifa);
            nuevas++;
        }
        if (nuevas > 0) await admin.SaveChangesAsync(ct);
        return nuevas;
    }
}
