using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.AjustesDeCartera;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Adjustments;

namespace IngenIA365ERP.Application.Tests.AjustesDeCartera;

/// <summary>
/// Feature 035, entrega E (TE05): los avisos de «Revisar» sobre lo que deja la nota —créditos que sobran o no se cancelan, cuentas con cuotas que no alcanzan,
/// cuentas contables que se voltean— y el tipo del documento cruce en la huella y en el comprobante. Todos son avisos: ninguno bloquea.
/// </summary>
public class SaldosQueDejaLaNotaTests
{
    private static readonly DateOnly Fecha = new(2026, 12, 9);
    private static readonly Guid Credito = Guid.NewGuid();
    private static readonly Guid Cuenta = Guid.NewGuid();

    // ---------------------------------------------------------------------------------------------------------------- créditos --

    [Fact]
    public void Abonar_mas_de_lo_que_cancela_el_credito_avisa_lo_que_sobra()
    {
        var avisos = SaldosQueDejaLaNota.DeLosCreditos([Abono(1, 70_000m), Abono(2, 50_000m)], Cancelacion(100_000m), Fecha);

        var aviso = Assert.Single(avisos);
        Assert.False(aviso.Blocking);
        Assert.Equal(1, aviso.Line);
        Assert.Equal(SaldosQueDejaLaNota.Codigo, aviso.Code);
        Assert.Contains("sobran", aviso.Message);
    }

    [Fact]
    public void Cancelacion_con_un_valor_distinto_avisa_que_ajuste_el_valor()
    {
        var aviso = Assert.Single(SaldosQueDejaLaNota.DeLosCreditos([Abono(1, 90_000m, ModalidadDePago.FullPayoff)], Cancelacion(100_000m), Fecha));
        Assert.Equal("amount", aviso.Field);
        Assert.Contains("ajuste el valor", aviso.Message);
    }

    [Fact]
    public void Abonar_justo_la_cancelacion_sin_esa_modalidad_la_sugiere()
    {
        var aviso = Assert.Single(SaldosQueDejaLaNota.DeLosCreditos([Abono(1, 100_000m)], Cancelacion(100_000m), Fecha));
        Assert.Equal("loanModality", aviso.Field);
    }

    [Theory]
    [InlineData(40_000, null)]
    [InlineData(100_000, ModalidadDePago.FullPayoff)]
    public void Un_abono_que_cabe_o_la_cancelacion_exacta_no_avisan(int valor, ModalidadDePago? modalidad) =>
        Assert.Empty(SaldosQueDejaLaNota.DeLosCreditos([Abono(1, valor, modalidad)], Cancelacion(100_000m), Fecha));

    // ----------------------------------------------------------------------------------------------------------------- cuentas --

    [Fact]
    public void Consignar_por_cuotas_mas_de_lo_pendiente_avisa()
    {
        var aviso = Assert.Single(SaldosQueDejaLaNota.DeLasCuentas([Consignacion(1, 60_000m, cuotas: true)], Pendiente(35_000m)));
        Assert.Equal("accountModality", aviso.Field);
        Assert.False(aviso.Blocking);
    }

    [Fact]
    public void Por_cuotas_sin_cuotas_exigibles_sugiere_libre()
    {
        var aviso = Assert.Single(SaldosQueDejaLaNota.DeLasCuentas([Consignacion(1, 10_000m, cuotas: true)], Pendiente(0m)));
        Assert.Contains("«Libre»", aviso.Message);
    }

    [Fact]
    public void Consignar_libre_o_dentro_de_las_cuotas_no_avisa()
    {
        Assert.Empty(SaldosQueDejaLaNota.DeLasCuentas([Consignacion(1, 60_000m, cuotas: false)], Pendiente(35_000m)));
        Assert.Empty(SaldosQueDejaLaNota.DeLasCuentas([Consignacion(1, 35_000m, cuotas: true)], Pendiente(35_000m)));
    }

    // ------------------------------------------------------------------------------------------------------- cuentas contables --

