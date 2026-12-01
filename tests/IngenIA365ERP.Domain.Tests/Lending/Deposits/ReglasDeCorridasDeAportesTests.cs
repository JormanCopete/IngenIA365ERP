using FluentAssertions;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Deposits;
using M = IngenIA365ERP.Domain.Lending.Deposits.ReglasDeCorridasDeAportes.Motivos;

namespace IngenIA365ERP.Domain.Tests.Lending.Deposits;

/// <summary>
/// 2026-12-01 (pedido del dueño): las reglas puras de las corridas masivas de aportes —el mes desde el que rige una actualización, la cuota nueva de cada
/// cuenta según la acción y el ciclo de vida de la corrida y sus líneas—.
/// </summary>
public sealed class ReglasDeCorridasDeAportesTests
{
    private static readonly DateOnly Hoy = new(2026, 12, 15);

    [Fact]
    public void Rige_desde_el_primer_dia_de_un_mes_no_anterior_al_actual_y_el_futuro_queda_programado()
    {
        ReglasDeCorridasDeAportes.ValidarRigeDesde(new DateOnly(2026, 12, 1), Hoy).Should().BeNull();
        ReglasDeCorridasDeAportes.ValidarRigeDesde(new DateOnly(2027, 1, 1), Hoy).Should().BeNull();
        ReglasDeCorridasDeAportes.ValidarRigeDesde(new DateOnly(2026, 11, 1), Hoy)!.Codigo.Should().Be(ReglasDeCorridasDeAportes.CodigoRigeDesdeInvalido);
        ReglasDeCorridasDeAportes.ValidarRigeDesde(new DateOnly(2027, 1, 10), Hoy)!.Codigo.Should().Be(ReglasDeCorridasDeAportes.CodigoRigeDesdeInvalido);

        ReglasDeCorridasDeAportes.Programada(new DateOnly(2026, 12, 1), Hoy).Should().BeFalse("el mes en curso se aplica al confirmar");
        ReglasDeCorridasDeAportes.Programada(new DateOnly(2027, 1, 1), Hoy).Should().BeTrue();
    }

    [Theory]
    [InlineData(ContributionInstallmentAction.SetAmount, null, null, null, false)]
    [InlineData(ContributionInstallmentAction.SetAmount, -1, null, null, false)]
    [InlineData(ContributionInstallmentAction.SetAmount, 0, null, null, true)]
    [InlineData(ContributionInstallmentAction.ChangePercent, null, 0, null, false)]
    [InlineData(ContributionInstallmentAction.ChangePercent, null, 150, null, false)]
    [InlineData(ContributionInstallmentAction.ChangePercent, null, -5, null, true)]
    [InlineData(ContributionInstallmentAction.KeepAmount, null, null, null, false)]
    [InlineData(ContributionInstallmentAction.KeepAmount, null, null, RepaymentChannel.OwnPayroll, true)]
    [InlineData(ContributionInstallmentAction.FollowLine, null, null, null, true)]
    public void Los_datos_de_cada_accion(ContributionInstallmentAction accion, int? valor, int? porcentaje, RepaymentChannel? canal, bool valido) =>
        (ReglasDeCorridasDeAportes.ValidarActualizacion(accion, valor, porcentaje, canal) is null).Should().Be(valido);

    [Fact]
    public void Poner_un_valor_lo_deja_como_cuota_propia_y_si_ya_lo_tiene_queda_fuera()
    {
        Decidir(ContributionInstallmentAction.SetAmount, 35_018m, valor: 40_000m).Should()
            .Be(new ReglasDeCorridasDeAportes.CuotaNueva(40_000m, RepaymentChannel.Cashier, null));
        Decidir(ContributionInstallmentAction.SetAmount, null, valor: 40_000m).Propia.Should().Be(40_000m, "también la que seguía la línea");
        Decidir(ContributionInstallmentAction.SetAmount, 40_000m, valor: 40_000m).Omision.Should().Be(M.SinCambio);
    }

