using IngenIA365ERP.Application.AjustesDeCartera;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Lending.Payments;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Enums.Adjustments;

namespace IngenIA365ERP.Application.Tests.AjustesDeCartera;

/// <summary>
/// Feature 035 (T040): las reglas puras de la nota de ajuste: qué operación admite cada clase de línea, de qué lado va (lo que decide el cuadre por persona), la
/// huella que sella la revisión, la plantilla del plano y su guía, y el medio «Ajuste» en el contrato de Cartera.
/// </summary>
public class ContenidoDeLaNotaTests
{
    [Theory]
    [InlineData(AdjustmentLineKind.Loan, new[] { AdjustmentOperation.Pay })]
    [InlineData(AdjustmentLineKind.Account, new[] { AdjustmentOperation.Pay, AdjustmentOperation.Withdraw })]
    [InlineData(AdjustmentLineKind.Invoice, new[] { AdjustmentOperation.Pay })]
    [InlineData(AdjustmentLineKind.MiscConcept, new[] { AdjustmentOperation.Pay })]
    [InlineData(AdjustmentLineKind.CreditBalance, new[] { AdjustmentOperation.Create, AdjustmentOperation.Use })]
    [InlineData(AdjustmentLineKind.Advance, new[] { AdjustmentOperation.Create, AdjustmentOperation.Use })]
    [InlineData(AdjustmentLineKind.LedgerAccount, new[] { AdjustmentOperation.Debit, AdjustmentOperation.Credit })]
    public void Cada_clase_admite_solo_sus_operaciones(AdjustmentLineKind clase, AdjustmentOperation[] admitidas)
    {
        Assert.Equal(admitidas, ContenidoDeLaNota.OperacionesDe(clase));
        foreach (var operacion in Enum.GetValues<AdjustmentOperation>())
            Assert.Equal(admitidas.Contains(operacion), ContenidoDeLaNota.Admite(clase, operacion));
    }

    [Fact]
    public void Toda_clase_tiene_al_menos_una_operacion_y_un_nombre()
    {
        foreach (var clase in Enum.GetValues<AdjustmentLineKind>())
        {
            Assert.NotEmpty(ContenidoDeLaNota.OperacionesDe(clase));
            Assert.NotEqual(clase.ToString(), ContenidoDeLaNota.NombreDeClase(clase));
        }
    }

    [Theory]
    // Abonar, consignar y crear bajan lo que la persona debe o suben lo que se le debe: crédito, como en un comprobante.
    [InlineData(AdjustmentLineKind.Loan, AdjustmentOperation.Pay, ContenidoDeLaNota.Credito)]
    [InlineData(AdjustmentLineKind.Account, AdjustmentOperation.Pay, ContenidoDeLaNota.Credito)]
    [InlineData(AdjustmentLineKind.Invoice, AdjustmentOperation.Pay, ContenidoDeLaNota.Credito)]
    [InlineData(AdjustmentLineKind.MiscConcept, AdjustmentOperation.Pay, ContenidoDeLaNota.Credito)]
    [InlineData(AdjustmentLineKind.CreditBalance, AdjustmentOperation.Create, ContenidoDeLaNota.Credito)]
    [InlineData(AdjustmentLineKind.Advance, AdjustmentOperation.Create, ContenidoDeLaNota.Credito)]
    // Usar un saldo a favor o un anticipo es lo que paga: débito.
    [InlineData(AdjustmentLineKind.CreditBalance, AdjustmentOperation.Use, ContenidoDeLaNota.Debito)]
    [InlineData(AdjustmentLineKind.Advance, AdjustmentOperation.Use, ContenidoDeLaNota.Debito)]
    // 2026-12-10: bajar una cuenta de aportes o de ahorro es lo que paga: débito.
    [InlineData(AdjustmentLineKind.Account, AdjustmentOperation.Withdraw, ContenidoDeLaNota.Debito)]
    // Las cuentas contables van del lado que digan.
    [InlineData(AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Debit, ContenidoDeLaNota.Debito)]
    [InlineData(AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Credit, ContenidoDeLaNota.Credito)]
    public void El_lado_es_el_contable_desde_la_nota(AdjustmentLineKind clase, AdjustmentOperation operacion, string lado) =>
        Assert.Equal(lado, ContenidoDeLaNota.Lado(clase, operacion));

