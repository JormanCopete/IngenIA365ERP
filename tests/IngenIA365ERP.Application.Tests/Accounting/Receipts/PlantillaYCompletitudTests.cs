using FluentAssertions;
using IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Common.Integration.Contracts.Treasury;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Accounting.Integration;
using MediatR;
using NSubstitute;
using static IngenIA365ERP.Application.Tests.Accounting.Receipts.MatricesDePrueba;

namespace IngenIA365ERP.Application.Tests.Accounting.Receipts;

/// <summary>
/// Feature 015, US8, T0249 (FR-143, FR-227): la plantilla lista filas sugeridas <b>sin cuenta</b> según la configuración real —una por caja en <c>Caja</c>, por
/// naturaleza en el puente del módulo, por concepto, por cuenta propia, por clase de orden; en los roles de resultado, una por hecho— y ninguna regla viene sembrada;
/// la completitud cuenta cada hecho y deja aparte los roles por vínculo. Prueba escrita, sin correr.
/// </summary>
public class PlantillaYCompletitudTests
{
    private static readonly IReadOnlyList<DimensionDeMatrizDto> ConfiguracionDeRecaudo =
    [
        new("BranchCode", "01", "Principal"),
        new("CollectionPointCode", "P1", "Taquilla", "01"),
        new("CashBoxCode", "C1", "Caja 1", "P1"),
        new("CashBoxCode", "C2", "Caja 2", "P1"),
        new("MeansCode", "EF", "Efectivo", "P1"),
        new("MiscConceptCode", "REI", "Reintegro"),
    ];

    [Fact]
    public void La_plantilla_sugiere_una_fila_por_caja_naturaleza_y_concepto_sin_cuenta()
    {
        var filas = PlantillaDeLaMatriz.Filas(MatricesDeRecaudoYTesoreria.Recaudo, ConfiguracionDeRecaudo);

        filas.Where(f => f.Role == RolesDeRecaudo.Caja).Select(f => f.Dimensions.CashBoxCode).Should().BeEquivalentTo(["C1", "C2"]);
        filas.Where(f => f.Role == RolesDeRecaudo.PuenteDelModulo).Select(f => f.Dimensions.TargetNature).Should().BeEquivalentTo(["Loan", "Deposit", "Contribution"]);
        filas.Where(f => f.Role == RolesDeRecaudo.ConceptoVario).Select(f => f.Dimensions.MiscConceptCode).Should().BeEquivalentTo(["REI"]);
        filas.Should().NotContain(f => f.Role == RolesDeRecaudo.BancoRecaudo, "el banco sale del vínculo");
        filas.Where(f => f.Role == RolesDeRecaudo.GastoFaltante).Should().OnlyContain(f => f.FactType != "*", "los roles de resultado van por hecho");
        filas.Where(f => !MatricesDeRecaudoYTesoreria.Recaudo.Rol(f.Role)!.DeResultado).Should().OnlyContain(f => f.FactType == "*", "sólo los de resultado (faltante, sobrantes y, desde R1, el GMF) van por hecho");
        filas.Where(f => MatricesDeRecaudoYTesoreria.Recaudo.Rol(f.Role)!.DeResultado).Should().OnlyContain(f => f.FactType != "*");
        PlantillaDeLaMatriz.Tabla(MatricesDeRecaudoYTesoreria.Recaudo, filas).Filas.Should().OnlyContain(f => f.Valores[4] == null, "ninguna fila trae cuenta");
    }

    [Fact]
    public void En_Tesoreria_la_plantilla_va_por_clase_de_orden_y_cuenta_propia()
    {
        var filas = PlantillaDeLaMatriz.Filas(MatricesDeRecaudoYTesoreria.Tesoreria,
        [
            new("OwnBankAccountCode", "BCO1", "Cuenta corriente"),
            new("OrderOrigin", "LendingDisbursement", "LendingDisbursement"),
            new("OrderOrigin", "Receipts", "Receipts"),
            new("OrderKind", "LoanDisbursement", "LoanDisbursement", "LendingDisbursement"),
            new("OrderKind", "PayerCreditBalanceRefund", "PayerCreditBalanceRefund", "Receipts"),
        ]);

        // contabilidad.md §4: la devolución de Recaudo se gira por PuenteDeGiroDelOrigen (origen Receipts), que la contadora mapea a la cuenta de su
        // PuenteDeDevolucion; en Tesorería ningún hecho mueve PuenteDeDevolucion, así que la plantilla no lo sugiere (corrida del 2026-10-26).
        filas.Where(f => f.Role == RolesDeTesoreria.PuenteDeGiroDelOrigen).Select(f => f.Dimensions.OrderOrigin).Should().Contain(["LendingDisbursement", "Receipts"]);
        filas.Where(f => f.Role == RolesDeTesoreria.EfectivoEnTransito).Should().NotBeEmpty();
        // Segunda ronda del 2026-10-27 (D-k): el rol salió del catálogo de Tesorería.
        IngenIA365ERP.Application.Accounting.RecaudoYTesoreria.MatricesDeRecaudoYTesoreria.Tesoreria.Roles.Should().NotContain(r => r.Codigo == "PuenteDeDevolucion");
    }

