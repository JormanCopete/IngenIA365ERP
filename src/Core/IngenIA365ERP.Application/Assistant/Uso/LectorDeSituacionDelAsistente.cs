using IngenIA365ERP.Application.Assistant.Common;
using IngenIA365ERP.Application.Assistant.Modelo;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Assistant;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Entities.Assistant;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Assistant.Uso;

/// <summary>Lo que rige hoy para quien pregunta: configuración, gasto y decisión.</summary>
public sealed record SituacionDelAsistente(
    int UserId, Guid Cooperativa, bool Encendido, bool ModeloDisponible, string Modelo, bool GuardarTexto, SituacionDeUso Uso, DecisionDeUso Decision);

/// <summary>
/// Lee los parámetros de la cooperativa, lo que fijó el proveedor y lo gastado, y decide el nivel (feature 041, FR-060 a FR-064). El gasto
/// <b>se suma</b> de los mensajes: no hay contador aparte que se pueda desfasar.
/// </summary>
public sealed class LectorDeSituacionDelAsistente(
    IApplicationDbContext db, IAdminDbContext admin, ICurrentTenantService cooperativa, IActorActual actor, ICurrentUserPermissions permisos,
    ILectorDeParametros parametros, IModeloDeLenguaje modelo, ICacheService cache, IDateTimeService reloj, LimitesDeLaPlataforma plataforma)
{
    private static readonly TimeSpan VigenciaDelGastoGlobal = TimeSpan.FromSeconds(60);

    public async Task<Result<SituacionDelAsistente>> LeerAsync(CancellationToken ct)
    {
        var usuario = (await actor.ObtenerAsync(ct)).UserId;
        if (usuario is null || !Guid.TryParse(cooperativa.TenantId, out var tenant)) return Result.Failure<SituacionDelAsistente>(ErroresDelAsistente.SinUsuario());

        var hoy = reloj.HoyLocal;
        var fijado = await admin.AssistantTenantSettings.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenant, ct) ?? new AssistantTenantSetting();
        var porDia = await ValorAsync<int>(ParametrosDelAsistente.PreguntasPorUsuarioAlDia, hoy, ct);
        var nivel = int.Parse(await TextoAsync(ParametrosDelAsistente.NivelMaximo, hoy, ct));
        var tope = await ValorAsync<decimal>(ParametrosDelAsistente.TopeMensualUsd, hoy, ct);
        var detener = await TextoAsync(ParametrosDelAsistente.AlLlegarAlTope, hoy, ct) == ParametrosDelAsistente.Detener;

        var uso = new SituacionDeUso(
            NivelDeLaCooperativa: nivel, NivelDelProveedor: fijado.MaxLevel,
            PuedeLeerDatos: permisos.EsMaestroGlobal || (await permisos.ListAsync(ct)).Contains(PermisosDelAsistente.ReadData),
            GastoDelMes: await GastoDelMesAsync(db, hoy, ct), TopeDeLaCooperativa: tope, TopeDelProveedor: fijado.HardMonthlyLimitUsd, DetenerAlTope: detener,
            GastoDeLaPlataforma: await GastoGlobalAsync(hoy, ct), TopeDeLaPlataforma: plataforma.TopeGlobalMensualUsd,
            PreguntasDeHoy: await PreguntasDeHoyAsync(usuario.Value, hoy, ct), PreguntasPorDia: porDia);

        return new SituacionDelAsistente(usuario.Value, tenant, await ValorAsync<bool>(ParametrosDelAsistente.Encendido, hoy, ct), modelo.Disponible,
            fijado.Model, await ValorAsync<bool>(ParametrosDelAsistente.GuardarTexto, hoy, ct), uso, ReglasDeUsoDelAsistente.Decidir(uso));
    }

    /// <summary>La medianoche de Colombia de ese día, en UTC.</summary>
    public static DateTime InicioDelDia(DateOnly dia) =>
        new DateTimeOffset(dia.ToDateTime(TimeOnly.MinValue), IDateTimeService.DesfaseColombia).UtcDateTime;

    public static async Task<decimal> GastoDelMesAsync(IApplicationDbContext db, DateOnly hoy, CancellationToken ct)
    {
        var desde = InicioDelDia(new DateOnly(hoy.Year, hoy.Month, 1));
        // Las conversaciones que el usuario borró también gastaron.
        return await db.AssistantMessages.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.Role == AssistantRole.Assistant && m.CreatedAt >= desde).SumAsync(m => (decimal?)m.CostUsd, ct) ?? 0m;
    }

    private Task<int> PreguntasDeHoyAsync(int usuario, DateOnly hoy, CancellationToken ct)
    {
        var desde = InicioDelDia(hoy);
        return db.AssistantMessages.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(m => m.Role == AssistantRole.User && m.CreatedAt >= desde && m.Conversation!.UserId == usuario, ct);
    }

    private async Task<decimal> GastoGlobalAsync(DateOnly hoy, CancellationToken ct)
    {
        if (plataforma.TopeGlobalMensualUsd is null) return 0m;
        var clave = $"asistente:gasto-global:{hoy:yyyyMM}";
        if (await cache.GetAsync<GastoGuardado>(clave, ct) is { } guardado) return guardado.Usd;
        var primero = new DateOnly(hoy.Year, hoy.Month, 1);
        var total = await admin.AssistantUsage.AsNoTracking().Where(u => u.Day >= primero).SumAsync(u => (decimal?)u.CostUsd, ct) ?? 0m;
        await cache.SetAsync(clave, new GastoGuardado(total), VigenciaDelGastoGlobal, ct);
        return total;
    }

    private async Task<string> TextoAsync(string clave, DateOnly hoy, CancellationToken ct) =>
        (await parametros.LeerAsync(ParametrosDelAsistente.Modulo, clave, hoy, ct: ct)).Value.Texto;

    private async Task<T> ValorAsync<T>(string clave, DateOnly hoy, CancellationToken ct) =>
        (await parametros.LeerAsync(ParametrosDelAsistente.Modulo, clave, hoy, ct: ct)).Value.Como<T>()!;

    private sealed record GastoGuardado(decimal Usd);
}