    [Fact]
    public void Un_abono_contra_una_cuenta_contable_cuadra_y_dos_abonos_no()
    {
        // El caso del dueño: una cuenta contable (débito) paga un crédito y una cuenta de aportes (créditos) de la misma persona.
        var lineas = new[]
        {
            Linea(1, AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Debit, 150_000m),
            Linea(2, AdjustmentLineKind.Loan, AdjustmentOperation.Pay, 100_000m),
            Linea(3, AdjustmentLineKind.Account, AdjustmentOperation.Pay, 50_000m),
        };
        Assert.Equal(0m, Diferencia(lineas));

        var sinContrapartida = lineas.Skip(1).ToArray();
        Assert.Equal(-150_000m, Diferencia(sinContrapartida));
    }

    [Fact]
    public void Usar_un_saldo_a_favor_para_abonar_un_credito_cuadra()
    {
        var lineas = new[]
        {
            Linea(1, AdjustmentLineKind.CreditBalance, AdjustmentOperation.Use, 80_000m),
            Linea(2, AdjustmentLineKind.Loan, AdjustmentOperation.Pay, 80_000m),
        };
        Assert.Equal(0m, Diferencia(lineas));
    }

    [Theory]
    [InlineData(AdjustmentLineKind.Loan, true)]
    [InlineData(AdjustmentLineKind.Account, true)]
    [InlineData(AdjustmentLineKind.Invoice, true)]
    [InlineData(AdjustmentLineKind.MiscConcept, true)]
    [InlineData(AdjustmentLineKind.CreditBalance, false)]
    [InlineData(AdjustmentLineKind.Advance, false)]
    [InlineData(AdjustmentLineKind.LedgerAccount, false)]
    public void Solo_los_productos_van_en_el_recibo_y_solo_los_saldos_se_mueven_aparte(AdjustmentLineKind clase, bool enElRecibo)
    {
        var operacion = ContenidoDeLaNota.OperacionesDe(clase)[0];
        Assert.Equal(enElRecibo, ContenidoDeLaNota.VaEnElRecibo(clase, operacion));
        Assert.Equal(clase is AdjustmentLineKind.CreditBalance or AdjustmentLineKind.Advance, ContenidoDeLaNota.MueveSaldo(clase));
        Assert.False(ContenidoDeLaNota.EsBaja(clase, operacion));
    }

    [Fact]
    public void La_cuenta_que_se_baja_no_va_en_el_recibo_y_cuadra_contra_un_abono()
    {
        Assert.False(ContenidoDeLaNota.VaEnElRecibo(AdjustmentLineKind.Account, AdjustmentOperation.Withdraw));
        Assert.True(ContenidoDeLaNota.EsBaja(AdjustmentLineKind.Account, AdjustmentOperation.Withdraw));
        Assert.Equal("Bajar", ContenidoDeLaNota.NombreDeOperacion(AdjustmentLineKind.Account, AdjustmentOperation.Withdraw));
        // Bajar aportes para abonar un crédito de la misma persona: la nota cuadra.
        var lineas = new[]
        {
            Linea(1, AdjustmentLineKind.Account, AdjustmentOperation.Withdraw, 150_000m),
            Linea(2, AdjustmentLineKind.Loan, AdjustmentOperation.Pay, 150_000m),
        };
        Assert.Equal(0m, Diferencia(lineas));
    }