    [Fact]
    public void Cada_hecho_de_los_dos_modulos_tiene_su_tipo_de_comprobante_sugerido_y_sus_roles_en_la_matriz()
    {
        foreach (var modulo in MatricesDeRecaudoYTesoreria.Todas)
            foreach (var hecho in modulo.Hechos)
            {
                hecho.ComprobanteSugerido.Should().BeOneOf("RR", "RB", "MC", "AR", "EG", "TP", "TB");
                hecho.RolesPosibles.Should().OnlyContain(r => modulo.Rol(r) != null, $"{hecho.Tipo} sólo mueve roles de {modulo.Nombre}");
            }
    }

    // ----------------------------------------- 2026-12-05 (revisión de la 035): el puente de las notas no exige su cuenta para activar Recaudo --

    [Fact]
    public async Task El_puente_de_las_notas_de_ajuste_se_informa_como_opcional_y_no_cuenta_en_la_completitud()
    {
        var db = TestDbContextFactory.Create();
        var reglas = new List<ReceiptsPostingRule>();
        // Cada fila de la plantilla (sin configuración, una por rol) con su regla, menos el puente de las notas.
        var plantilla = PlantillaDeLaMatriz.Filas(MatricesDeRecaudoYTesoreria.Recaudo, []);
        foreach (var fila in plantilla.Where(f => f.Role != RolesDeRecaudo.PuenteDeAjustes))
        {
            var cuenta = Cuenta($"2{reglas.Count:0000000}");
            db.ChartOfAccounts.Add(cuenta);
            var deResultado = MatricesDeRecaudoYTesoreria.Recaudo.Rol(fila.Role)!.DeResultado;
            reglas.Add(Regla<ReceiptsPostingRule>(fila.Role, cuenta, fila.FactType, deResultado: deResultado, dimensiones: r =>
            {
                r.TargetModule = fila.Dimensions.TargetModule;
                r.TargetNature = fila.Dimensions.TargetNature;
            }));
        }
        db.ReceiptsPostingRules.AddRange(reglas);
        await db.SaveChangesAsync();

        var sin = await Completitud(db);

        sin.Percent.Should().Be(100m, "el puente de las notas no cuenta: una cooperativa que no usa notas activa Recaudo sin esa cuenta");
        sin.Complete.Should().Be(sin.Total);
        var opcionales = sin.Rows.Where(r => r.Role == RolesDeRecaudo.PuenteDeAjustes).ToList();
        opcionales.Should().NotBeEmpty().And.OnlyContain(r => r.Status == "Optional" && r.Detail!.Contains("nota de ajuste"));
        sin.Rows.Should().NotContain(r => r.Status == "Missing");

        var puente = Cuenta("28959501");
        db.ChartOfAccounts.Add(puente);
        db.ReceiptsPostingRules.Add(Regla<ReceiptsPostingRule>(RolesDeRecaudo.PuenteDeAjustes, puente));
        await db.SaveChangesAsync();

        var con = await Completitud(db);

        con.Total.Should().Be(sin.Total, "con o sin regla, el rol opcional no cuenta: el total no cambia al ponerle cuenta");
        con.Rows.Where(r => r.Role == RolesDeRecaudo.PuenteDeAjustes).Should().OnlyContain(r => r.Status == "Complete" && r.AccountCode == "28959501");
    }

    [Fact]
    public void Solo_el_puente_de_las_notas_de_ajuste_y_el_iva_de_egresos_varios_son_opcionales()
    {
        // 2026-12-10: el IVA de los egresos varios sólo hace falta en los conceptos con tarifa; se fija desde el concepto.
        MatricesDeRecaudoYTesoreria.RolesOpcionales.Should().BeEquivalentTo([RolesDeRecaudo.PuenteDeAjustes, RolesDeRecaudo.IvaDeEgresoVario]);
        MatricesDeRecaudoYTesoreria.Recaudo.Rol(RolesDeRecaudo.PuenteDeAjustes).Should().NotBeNull();
    }

    private static async Task<CompletitudDeModuloDto> Completitud(TestApplicationDbContext db)
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<GetModulePostingTemplateQuery>(), Arg.Any<CancellationToken>())
            .Returns(ci => new GetModulePostingTemplateQueryHandler().Handle(ci.Arg<GetModulePostingTemplateQuery>(), default));
        var lector = Substitute.For<ILectorDeParametros>();
        lector.LeerAsync(default!, default!, default).ReturnsForAnyArgs(Task.FromResult(Result.Failure<ValorDeParametro>(new Error("Parameters.KeyNotFound", "x"))));
        var reloj = Substitute.For<IDateTimeService>();
        reloj.HoyLocal.Returns(Hoy);
        var r = await new GetModuleCompletenessQueryHandler(sender, new ResolutorDeLaMatriz(db), lector, reloj)
            .Handle(new GetModuleCompletenessQuery(MatricesDeRecaudoYTesoreria.Recaudo.Codigo), default);
        r.IsSuccess.Should().BeTrue();
        return r.Value;
    }
}