    [Fact]
    public void La_cuenta_que_exige_cruce_se_mira_por_documento_y_la_que_exige_tercero_por_tercero()
    {
        var cuentas = new Dictionary<int, ChartOfAccount>
        {
            [7] = CuentaContable(7, "24959501", AccountNature.Credit, tercero: true, cruce: true),
            [8] = CuentaContable(8, "11050501", AccountNature.Debit, tercero: false, cruce: false),
            [9] = CuentaContable(9, "13050501", AccountNature.Debit, tercero: true, cruce: false),
        };
        var movimientos = SaldosQueDejaLaNota.Agrupar(
        [
            Contable(1, 7, AdjustmentOperation.Debit, 30_000m, cruce: "123", tipo: "FV"),
            Contable(2, 7, AdjustmentOperation.Debit, 20_000m, cruce: "123", tipo: "FV"),
            Contable(3, 8, AdjustmentOperation.Credit, 50_000m),
            Contable(4, 9, AdjustmentOperation.Debit, 10_000m, tercero: 99),
        ], cuentas, "OT");

        Assert.Collection(movimientos,
            m =>
            {
                Assert.Equal(NivelDeSaldoContable.DocumentoCruce, m.Nivel);
                Assert.Equal(("FV", "123"), (m.TipoDeCruce, m.NumeroDeCruce));
                Assert.Equal(10, m.TerceroId);
                Assert.Equal(-50_000m, m.Efecto); // un débito baja una cuenta de naturaleza crédito
            },
            m =>
            {
                Assert.Equal(NivelDeSaldoContable.Cuenta, m.Nivel);
                Assert.Null(m.TerceroId);
                Assert.Equal(-50_000m, m.Efecto);
            },
            m =>
            {
                Assert.Equal(NivelDeSaldoContable.Tercero, m.Nivel);
                Assert.Equal(99, m.TerceroId);
                Assert.Equal(10_000m, m.Efecto);
            });
    }

    [Fact]
    public void Sin_tipo_el_cruce_es_OT()
    {
        var cuentas = new Dictionary<int, ChartOfAccount> { [7] = CuentaContable(7, "24959501", AccountNature.Credit, tercero: true, cruce: true) };
        var m = Assert.Single(SaldosQueDejaLaNota.Agrupar([Contable(1, 7, AdjustmentOperation.Debit, 5_000m, cruce: "77")], cuentas, "OT"));
        Assert.Equal("OT", m.TipoDeCruce);
    }

    [Fact]
    public void Avisa_cuando_la_nota_voltea_el_saldo_y_no_cuando_lo_mejora()
    {
        var baja = Movimiento(-50_000m);
        Assert.NotNull(SaldosQueDejaLaNota.Sobregiro(baja, 30_000m, "Persona", Fecha));
        Assert.Null(SaldosQueDejaLaNota.Sobregiro(baja, 50_000m, "Persona", Fecha));

        // Ya estaba volteada y la nota la acerca a cero: no es culpa de la nota.
        Assert.Null(SaldosQueDejaLaNota.Sobregiro(Movimiento(20_000m), -40_000m, "Persona", Fecha));
    }

    [Fact]
    public void El_saldo_del_nivel_sale_de_lo_que_responde_Contabilidad()
    {
        var saldos = new SaldosDeLaLineaDto("24959501", "Cuenta", "Credit", Fecha, 1_000m, 200m, 50m, null);
        Assert.Equal(1_000m, SaldosQueDejaLaNota.SaldoDelNivel(NivelDeSaldoContable.Cuenta, saldos));
        Assert.Equal(200m, SaldosQueDejaLaNota.SaldoDelNivel(NivelDeSaldoContable.Tercero, saldos));
        Assert.Equal(50m, SaldosQueDejaLaNota.SaldoDelNivel(NivelDeSaldoContable.DocumentoCruce, saldos));
    }

    // ----------------------------------------------------------------------------------------------------- el tipo de cruce --

