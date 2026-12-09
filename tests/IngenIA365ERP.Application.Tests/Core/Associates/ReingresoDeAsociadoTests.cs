using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Core.Associates.Commands.RejoinAssociate;
using IngenIA365ERP.Application.Core.Associates.Commands.SaveAssociateWithPerson;
using IngenIA365ERP.Application.Core.Associates.Commands.UpdateAssociate;
using IngenIA365ERP.Application.Core.Associates.Queries;
using IngenIA365ERP.Application.Lending.Origination;
using IngenIA365ERP.Application.Tests.Core.People;
using IngenIA365ERP.Domain.Entities.Core;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Core.Associates;

/// <summary>
/// El reingreso de un asociado retirado (pedido y decisiones del dueño del 2026-12-09): el comando valida la fecha y el estado, llama a la Cartera por
/// su puerto (aquí un doble) y deja la ficha vigente con la fecha de reingreso sin borrar la de retiro. El estado no vuelve de «retirado» editando la
/// ficha (<c>Associate.UseRejoin</c>). Lo que hace la Cartera se prueba en <c>RetiroDeAsociadoTests</c>. (nuevo)
/// </summary>
public sealed class ReingresoDeAsociadoTests
{
    private static readonly DateOnly Hoy = new(2026, 12, 9);
    private static readonly DateOnly Retiro = new(2026, 6, 30);

    private readonly PersonasTestData _d = new();
    private readonly IReingresoEnCartera _cartera = Substitute.For<IReingresoEnCartera>();

