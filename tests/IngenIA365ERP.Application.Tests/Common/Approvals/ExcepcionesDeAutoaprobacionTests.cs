using FluentAssertions;
using IngenIA365ERP.Application.Common.Approvals;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Approvals;
using IngenIA365ERP.Domain.Entities.Approvals;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Receipts.Parameters;

namespace IngenIA365ERP.Application.Tests.Common.Approvals;

/// <summary>
/// Feature 030: <c>TES/UnaPersonaHaceTodo</c> deja a quien preparó un lote o pidió un traslado aprobarlo (creador, solicitante y participante), sólo en los niveles
/// de Tesorería; apagado, o en otro nivel, la segregación fija sigue igual.
/// </summary>
public class ExcepcionesDeAutoaprobacionTests
{
    private const int Preparo = 10;
    private static readonly DateOnly Hoy = new(2026, 12, 2);
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();

    private static ApprovalRequest Solicitud(string permiso)
    {
        var s = new ApprovalRequest { Subject = ApprovalSubjects.PaymentBatchApproval, CreatedByUserId = Preparo, RequestedByUserId = Preparo, CurrentLevel = 1 };
        s.SellarNiveles([new NivelDeAprobacion(1, 0m, permiso)]);
        s.SellarExcluidos([Preparo]);
        return s;
    }

    private void Encender()
    {
        _db.ParameterVersions.Add(new ParameterVersion
        {
            Module = ParametrosDeRecaudoYTesoreria.ModuloTesoreria, Key = ParametrosDeRecaudoYTesoreria.TesoreriaUnaPersonaHaceTodo,
            ScopeKind = ParameterScopeKind.None, Value = "true", ValidFrom = Hoy.AddDays(-1), Reason = "prueba",
        });
        _db.SaveChanges();
    }

    [Fact]
    public async Task Apagado_quien_preparo_el_lote_no_lo_aprueba()
    {
        var e = await ExcepcionesDeAutoaprobacion.CargarAsync(_db, new LectorDeParametros(_db), Hoy, default);

        e.Validar(Preparo, Solicitud("Treasury.Batches.Approve")).Should().Be(MotivoDeExclusion.Creator);
    }

    [Fact]
    public async Task Encendido_quien_preparo_aprueba_el_lote_y_el_traslado_pero_no_otro_nivel()
    {
        Encender();
        var e = await ExcepcionesDeAutoaprobacion.CargarAsync(_db, new LectorDeParametros(_db), Hoy, default);

        e.Validar(Preparo, Solicitud("Treasury.Batches.Approve")).Should().BeNull();
        e.Validar(Preparo, Solicitud("Treasury.Transfers.Approve")).Should().BeNull();
        e.Validar(Preparo, Solicitud("Treasury.LiquidityFund.Approve")).Should().Be(MotivoDeExclusion.Creator);
    }

    [Fact]
    public async Task Sin_lector_no_hay_excepcion() =>
        (await ExcepcionesDeAutoaprobacion.CargarAsync(_db, null, Hoy, default)).Tesoreria.Should().BeFalse();
}
