using FluentAssertions;
using IngenIA365ERP.Application.AjustesDeCartera;
using IngenIA365ERP.Application.Common.Approvals;
using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Common.Security;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Approvals;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Entities.Approvals;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Enums.Approvals;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Lending.Parameters;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.AjustesDeCartera;

/// <summary>
/// 2026-12-05 (revisión de la feature 035): quien armó, cambió o revisó una nota de ajuste no la aprueba. La nota anota a cada uno
/// (<see cref="AdjustmentNote.Anotar"/>), enviarla los pasa al motor como participantes y tanto el motor como la fuente los excluyen, salvo
/// <c>Ajustes.UnaPersonaHaceTodo</c> (D1). Hasta ese día sólo se excluía a quien la preparó y a quien la envió.
/// </summary>
public class SegregacionDeLaNotaTests
{
    private const int Preparo = 10;
    private const int Cambio = 20;
    private const int Reviso = 30;
    private const int Otro = 40;
    private static readonly DateOnly Hoy = new(2026, 12, 5);
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();

    [Fact]
    public void La_nota_anota_a_cada_participante_una_vez_y_en_orden()
    {
        var nota = new AdjustmentNote { Number = "AJ-000001", PreparedByUserId = Preparo };
        nota.Participantes().Should().BeEmpty();

        nota.Anotar(Reviso);
        nota.Anotar(Preparo);
        nota.Anotar(Reviso);
        nota.Anotar(null);

        nota.Participantes().Should().Equal(Preparo, Reviso);
        nota.ParticipantUserIdsJson.Should().Be("[10,30]");
    }

    [Theory]
    [InlineData(Cambio)]
    [InlineData(Reviso)]
    public async Task Quien_cambio_o_reviso_la_nota_no_la_aprueba(int decisor)
    {
        var solicitud = Solicitud(NotaConParticipantes());

        var motor = await ExcepcionesDeAutoaprobacion.CargarAsync(_db, new LectorDeParametros(_db), Hoy, default);
        motor.Validar(decisor, solicitud).Should().Be(MotivoDeExclusion.Participant, "el motor excluye a los participantes sellados");

        var r = await Fuente().AlAprobarElNivelAsync(solicitud, decisor, ApprovalMethod.OwnSession, esElUltimo: true, default);
        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be(ErroresDeAjustes.CodigoAutoaprobacion);
    }

    [Fact]
    public async Task Otra_persona_la_aprueba()
    {
        var solicitud = Solicitud(NotaConParticipantes());

        var motor = await ExcepcionesDeAutoaprobacion.CargarAsync(_db, new LectorDeParametros(_db), Hoy, default);
        motor.Validar(Otro, solicitud).Should().BeNull();
        (await Fuente().AlAprobarElNivelAsync(solicitud, Otro, ApprovalMethod.OwnSession, esElUltimo: true, default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Con_una_persona_que_hace_todo_quien_reviso_tambien_la_aprueba()
    {
        _db.ParameterVersions.Add(new ParameterVersion
        {
            Module = ParametrosDeCartera.Modulo, Key = ParametrosDeCartera.AjustesUnaPersonaHaceTodo, ScopeKind = ParameterScopeKind.None, Value = "true",
            ValidFrom = Hoy.AddDays(-1), Reason = "prueba",
        });
        await _db.SaveChangesAsync();
        var solicitud = Solicitud(NotaConParticipantes());

        var motor = await ExcepcionesDeAutoaprobacion.CargarAsync(_db, new LectorDeParametros(_db), Hoy, default);
        motor.Validar(Reviso, solicitud).Should().BeNull();
        motor.Validar(Preparo, solicitud).Should().BeNull();
        (await Fuente().AlAprobarElNivelAsync(solicitud, Reviso, ApprovalMethod.OwnSession, esElUltimo: true, default)).IsSuccess.Should().BeTrue();
    }

    /// <summary>Preparó 10, cambió las líneas 20 y revisó 30; la envió quien la preparó.</summary>
    private static AdjustmentNote NotaConParticipantes()
    {
        var nota = new AdjustmentNote { Number = "AJ-000001", PreparedByUserId = Preparo };
        nota.Anotar(Preparo);
        nota.Anotar(Cambio);
        nota.Anotar(Reviso);
        return nota;
    }

    /// <summary>La solicitud como la deja el motor: creador, solicitante y participantes sellados como excluidos.</summary>
    private static ApprovalRequest Solicitud(AdjustmentNote nota)
    {
        var s = new ApprovalRequest
        {
            Subject = ApprovalSubjects.AdjustmentNote, SourceType = ApprovalSourceTypes.AdjustmentNote, CreatedByUserId = nota.PreparedByUserId,
            RequestedByUserId = Preparo, CurrentLevel = 1, Amount = 1_000m, OperationDate = Hoy,
        };
        s.SellarNiveles([new NivelDeAprobacion(1, 0m, FuenteDeAprobacionDeAjustes.PermisoDeAprobar)]);
        s.SellarExcluidos([nota.PreparedByUserId, Preparo, .. nota.Participantes(), Preparo]);
        return s;
    }

    private FuenteDeAprobacionDeAjustes Fuente()
    {
        var reloj = Substitute.For<IDateTimeService>();
        reloj.HoyLocal.Returns(Hoy);
        // Para decidir el nivel sólo cuentan la segregación y el monto: lo de aplicar la nota no se toca.
        return new FuenteDeAprobacionDeAjustes(_db, Substitute.For<IAjustesEnRecaudo>(), null!, null!, new PersonasDeLosUsuarios(_db), new LectorDeParametros(_db),
            null!, reloj);
    }
}