    [Fact]
    public void El_porcentaje_cambia_solo_una_cuota_propia_mayor_que_cero_con_el_redondeo_de_la_linea()
    {
        Decidir(ContributionInstallmentAction.ChangePercent, 35_018m, porcentaje: 5m).Propia.Should().Be(36_769m, "35.018 × 1,05 = 36.768,9, al peso");
        Decidir(ContributionInstallmentAction.ChangePercent, 40_000m, porcentaje: -10m).Propia.Should().Be(36_000m);
        Decidir(ContributionInstallmentAction.ChangePercent, null, porcentaje: 5m).Omision.Should().Be(M.SigueLaLinea);
        Decidir(ContributionInstallmentAction.ChangePercent, 0m, porcentaje: 5m).Omision.Should().Be(M.NoCobra);
    }

    [Fact]
    public void Seguir_la_linea_quita_la_cuota_propia_y_solo_el_canal_no_toca_la_cuota()
    {
        Decidir(ContributionInstallmentAction.FollowLine, 35_018m).Propia.Should().BeNull();
        Decidir(ContributionInstallmentAction.FollowLine, null).Omision.Should().Be(M.SinCambio, "ya sigue la línea");
        Decidir(ContributionInstallmentAction.KeepAmount, 35_018m, canal: RepaymentChannel.PaymasterDeduction).Should()
            .Be(new ReglasDeCorridasDeAportes.CuotaNueva(35_018m, RepaymentChannel.PaymasterDeduction, null));
        Decidir(ContributionInstallmentAction.KeepAmount, 35_018m, canal: RepaymentChannel.Cashier).Omision.Should().Be(M.SinCambio);
    }

    [Fact]
    public void La_corrida_programada_se_cancela_con_motivo_y_la_aplicada_se_deshace_con_motivo()
    {
        var run = new ContributionBulkRun { Number = "APM-000001", Kind = ContributionBulkRunKind.InstallmentUpdate, PreparedByUserId = 1 };
        run.SellarVistaPrevia("huella", 3, 2, DateTime.UtcNow);
        run.Confirmar(1, "Aporte 2027", programada: true, DateTime.UtcNow);
        run.Status.Should().Be(ContributionBulkRunStatus.Scheduled);
        var sinMotivo = () => run.Descartar(1, " ", DateTime.UtcNow);
        sinMotivo.Should().Throw<ArgumentException>();
        run.Descartar(1, "Se aplaza", DateTime.UtcNow);
        run.Status.Should().Be(ContributionBulkRunStatus.Discarded);

        var otra = new ContributionBulkRun { Number = "APM-000002", Kind = ContributionBulkRunKind.InstallmentUpdate, PreparedByUserId = 1 };
        otra.SellarVistaPrevia("huella", 1, 1, DateTime.UtcNow);
        otra.Confirmar(1, "Aporte", programada: false, DateTime.UtcNow);
        otra.Completar(DateTime.UtcNow);
        otra.Deshacer(1, "Error de valor", DateTime.UtcNow);
        otra.Status.Should().Be(ContributionBulkRunStatus.Undone);

        var apertura = new ContributionBulkRun { Number = "APM-000003", Kind = ContributionBulkRunKind.AccountOpening, PreparedByUserId = 1 };
        apertura.SellarVistaPrevia("huella", 1, 1, DateTime.UtcNow);
        apertura.Confirmar(1, "Apertura", programada: false, DateTime.UtcNow);
        apertura.Status.Should().Be(ContributionBulkRunStatus.Running);
        apertura.Completar(DateTime.UtcNow);
        var deshacerApertura = () => apertura.Deshacer(1, "No", DateTime.UtcNow);
        deshacerApertura.Should().Throw<ReglaDeCarteraException>();
    }

    private static ReglasDeCorridasDeAportes.CuotaNueva Decidir(ContributionInstallmentAction accion, decimal? actual, decimal? valor = null,
        decimal? porcentaje = null, RepaymentChannel? canal = null) =>
        ReglasDeCorridasDeAportes.Decidir(accion, actual, RepaymentChannel.Cashier, valor, porcentaje, canal, 1m, RoundingMode.AwayFromZero);
}
