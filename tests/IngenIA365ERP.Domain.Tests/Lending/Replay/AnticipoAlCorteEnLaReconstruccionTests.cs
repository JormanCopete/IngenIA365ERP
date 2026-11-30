using FluentAssertions;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Replay;

namespace IngenIA365ERP.Domain.Tests.Lending.Replay;

/// <summary>
/// 2026-11-29 (pedido del dueño): el anticipo de cuotas pagadas en el sistema anterior (<c>AdvanceAtCutoff</c>) deja <c>+Advance</c> por cuota sin
/// tocar el plan, y el día que vence la cuota el paso de anticipos la cubre: no queda vencida; lo que sobra pasa al anticipo general y cubre la siguiente.
/// </summary>
public class AnticipoAlCorteEnLaReconstruccionTests
{
    private static readonly DateOnly Desembolso = new(2027, 1, 15);

    private static EntradaDeOperacion Anticipo(DateOnly fecha, params AnticipoDeCuota[] cuotas) =>
        new("A1", LoanOperationKind.AdvanceAtCutoff, fecha, CreditosDePrueba.Instante(fecha, 16), 2)
        {
            Contenido = new ContenidoDeAnticipoAlCorte(cuotas),
        };

    private static EntradaDeReconstruccion Con(EntradaDeReconstruccion e, EntradaDeOperacion op) => e with { Operaciones = [.. e.Operaciones, op] };

    [Fact]
    public void El_anticipo_queda_por_cuota_sin_cambiar_el_plan()
    {
        var credito = CreditosDePrueba.Simple();
        var fecha = Desembolso.AddDays(5);
        var antes = MotorDeCartera.Reconstruir(credito, fecha);
        var despues = MotorDeCartera.Reconstruir(Con(credito, Anticipo(fecha, new AnticipoDeCuota(1, 300_000m))), fecha, fecha);

        despues.Saldo(LoanConcept.Advance, 1).Should().Be(300_000m);
        despues.Saldo(LoanConcept.Principal).Should().Be(antes.Saldo(LoanConcept.Principal));
        despues.Plan!.Cuotas.Select(c => c.Total).Should().Equal(antes.Plan!.Cuotas.Select(c => c.Total));
        despues.Libro.Movimientos.Should().Contain(m => m.Clase == LoanTransactionKind.OpeningBalance && m.Concepto == LoanConcept.Advance
                                                        && m.Cuota == 1 && m.Monto == 300_000m && m.OperacionId == "A1");
    }

    [Fact]
    public void Al_vencer_el_anticipo_cubre_la_cuota_y_lo_que_sobra_cubre_la_siguiente()
    {
        var credito = CreditosDePrueba.Simple();
        var fecha = Desembolso.AddDays(5);
        var plan = MotorDeCartera.Reconstruir(credito, fecha).Plan!;
        var primera = plan.Cuotas[0];
        var segunda = plan.Cuotas[1];
        // Lo pagado por las dos primeras cuotas, unos pesos de más, todo como anticipo de la primera.
        var pagado = primera.Total + segunda.Total + 50m;

        var despues = MotorDeCartera.Reconstruir(Con(credito, Anticipo(fecha, new AnticipoDeCuota(1, pagado))), segunda.Vencimiento.AddDays(3));

        despues.Cuotas.Where(c => c.Vencida).Should().OnlyContain(c => c.CapitalPendiente == 0m, "las dos cuotas que vencieron las cubrió el anticipo");
        despues.Saldo(LoanConcept.CurrentInterest, 1).Should().Be(0m);
        despues.Saldo(LoanConcept.CurrentInterest, 2).Should().Be(0m);
        despues.Saldo(LoanConcept.DefaultInterest).Should().Be(0m, "lo cubierto el día del vencimiento no causa mora");
        despues.CapitalVencido.Should().Be(0m);
        despues.AnticiposAplicados.Select(a => a.Cuota).Should().Equal(1, 2);
        despues.AnticiposAplicados.Should().OnlyContain(a => a.Cubierta);
        despues.Anticipo.Should().BeGreaterThan(0m).And.BeLessThan(pagado, "queda sólo lo que sobró de las dos cuotas");
        despues.Saldo(LoanConcept.Advance, 1).Should().Be(0m, "lo que sobró de la primera pasó al anticipo general");
    }

    [Fact]
    public void Un_anticipo_de_una_cuota_que_no_existe_no_se_aplica()
    {
        var credito = CreditosDePrueba.Simple();
        var fecha = Desembolso.AddDays(5);

        var accion = () => MotorDeCartera.Reconstruir(Con(credito, Anticipo(fecha, new AnticipoDeCuota(99, 100_000m))), fecha);

        accion.Should().Throw<ReglaDeCarteraException>().Which.Problema.Codigo.Should().Be(InterpreteDeAnticipoAlCorte.CodigoAnticipoInvalido);
    }
}
