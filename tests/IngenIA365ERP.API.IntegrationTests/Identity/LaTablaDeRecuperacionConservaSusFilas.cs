using System.Security.Cryptography;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.API.IntegrationTests.Identity;

/// <summary>
/// La migración <c>RecuperacionMfaConSuConfiguracion</c> renombra una tabla que ya está en producción: es el rastro de quién pidió retirarle el
/// segundo factor a quién y no puede perder una fila. Los contenedores arrancan vacíos y migrados, así que aquí se siembra, se devuelve la
/// migración y se vuelve a aplicar: corren el <c>Down</c> y el <c>Up</c> de verdad, en el motor de <c>DB_PROVIDER</c>.
/// </summary>
public sealed class LaTablaDeRecuperacionConservaSusFilas(CentralIdentityApiFixture fx) : IClassFixture<CentralIdentityApiFixture>
{
    private const string ComoSeLlamaba = "MfaRecoveryRequests";
    private const string ComoSeLlama = "ADM_MfaRecoveryRequests";

    [Fact]
    public async Task Devolver_y_volver_a_aplicar_la_migracion_no_pierde_ni_cambia_una_fila()
    {
        using var scope = fx.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();
        var ahora = new DateTime(2026, 12, 22, 15, 0, 0, DateTimeKind.Utc);
        var viva = Nueva(ahora);
        var cancelada = Nueva(ahora);
        cancelada.Cancelar(ahora.AddHours(1), MfaRecoveryRequest.Motivos.LaPersonaCancelo);
        var retirada = Nueva(ahora);
        retirada.IsDeleted = true;
        db.MfaRecoveryRequests.AddRange(viva, cancelada, retirada);
        await db.SaveChangesAsync();
        var antes = await FilasAsync(db);
        Assert.Equal(3, antes.Count);

        var migrador = db.GetService<IMigrator>();
        await migrador.MigrateAsync("IntegracionesDeEntradaAdmin");
        Assert.Equal((1, 0), (await TablasAsync(db, ComoSeLlamaba), await TablasAsync(db, ComoSeLlama)));
        await migrador.MigrateAsync();
        Assert.Equal((0, 1), (await TablasAsync(db, ComoSeLlamaba), await TablasAsync(db, ComoSeLlama)));

        Assert.Equal(antes, await FilasAsync(db));

        // Lo que antes no regía: lo retirado no se lee y dos solicitudes no comparten enlace.
        Assert.Equal(2, await db.MfaRecoveryRequests.CountAsync());
        db.MfaRecoveryRequests.Add(MfaRecoveryRequest.Crear(Guid.NewGuid(), viva.TokenHash, RandomNumberGenerator.GetBytes(32), ahora,
            TimeSpan.FromHours(24), TimeSpan.FromHours(72), null));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    private static MfaRecoveryRequest Nueva(DateTime ahora) => MfaRecoveryRequest.Crear(Guid.NewGuid(), RandomNumberGenerator.GetBytes(32),
        RandomNumberGenerator.GetBytes(32), ahora, TimeSpan.FromHours(24), TimeSpan.FromHours(72), "192.0.2.10");

    private static async Task<List<string>> FilasAsync(AdminDbContext db) =>
        (await db.MfaRecoveryRequests.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.Id).ToListAsync())
        .Select(r => string.Join('|', r.Id, r.PublicId, r.CentralUserId, Convert.ToHexString(r.TokenHash), Convert.ToHexString(r.CancelTokenHash),
            r.EjecutableDesde.Ticks, r.ExpiraEn.Ticks, r.CanceladaEn?.Ticks, r.MotivoDeCancelacion, r.IpSolicitante, r.IsDeleted, r.CreatedAt.Ticks,
            r.CreatedBy)).ToList();

    private static Task<int> TablasAsync(AdminDbContext db, string nombre) => db.Database
        .SqlQuery<int>($"SELECT CAST(COUNT(*) AS int) AS \"Value\" FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = {nombre}")
        .SingleAsync();
}