    [Fact]
    public void El_tipo_de_cruce_es_el_de_la_linea_o_OT_y_nada_sin_numero()
    {
        Assert.Equal("FV", ContenidoDeLaNota.TipoDeCruce(Contable(1, 7, AdjustmentOperation.Debit, 1m, cruce: "1", tipo: "FV"), "OT"));
        Assert.Equal("OT", ContenidoDeLaNota.TipoDeCruce(Contable(1, 7, AdjustmentOperation.Debit, 1m, cruce: "1"), "OT"));
        Assert.Null(ContenidoDeLaNota.TipoDeCruce(Contable(1, 7, AdjustmentOperation.Debit, 1m, tipo: "FV"), "OT"));
    }

    [Fact]
    public void La_huella_ve_el_tipo_de_cruce_y_una_linea_sin_tipo_sella_como_antes()
    {
        var nota = new AdjustmentNote { Number = "AJ-000001", ValueDate = Fecha, BranchId = 1, Description = "Cruce" };
        var sinTipo = Contable(1, 7, AdjustmentOperation.Debit, 1_000m, cruce: "123");
        var conTipo = Contable(1, 7, AdjustmentOperation.Debit, 1_000m, cruce: "123", tipo: "FV");

        Assert.NotEqual(ContenidoDeLaNota.Huella(nota, [sinTipo]), ContenidoDeLaNota.Huella(nota, [conTipo]));
        // La misma línea sin tipo da siempre la misma huella: las notas revisadas antes de la entrega E no cambian.
        Assert.Equal(ContenidoDeLaNota.Huella(nota, [sinTipo]), ContenidoDeLaNota.Huella(nota, [Contable(1, 7, AdjustmentOperation.Debit, 1_000m, cruce: "123")]));
    }

    // -------------------------------------------------------------------------------------------------------------- auxiliares --

    private static IReadOnlyDictionary<Guid, (string Numero, decimal Cancelacion)> Cancelacion(decimal valor) =>
        new Dictionary<Guid, (string, decimal)> { [Credito] = ("CR-1", valor) };

    private static IReadOnlyDictionary<Guid, (string Numero, decimal Pendiente)> Pendiente(decimal valor) =>
        new Dictionary<Guid, (string, decimal)> { [Cuenta] = ("AP-1", valor) };

    private static AdjustmentNoteLine Abono(int ordinal, decimal valor, ModalidadDePago? modalidad = null) => new()
    {
        Ordinal = ordinal, PersonId = 10, Kind = AdjustmentLineKind.Loan, Operation = AdjustmentOperation.Pay, Amount = valor, ProductPublicId = Credito,
        LoanModality = modalidad is null ? null : (int)modalidad,
    };

    private static AdjustmentNoteLine Consignacion(int ordinal, decimal valor, bool cuotas) => new()
    {
        Ordinal = ordinal, PersonId = 10, Kind = AdjustmentLineKind.Account, Operation = AdjustmentOperation.Pay, Amount = valor, ProductPublicId = Cuenta,
        AccountModality = cuotas ? (int)ModalidadDeConsignacion.Installments : (int)ModalidadDeConsignacion.Free,
    };

    private static AdjustmentNoteLine Contable(int ordinal, int cuenta, AdjustmentOperation operacion, decimal valor, string? cruce = null, string? tipo = null,
        int? tercero = null) => new()
    {
        Ordinal = ordinal, PersonId = 10, Kind = AdjustmentLineKind.LedgerAccount, Operation = operacion, Amount = valor, AccountId = cuenta,
        CrossDocument = cruce, CrossDocumentType = tipo, ThirdPartyPersonId = tercero,
    };

    private static ChartOfAccount CuentaContable(int id, string codigo, AccountNature naturaleza, bool tercero, bool cruce) => new()
    {
        Id = id, Code = codigo, Name = $"Cuenta {codigo}", Nature = naturaleza, RequiresThirdParty = tercero, RequiresCrossDocument = cruce, IsMovement = true,
    };

    private static MovimientoContableDeLaNota Movimiento(decimal efecto) =>
        new(1, 7, Guid.NewGuid(), "24959501", AccountNature.Credit, NivelDeSaldoContable.Tercero, 10, null, null, efecto);
}
