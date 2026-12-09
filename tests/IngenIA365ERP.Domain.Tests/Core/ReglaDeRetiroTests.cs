using System.Globalization;
using FluentAssertions;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;

namespace IngenIA365ERP.Domain.Tests.Core;

/// <summary>
/// La regla única de «retirado» de la ficha del asociado (2026-12-09): la leen originación, ventas a crédito, cargos masivos, Transporte, el ciclo
/// diario, la pérdida esperada, la carga de captaciones y el consumo del retiro aprobado. Antes cada uno tenía la suya y no coincidían (unos miraban
/// sólo el estado, otros sólo la fecha, otros ignoraban el reingreso). (nuevo)
/// </summary>
public sealed class ReglaDeRetiroTests
{
    private static readonly DateOnly Hoy = new(2026, 12, 9);

    private static DateOnly? F(string? iso) => iso is null ? null : DateOnly.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    [Theory]
    // Vigente sin historia.
    [InlineData("A", null, null, false)]
    [InlineData(null, null, null, false)]
    // Retirado por el estado, aun sin fecha (la carga de un retirado viejo).
    [InlineData("R", null, null, true)]
    [InlineData(" r ", null, null, true)]
    // Retirado por la fecha cumplida, aunque alguien haya puesto «Activo» a mano.
    [InlineData("A", "2026-06-30", null, true)]
    [InlineData("R", "2026-06-30", null, true)]
    // Retiro programado para después: hoy todavía no, salvo que el estado ya diga R.
    [InlineData("A", "2026-12-31", null, false)]
    // Reingresado después del retiro: vigente, aunque el estado diga R.
    [InlineData("A", "2026-06-30", "2026-12-01", false)]
    [InlineData("R", "2026-06-30", "2026-12-01", false)]
    // Reingreso el mismo día del retiro.
    [InlineData("A", "2026-06-30", "2026-06-30", false)]
    // Un reingreso viejo no cubre un retiro posterior.
    [InlineData("R", "2026-06-30", "2025-01-15", true)]
    // Un reingreso con fecha posterior a hoy todavía no cuenta.
    [InlineData("R", "2026-06-30", "2026-12-31", true)]
    // Reingreso sin fecha de retiro (un retirado sin fecha que volvió).
    [InlineData("A", null, "2026-12-01", false)]
    public void Retirado_en_una_fecha(string? estado, string? retiro, string? reingreso, bool esperado)
    {
        Associate.RetiradoEn(estado, F(retiro), F(reingreso), Hoy).Should().Be(esperado);
        new Associate { Status = estado, WithdrawalDate = F(retiro), RejoinDate = F(reingreso) }.RetiradoEn(Hoy).Should().Be(esperado);
    }

    [Theory]
    [InlineData("A", null, null)]
    [InlineData("R", null, null)]
    [InlineData("r", null, null)]
    [InlineData("I", "2026-06-30", null)]
    [InlineData("A", "2026-12-31", null)]
    [InlineData("A", "2026-06-30", "2026-12-01")]
    [InlineData("R", "2026-06-30", "2026-06-30")]
    [InlineData("R", "2026-06-30", "2025-01-15")]
    [InlineData("R", "2026-06-30", "2026-12-31")]
    [InlineData("A", null, "2026-12-01")]
    public void La_expresion_para_la_base_dice_lo_mismo_que_la_regla(string? estado, string? retiro, string? reingreso)
    {
        var a = new Associate { Status = estado, WithdrawalDate = F(retiro), RejoinDate = F(reingreso) };
        Associate.NoRetiradoEn(Hoy).Compile()(a).Should().Be(!a.RetiradoEn(Hoy));
    }

    [Theory]
    // Para un corte pasado cuentan las fechas, no el estado de hoy.
    [InlineData("2026-06-30", null, "2026-06-29", false)]
    [InlineData("2026-06-30", null, "2026-06-30", true)]
    [InlineData("2026-06-30", "2026-12-01", "2026-11-30", true)]
    [InlineData("2026-06-30", "2026-12-01", "2026-12-01", false)]
    [InlineData(null, null, "2026-12-01", false)]
    public void Retirado_por_fechas_a_un_corte(string? retiro, string? reingreso, string corte, bool esperado) =>
        Associate.RetiradoPorFechasEn(F(retiro), F(reingreso), F(corte)!.Value).Should().Be(esperado);

    [Fact]
    public void Reingresar_deja_la_ficha_vigente_y_conserva_la_fecha_de_retiro()
    {
        var a = new Associate { Status = "R", WithdrawalDate = new DateOnly(2026, 6, 30) };
        a.Reingresar(new DateOnly(2026, 12, 1));

        a.Status.Should().Be(Associate.EstadoVigente);
        a.RejoinDate.Should().Be(new DateOnly(2026, 12, 1));
        a.WithdrawalDate.Should().Be(new DateOnly(2026, 6, 30));
        a.RetiradoEn(Hoy).Should().BeFalse();
        a.RetiradoEn(new DateOnly(2026, 11, 30)).Should().BeTrue("antes del reingreso seguía retirado por la fecha");
    }

    [Theory]
    [InlineData(MembershipWithdrawalStatus.Filed, true)]
    [InlineData(MembershipWithdrawalStatus.Approved, true)]
    [InlineData(MembershipWithdrawalStatus.Settled, false)]
    [InlineData(MembershipWithdrawalStatus.ToRedo, false)]
    public void El_reingreso_desiste_solo_el_retiro_sin_liquidar(MembershipWithdrawalStatus estado, bool desiste)
    {
        var retiro = new MembershipWithdrawal { Number = "RET-000001", Status = estado };
        retiro.LoDesisteElReingreso.Should().Be(desiste);

        var accion = () => retiro.DesistirPorReingreso("Reingreso del asociado el 2026-12-01: acta 16", new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc));
        if (desiste)
        {
            accion();
            retiro.Status.Should().Be(MembershipWithdrawalStatus.Desisted);
            retiro.DesistReason.Should().Be("Reingreso del asociado el 2026-12-01: acta 16");
            retiro.DesistedAt.Should().Be(new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc));
        }
        else
        {
            accion.Should().Throw<ReglaDeCarteraException>();
            retiro.Status.Should().Be(estado);
        }
    }
}