    public ReingresoDeAsociadoTests()
    {
        _d.Clock.HoyLocal.Returns(Hoy);
        _cartera.ReingresarAsync(Arg.Any<SolicitudDeReingresoEnCartera>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ReingresoEnCarteraDto("RET-000004", 1, false)));
    }

    private RejoinAssociateCommandHandler Handler() => new(_d.Db, _cartera, _d.Clock, _d.User);

    private static RejoinAssociateCommand Comando(Guid asociado, DateOnly fecha, string motivo = "Aprobado en el acta 16") =>
        new(asociado, fecha, motivo) { OperationKey = Guid.NewGuid() };

    /// <summary>Una asociada retirada el 30/06/2026 (estado R), con ingreso en 2020.</summary>
    private Associate Retirada(string estado = "R", DateOnly? retiro = null, DateOnly? reingreso = null)
    {
        var persona = _d.Persona(asociada: true);
        var a = _d.Db.Associates.Single(x => x.PersonId == persona.Id);
        a.Status = estado;
        a.JoinDate = new DateOnly(2020, 3, 1);
        a.WithdrawalDate = retiro ?? Retiro;
        a.RejoinDate = reingreso;
        _d.Db.SaveChanges();
        _d.Db.ChangeTracker.Clear();
        return a;
    }

    [Fact]
    public async Task Reingresa_con_la_fecha_conserva_el_retiro_y_pasa_el_motivo_a_la_Cartera()
    {
        var a = Retirada();

        var r = await Handler().Handle(Comando(a.PublicId, new DateOnly(2026, 12, 1)), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        r.Value.RejoinDate.Should().Be(new DateOnly(2026, 12, 1));
        r.Value.WithdrawalDate.Should().Be(Retiro);
        r.Value.DesistedWithdrawalNumber.Should().Be("RET-000004");
        r.Value.HasActiveContributionAccount.Should().BeFalse();
        var ficha = await _d.Db.Associates.AsNoTracking().SingleAsync(x => x.Id == a.Id);
        ficha.Status.Should().Be(Associate.EstadoVigente);
        ficha.RejoinDate.Should().Be(new DateOnly(2026, 12, 1));
        ficha.WithdrawalDate.Should().Be(Retiro);
        ficha.UpdatedBy.Should().Be("operador@demo");
        ficha.RetiradoEn(Hoy).Should().BeFalse();
        var persona = await _d.Db.People.AsNoTracking().SingleAsync(p => p.Id == a.PersonId);
        await _cartera.Received(1).ReingresarAsync(
            Arg.Is<SolicitudDeReingresoEnCartera>(s => s.PersonPublicId == persona.PublicId && s.RejoinDate == new DateOnly(2026, 12, 1)
                                                       && s.Reason == "Aprobado en el acta 16"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Tambien_reingresa_al_activo_cuyo_retiro_ya_se_cumplio()
    {
        // El caso que motivó el pedido: alguien cambió «Retirado» por «Activo» a mano y la fecha de retiro quedó.
        var a = Retirada(estado: "A");

        (await Handler().Handle(Comando(a.PublicId, Hoy), default)).IsSuccess.Should().BeTrue();
        (await _d.Db.Associates.AsNoTracking().SingleAsync(x => x.Id == a.Id)).RejoinDate.Should().Be(Hoy);
    }

    [Fact]
    public async Task Rechaza_la_fecha_futura_la_anterior_al_retiro_y_al_que_no_esta_retirado_sin_llamar_a_la_Cartera()
    {
        var a = Retirada();
        (await Handler().Handle(Comando(a.PublicId, Hoy.AddDays(1)), default)).Error.Code.Should().Be(RejoinAssociateCommandHandler.CodigoFechaFutura);
        (await Handler().Handle(Comando(a.PublicId, Retiro.AddDays(-1)), default)).Error.Code.Should().Be(RejoinAssociateCommandHandler.CodigoAntesDelRetiro);

        var vigente = Retirada(estado: "A", retiro: new DateOnly(2025, 1, 31), reingreso: new DateOnly(2025, 6, 1));
        (await Handler().Handle(Comando(vigente.PublicId, Hoy), default)).Error.Code.Should().Be(RejoinAssociateCommandHandler.CodigoNoRetirado);

        (await Handler().Handle(Comando(Guid.NewGuid(), Hoy), default)).Error.Code.Should().Be(RejoinAssociateCommandHandler.CodigoInexistente);
        await _cartera.DidNotReceive().ReingresarAsync(Arg.Any<SolicitudDeReingresoEnCartera>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sin_fecha_de_retiro_no_reingresa_antes_del_ingreso()
    {
        var persona = _d.Persona(asociada: true);
        var a = _d.Db.Associates.Single(x => x.PersonId == persona.Id);
        a.Status = "R";
        a.JoinDate = new DateOnly(2026, 1, 15);
        _d.Db.SaveChanges();

        (await Handler().Handle(Comando(a.PublicId, new DateOnly(2026, 1, 14)), default)).Error.Code
            .Should().Be(RejoinAssociateCommandHandler.CodigoAntesDelIngreso);
    }

    [Fact]
    public async Task Si_la_Cartera_lo_impide_la_ficha_no_cambia()
    {
        var a = Retirada();
        _cartera.ReingresarAsync(Arg.Any<SolicitudDeReingresoEnCartera>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ReingresoEnCarteraDto>(new Error("Lending.MembershipWithdrawal.SettledBlocksRejoin", "Liquidado.")));

        var r = await Handler().Handle(Comando(a.PublicId, Hoy), default);

        r.Error.Code.Should().Be("Lending.MembershipWithdrawal.SettledBlocksRejoin");
        _d.Db.ChangeTracker.Clear();
        (await _d.Db.Associates.AsNoTracking().SingleAsync(x => x.Id == a.Id)).Status.Should().Be("R");
    }

    [Fact]
    public async Task Una_version_vieja_de_la_ficha_pide_recargar()
    {
        var a = Retirada();
        var r = await Handler().Handle(Comando(a.PublicId, Hoy) with { AssociateVersion = "123" }, default);
        r.Error.Code.Should().Be(UpdateAssociateWithPersonCommandHandler.AsociadoCambiado().Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void El_motivo_es_obligatorio(string motivo) =>
        new RejoinAssociateCommandValidator().Validate(Comando(Guid.NewGuid(), Hoy, motivo)).IsValid.Should().BeFalse();

    [Fact]
    public async Task Editar_la_ficha_no_saca_de_retirado_pero_deja_cambiar_lo_demas()
    {
        var a = Retirada();
        var editar = new UpdateAssociateCommandHandler(_d.Db, _d.Clock, _d.User);

        (await editar.Handle(new UpdateAssociateCommand { PublicId = a.PublicId, Status = "A" }, default)).Error.Code
            .Should().Be(UpdateAssociateCommandHandler.UseRejoinCode);
        (await editar.Handle(new UpdateAssociateCommand { PublicId = a.PublicId, Status = "I" }, default)).Error.Code
            .Should().Be(UpdateAssociateCommandHandler.UseRejoinCode);
        (await editar.Handle(new UpdateAssociateCommand { PublicId = a.PublicId, Status = "R", CategoryRating = "B" }, default))
            .IsSuccess.Should().BeTrue("seguir retirado y cambiar otros datos se puede");
    }

    [Fact]
    public async Task El_detalle_dice_si_esta_retirado_y_trae_las_fechas()
    {
        var a = Retirada();
        var detalle = (await new GetAssociateByIdQueryHandler(_d.Db, _d.Clock).Handle(new GetAssociateByIdQuery(a.PublicId), default)).Value;
        detalle.IsWithdrawn.Should().BeTrue();
        detalle.WithdrawalDate.Should().Be(Retiro);
        detalle.RejoinDate.Should().BeNull();

        await Handler().Handle(Comando(a.PublicId, Hoy), default);
        _d.Db.ChangeTracker.Clear();
        var despues = (await new GetAssociateByIdQueryHandler(_d.Db, _d.Clock).Handle(new GetAssociateByIdQuery(a.PublicId), default)).Value;
        despues.IsWithdrawn.Should().BeFalse();
        despues.RejoinDate.Should().Be(Hoy);
        despues.WithdrawalDate.Should().Be(Retiro);
    }

    // ------------------------------------------------------------------------------------- antigüedad al reingresar --

    [Theory]
    // Sin reingreso: la antigüedad corre desde el ingreso.
    [InlineData("2020-03-01", null, null, false, "2020-03-01")]
    // Reinicia (el defecto): desde el reingreso.
    [InlineData("2020-03-01", "2026-06-30", "2026-12-01", false, "2026-12-01")]
    // Suma los períodos: el ingreso corrido por los días que estuvo retirado (154).
    [InlineData("2020-03-01", "2026-06-30", "2026-12-01", true, "2020-08-02")]
    public void La_antiguedad_desde_reinicia_o_suma_periodos(string ingreso, string? retiro, string? reingreso, bool suma, string esperada) =>
        PersonaDeOriginacion.AntiguedadDesde(F(ingreso), retiro is null ? null : F(retiro), reingreso is null ? null : F(reingreso), Hoy, suma)
            .Should().Be(F(esperada));

    private static DateOnly F(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