    [Fact]
    public void La_huella_no_cambia_si_nada_cambia()
    {
        var nota = Nota();
        var lineas = new[] { Linea(1, AdjustmentLineKind.Loan, AdjustmentOperation.Pay, 1_000m), Linea(2, AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Debit, 1_000m) };
        var huella = ContenidoDeLaNota.Huella(nota, lineas);

        Assert.Equal(64, huella.Length);
        Assert.Equal(huella, ContenidoDeLaNota.Huella(Nota(), lineas.Reverse()));
    }

    [Fact]
    public void La_huella_cambia_con_el_valor_la_cuenta_la_fecha_y_el_soporte()
    {
        var lineas = new[] { Linea(1, AdjustmentLineKind.Loan, AdjustmentOperation.Pay, 1_000m), Linea(2, AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Debit, 1_000m) };
        var huella = ContenidoDeLaNota.Huella(Nota(), lineas);

        var otroValor = new[] { Linea(1, AdjustmentLineKind.Loan, AdjustmentOperation.Pay, 1_001m), lineas[1] };
        Assert.NotEqual(huella, ContenidoDeLaNota.Huella(Nota(), otroValor));

        var otraCuenta = new[] { lineas[0], Linea(2, AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Debit, 1_000m, cuenta: 8) };
        Assert.NotEqual(huella, ContenidoDeLaNota.Huella(Nota(), otraCuenta));

        var otraFecha = Nota();
        otraFecha.ValueDate = otraFecha.ValueDate.AddDays(-1);
        Assert.NotEqual(huella, ContenidoDeLaNota.Huella(otraFecha, lineas));

        var conSoporte = Nota();
        conSoporte.SupportAttachmentPublicId = Guid.NewGuid();
        Assert.NotEqual(huella, ContenidoDeLaNota.Huella(conSoporte, lineas));
    }

    [Fact]
    public void La_huella_no_ve_las_lineas_de_baja()
    {
        var vivas = new[] { Linea(1, AdjustmentLineKind.Loan, AdjustmentOperation.Pay, 1_000m), Linea(2, AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Debit, 1_000m) };
        var deBaja = Linea(3, AdjustmentLineKind.Account, AdjustmentOperation.Pay, 500m);
        deBaja.IsDeleted = true;

        Assert.Equal(ContenidoDeLaNota.Huella(Nota(), vivas), ContenidoDeLaNota.Huella(Nota(), vivas.Append(deBaja)));
    }

    [Fact]
    public void La_clave_del_recibo_es_una_por_nota_y_persona()
    {
        var nota = Guid.NewGuid();
        var persona = Guid.NewGuid();
        Assert.Equal($"AJU:{nota:N}:{persona:N}", AplicacionDeNotaDeAjuste.ClaveDelRecibo(nota, persona));
        Assert.NotEqual(AplicacionDeNotaDeAjuste.ClaveDelRecibo(nota, persona), AplicacionDeNotaDeAjuste.ClaveDelRecibo(nota, Guid.NewGuid()));
    }

    // ------------------------------------------------------------------------------------------------------------------------- el plano --

    [Fact]
    public void Las_operaciones_del_plano_son_las_que_admite_alguna_clase()
    {
        foreach (var (rotulo, operacion) in PlantillaDeNotasDeAjuste.Operaciones)
            Assert.True(Enum.GetValues<AdjustmentLineKind>().Any(c => ContenidoDeLaNota.Admite(c, operacion)), $"«{rotulo}» no lo admite ninguna clase.");
        foreach (var clase in Enum.GetValues<AdjustmentLineKind>())
        {
            Assert.Contains(clase, PlantillaDeNotasDeAjuste.Clases.Values);
            Assert.All(ContenidoDeLaNota.OperacionesDe(clase), o => Assert.Contains(o, PlantillaDeNotasDeAjuste.Operaciones.Values));
        }
    }

    [Fact]
    public void Las_modalidades_del_plano_existen_en_el_contrato()
    {
        Assert.All(PlantillaDeNotasDeAjuste.ModalidadesDeCredito.Values, m => Assert.True(Enum.IsDefined(m)));
        Assert.All(PlantillaDeNotasDeAjuste.ModalidadesDeCuenta.Values, m => Assert.True(Enum.IsDefined(m)));
        Assert.Equal(ModalidadDePago.FreeAmount, PlantillaDeNotasDeAjuste.ModalidadesDeCredito["ValorLibre"]);
    }

    [Fact]
    public void La_guia_dice_los_pasos_y_cada_columna_de_la_plantilla()
    {
        var guia = PlantillaDeNotasDeAjuste.Guia;
        var columnas = PlantillaDeNotasDeAjuste.Definicion.Hojas.SelectMany(h => h.Columnas).ToList();

        Assert.Equal(PlantillaDeNotasDeAjuste.Clave, guia.Key);
        Assert.NotEmpty(guia.Steps);
        Assert.Equal(columnas.Select(c => c.Nombre), guia.Columns.Select(c => c.Name));
        Assert.All(guia.Columns.Where(c => c.Rules.Length > 0), c =>
        {
            Assert.True(char.IsUpper(c.Rules[0]), $"La regla de «{c.Name}» empieza en minúscula.");
            Assert.EndsWith(".", c.Rules, StringComparison.Ordinal);
        });
        Assert.All(guia.Columns, c => Assert.False(string.IsNullOrWhiteSpace(c.Type)));
    }

    [Theory]
    [InlineData("número del crédito", "Número del crédito.")]
    [InlineData("Ya termina.", "Ya termina.")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void La_regla_de_la_guia_es_una_frase(string? regla, string esperada) =>
        Assert.Equal(esperada, GuiaDePlantilla.Reglas(new ColumnaDePlantilla("x", TipoDeValor.Texto, Reglas: regla)));

    // ------------------------------------------------------------------------------------------------- el medio «Ajuste» en el contrato --

    [Fact]
    public void Recaudo_trae_el_medio_de_la_nota_y_nadie_mas()
    {
        Assert.True(ClasesDeMedioDeRecaudo.Admite(ClaseDeRecaudador.Receipts, ClaseDeMedioDeRecaudo.Adjustment));
        Assert.False(ClasesDeMedioDeRecaudo.Admite(ClaseDeRecaudador.Payroll, ClaseDeMedioDeRecaudo.Adjustment));
        Assert.False(ClasesDeMedioDeRecaudo.Admite(ClaseDeRecaudador.Treasury, ClaseDeMedioDeRecaudo.Adjustment));
        Assert.False(ClasesDeMedioDeRecaudo.Admite(ClaseDeRecaudador.OwnLoanPayoff, ClaseDeMedioDeRecaudo.Adjustment));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{\"*\": 3}")]
    [InlineData("{\"Cash\": 2}")]
    public void El_pago_de_una_nota_queda_en_firme_el_mismo_dia(string? parametro) =>
        Assert.Equal(0, FirmezaDelPago.Dias(parametro, ClaseDeMedioDeRecaudo.Adjustment));

    // 2026-12-18: cruces entre personas. El puente de cada persona salda lo que dejan sus recibos, bajas y saldos, no el neto de sus cuentas contables.

    [Fact]
    public void Si_la_persona_cuadra_sola_su_puente_es_el_contrario_de_sus_cuentas_contables()
    {
        // Caja 500 al débito y abono de 500 al crédito: el recibo debita el puente 500 y el comprobante lo acredita 500, como antes.
        var lineas = new[]
        {
            Linea(1, AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Debit, 500m),
            Linea(2, AdjustmentLineKind.Loan, AdjustmentOperation.Pay, 500m),
        };
        var contables = lineas.Where(l => l.Kind == AdjustmentLineKind.LedgerAccount).Sum(l => ContenidoDeLaNota.EsDebito(l) ? l.Amount : -l.Amount);
        Assert.Equal(-contables, ContenidoDeLaNota.NetoDelPuente(lineas));
        Assert.Equal(-500m, ContenidoDeLaNota.NetoDelPuente(lineas));
    }

    [Fact]
    public void Con_cruces_el_puente_de_cada_persona_queda_en_cero_y_el_comprobante_cuadra()
    {
        // El caso de la nota: A recibe 500 en caja y abona 425 a su crédito; B lleva 75 a cobros jurídicos.
        var lineas = new[]
        {
            Linea(1, AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Debit, 500m, persona: 1),
            Linea(2, AdjustmentLineKind.Loan, AdjustmentOperation.Pay, 425m, persona: 1),
            Linea(3, AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Credit, 75m, persona: 2, cuenta: 8),
        };
        Assert.Equal(0m, Diferencia(lineas));
        Assert.NotEqual(0m, Diferencia(lineas.Where(l => l.PersonId == 1)));

        var puentes = lineas.GroupBy(l => l.PersonId).ToDictionary(g => g.Key, ContenidoDeLaNota.NetoDelPuente);
        // A: el recibo debita el puente 425; el comprobante lo acredita 425 (neto con signo de débito −425). B no deja nada en el puente.
        Assert.Equal(-425m, puentes[1]);
        Assert.Equal(0m, puentes[2]);

        // El comprobante de la nota: las cuentas contables más el puente de cada persona cuadran.
        var contables = lineas.Where(l => l.Kind == AdjustmentLineKind.LedgerAccount).Sum(l => ContenidoDeLaNota.EsDebito(l) ? l.Amount : -l.Amount);
        Assert.Equal(0m, contables + puentes.Values.Sum());
    }

    [Fact]
    public void Una_nota_que_pasa_valor_sin_cuentas_contables_lleva_comprobante_propio()
    {
        // A usa su saldo a favor y B abona su crédito: sin cuentas contables, pero el puente de cada uno no queda en cero sin el comprobante.
        var cruce = new[]
        {
            Linea(1, AdjustmentLineKind.CreditBalance, AdjustmentOperation.Use, 300m, persona: 1),
            Linea(2, AdjustmentLineKind.Loan, AdjustmentOperation.Pay, 300m, persona: 2),
        };
        Assert.True(ContenidoDeLaNota.LlevaComprobantePropio(cruce));

        // La misma operación de una sola persona se salda sola, como siempre.
        var sola = new[]
        {
            Linea(1, AdjustmentLineKind.CreditBalance, AdjustmentOperation.Use, 300m),
            Linea(2, AdjustmentLineKind.Loan, AdjustmentOperation.Pay, 300m),
        };
        Assert.False(ContenidoDeLaNota.LlevaComprobantePropio(sola));
        Assert.True(ContenidoDeLaNota.LlevaComprobantePropio([Linea(1, AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Debit, 1m)]));
    }

    // --------------------------------------------------------------------------------------------------------------------- auxiliares --

    private static AdjustmentNote Nota() => new()
    {
        Number = "AJ-000001",
        ValueDate = new DateOnly(2026, 12, 4),
        BranchId = 1,
        ReasonId = 2,
        Description = "Cruce de aportes",
    };

    private static AdjustmentNoteLine Linea(int ordinal, AdjustmentLineKind clase, AdjustmentOperation operacion, decimal valor, int persona = 10, int? cuenta = null) =>
        new()
        {
            Ordinal = ordinal,
            PersonId = persona,
            Kind = clase,
            Operation = operacion,
            Amount = valor,
            AccountId = clase == AdjustmentLineKind.LedgerAccount ? cuenta ?? 7 : null,
        };

    /// <summary>Débitos menos créditos de las líneas, como el cuadre de la revisión (cero = cuadra).</summary>
    private static decimal Diferencia(IEnumerable<AdjustmentNoteLine> lineas) =>
        lineas.Sum(l => ContenidoDeLaNota.EsDebito(l) ? l.Amount : -l.Amount);
}
