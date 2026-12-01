using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Lending.Deposits.Accounts;
using IngenIA365ERP.Application.Tests.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Parameters;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Tests.Lending.Deposits.Contributions;

/// <summary>
/// 2026-11-24 (pedido del dueño): la cuota propia de una cuenta de aportes. Con <c>Aportes.OrigenDeLaCuota = DeLaLinea</c> (de fábrica) rige la de la línea
/// y sólo se elige el canal; con <c>DeLaCuenta</c> se digitan cuota, periodicidad, fecha del primer pago y canal, el generador las usa y se corrigen con
/// motivo hacia adelante. El canal decide quién descuenta: la nómina sólo ve las cuentas sin canal o con canal «nómina».
/// </summary>
public sealed class CuotaPropiaDeAportesTests : IDisposable
{
    private readonly AportesDePrueba _a = new();

    public void Dispose() => _a.Dispose();

    private async Task CuotaDeLaCuentaAsync()
    {
        _a.Db.ParameterVersions.Add(new ParameterVersion
        {
            Module = ParametrosDeCartera.Modulo, Key = ParametrosDeCartera.AportesOrigenDeLaCuota, Value = ParametrosDeCartera.CuotaDeLaCuenta,
            ValidFrom = CuentasDePrueba.Hoy.AddDays(-1), Reason = "prueba",
        });
        await _a.Db.SaveChangesAsync();
    }

    private static ContributionAccountInstallmentInput Propia(decimal cuota = 80_000m, DateOnly? primerPago = null,
        RepaymentChannel canal = RepaymentChannel.Cashier) =>
        new(cuota, RepaymentPeriodicity.Monthly, primerPago ?? new DateOnly(2026, 12, 20), canal);

    [Fact]
    public async Task De_fabrica_rige_la_cuota_de_la_linea_y_solo_se_elige_el_canal()
    {
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());

        (await _a.C.AbrirAsync(_a.C.Apertura(linea, _a.C.Ana) with { ContributionInstallment = Propia() })).Error.Code
            .Should().Be(CuotaPropiaDeAportes.CodigoCuotaDeLaLinea);
        var cuenta = await _a.C.AbiertaAsync(_a.C.Apertura(linea, _a.C.Ana) with
        {
            ContributionInstallment = new ContributionAccountInstallmentInput(PaymentChannel: RepaymentChannel.OwnPayroll),
        });

        cuenta.ContributionInstallment.Should().Be(new ContributionAccountInstallmentDto(false, null, null, null, RepaymentChannel.OwnPayroll)
        {
            CurrentAmount = 50_000m, CurrentPeriodicity = RepaymentPeriodicity.Monthly,
        }, "2026-12-01: también la cuota y la periodicidad que rigen, las de la línea");
        await _a.GenerarAsync(cuenta, new DateOnly(2026, 12, 10));
        (await _a.Db.AccountInstallments.AsNoTracking().SingleAsync()).Amount.Should().Be(50_000m, "la de la línea");
    }

    [Fact]
    public async Task Con_la_cuota_de_la_cuenta_se_piden_cuota_fecha_y_canal_y_el_generador_los_usa()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());

        var sinNada = await _a.C.AbrirAsync(_a.C.Apertura(linea, _a.C.Ana));
        sinNada.Error.Code.Should().Be(CuotaPropiaDeAportes.CodigoCuotaRequerida);
        (await _a.C.AbrirAsync(_a.C.Apertura(linea, _a.C.Ana) with { ContributionInstallment = Propia(primerPago: new DateOnly(2026, 11, 30)) }))
            .Error.Code.Should().Be(CuotaPropiaDeAportes.CodigoCuotaInvalida, "el primer descuento no va antes de hoy");
        (await _a.C.AbrirAsync(_a.C.Apertura(linea, _a.C.Ana) with { ContributionInstallment = Propia() with { PaymentChannel = RepaymentChannel.DirectDebit } }))
            .Error.Code.Should().Be(CuotaPropiaDeAportes.CodigoCanalNoAdmitido);

        var cuenta = await _a.C.AbiertaAsync(_a.C.Apertura(linea, _a.C.Ana) with { ContributionInstallment = Propia(83_333m) });
        cuenta.ContributionInstallment.Should().Be(new ContributionAccountInstallmentDto(true, 83_333m, RepaymentPeriodicity.Monthly,
            new DateOnly(2026, 12, 20), RepaymentChannel.Cashier) { CurrentAmount = 83_333m, CurrentPeriodicity = RepaymentPeriodicity.Monthly });

        await _a.GenerarAsync(cuenta, new DateOnly(2027, 1, 10));
        var cuotas = await _a.Db.AccountInstallments.AsNoTracking().OrderBy(c => c.DueDate).ToListAsync();
        cuotas.Select(c => (c.DueDate, c.Amount)).Should().Equal(
            (new DateOnly(2026, 12, 20), 83_333m),
            (new DateOnly(2027, 1, 20), 83_333m));
    }

    [Fact]
    public async Task La_primera_cuota_espera_la_fecha_del_primer_pago()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var cuenta = await _a.C.AbiertaAsync(_a.C.Apertura(linea, _a.C.Ana) with { ContributionInstallment = Propia(primerPago: new DateOnly(2027, 2, 15)) });

        await _a.GenerarAsync(cuenta, new DateOnly(2027, 1, 31));
        (await _a.Db.AccountInstallments.CountAsync()).Should().Be(0, "diciembre y enero son anteriores al primer pago");

        await _a.GenerarAsync(cuenta, new DateOnly(2027, 2, 1));
        (await _a.Db.AccountInstallments.AsNoTracking().SingleAsync()).DueDate.Should().Be(new DateOnly(2027, 2, 15));
    }

    [Fact]
    public async Task La_nomina_no_descuenta_la_cuenta_que_se_paga_por_caja()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var porCaja = await _a.C.AbiertaAsync(_a.C.Apertura(linea, _a.C.Ana) with { ContributionInstallment = Propia(10_000m) });
        var porNomina = await _a.C.AbiertaAsync(_a.C.Apertura(linea, _a.C.Ana) with { ContributionInstallment = Propia(20_000m, canal: RepaymentChannel.OwnPayroll) });
        await _a.GenerarAsync(porCaja, new DateOnly(2026, 12, 21));
        await _a.GenerarAsync(porNomina, new DateOnly(2026, 12, 21));

        var nomina = await _a.Contrato().ListarExigiblesAsync(
            new SolicitudDeExigibles(Recaudador.Nomina, [_a.C.Ana.PublicId], new DateOnly(2026, 12, 21)), default);
        nomina.Value!.Installments.Select(i => i.AccountPublicId).Should().Equal(porNomina.PublicId);

        (await _a.ExigiblesAsync(_a.C.Ana, new DateOnly(2026, 12, 21))).Select(i => i.AccountPublicId)
            .Should().BeEquivalentTo([porCaja.PublicId, porNomina.PublicId], "la caja recibe las dos");
    }

    [Fact]
    public async Task La_cuota_se_corrige_con_motivo_y_rige_para_las_que_faltan()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var cuenta = await _a.C.AbiertaAsync(_a.C.Apertura(linea, _a.C.Ana) with { ContributionInstallment = Propia() });
        await _a.GenerarAsync(cuenta, new DateOnly(2026, 12, 21));

        var handler = new SetContributionInstallmentCommandHandler(_a.Db, _a.G.Alcance, _a.G.Auditoria, _a.C.Parametros(), _a.G.Reloj);
        var r = await handler.Handle(new SetContributionInstallmentCommand(cuenta.PublicId, Propia(95_000m, canal: RepaymentChannel.PaymasterDeduction),
            "El asociado cambió de vehículo"), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.ContributionInstallment!.Amount.Should().Be(95_000m);
        _a.Db.ChangeTracker.Clear();

        await _a.GenerarAsync(cuenta, new DateOnly(2027, 1, 21));
        var cuotas = await _a.Db.AccountInstallments.AsNoTracking().OrderBy(c => c.DueDate).ToListAsync();
        cuotas.Select(c => c.Amount).Should().Equal(80_000m, 95_000m);
    }

    [Fact]
    public async Task Con_cuota_cero_la_cuenta_no_cobra_y_al_corregirla_cobra_solo_hacia_adelante()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var cuenta = await _a.C.AbiertaAsync(_a.C.Apertura(linea, _a.C.Ana) with { ContributionInstallment = Propia(0m) });

        await _a.GenerarAsync(cuenta, new DateOnly(2027, 1, 21));
        (await _a.Db.AccountInstallments.CountAsync()).Should().Be(0, "cuota 0: diciembre y enero no generan cuota");

        var handler = new SetContributionInstallmentCommandHandler(_a.Db, _a.G.Alcance, _a.G.Auditoria, _a.C.Parametros(), _a.G.Reloj);
        var r = await handler.Handle(new SetContributionInstallmentCommand(cuenta.PublicId, Propia(40_000m), "Empieza a aportar por esta cuenta"), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        _a.Db.ChangeTracker.Clear();

        await _a.GenerarAsync(cuenta, new DateOnly(2027, 2, 21));
        var cuota = await _a.Db.AccountInstallments.AsNoTracking().SingleAsync();
        (cuota.Amount, cuota.DueDate).Should().Be((40_000m, new DateOnly(2027, 2, 20)), "no se cobra hacia atrás lo que valía 0");
    }

    [Fact]
    public void Validar_pide_lo_que_falta_y_no_admite_el_debito_automatico()
    {
        var hoy = CuentasDePrueba.Hoy;
        CuotaPropiaDeAportes.Validar(null, deLaCuenta: false, hoy).IsSuccess.Should().BeTrue();
        CuotaPropiaDeAportes.Validar(new ContributionAccountInstallmentInput(PaymentChannel: RepaymentChannel.Cashier), false, hoy).IsSuccess.Should().BeTrue();
        CuotaPropiaDeAportes.Validar(new ContributionAccountInstallmentInput(PaymentChannel: RepaymentChannel.DirectDebit), false, hoy).Error.Code
            .Should().Be(CuotaPropiaDeAportes.CodigoCanalNoAdmitido);
        CuotaPropiaDeAportes.Validar(new ContributionAccountInstallmentInput(Amount: -1m, Periodicity: RepaymentPeriodicity.Monthly, FirstDueDate: hoy,
            PaymentChannel: RepaymentChannel.Cashier), true, hoy).Error.Code.Should().Be(CuotaPropiaDeAportes.CodigoCuotaInvalida);
        CuotaPropiaDeAportes.Validar(new ContributionAccountInstallmentInput(Amount: 0m, Periodicity: RepaymentPeriodicity.Monthly, FirstDueDate: hoy,
            PaymentChannel: RepaymentChannel.Cashier), true, hoy).IsSuccess.Should().BeTrue("0 = la cuenta no cobra cuota");
        CuotaPropiaDeAportes.Validar(new ContributionAccountInstallmentInput(10m, RepaymentPeriodicity.SinglePayment, hoy, RepaymentChannel.Cashier), true, hoy)
            .Error.Code.Should().Be(CuotaPropiaDeAportes.CodigoCuotaInvalida);
        CuotaPropiaDeAportes.Validar(new ContributionAccountInstallmentInput(Amount: 10m), true, hoy).Error.Message
            .Should().Contain("la fecha del primer descuento").And.Contain("el canal de pago").And.NotContain("periodicidad",
                "2026-12-01: sin periodicidad rige la de la línea");
        CuotaPropiaDeAportes.Validar(new ContributionAccountInstallmentInput(Amount: 10m, FirstDueDate: hoy, PaymentChannel: RepaymentChannel.Cashier), true, hoy)
            .IsSuccess.Should().BeTrue();
    }

    // ------------------------------------------------------------------------------------------------- 2026-12-01 --

    [Fact]
    public async Task Con_la_cuota_de_la_linea_se_pide_la_fecha_del_primer_descuento_y_cada_cuota_vence_ese_dia()
    {
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var cuenta = await _a.C.AbiertaAsync(_a.C.Apertura(linea, _a.C.Ana) with
        {
            ContributionInstallment = new ContributionAccountInstallmentInput(FirstDueDate: new DateOnly(2026, 12, 15), PaymentChannel: RepaymentChannel.Cashier),
        });

        cuenta.ContributionInstallment.Should().Be(new ContributionAccountInstallmentDto(false, null, null, new DateOnly(2026, 12, 15), RepaymentChannel.Cashier)
        {
            CurrentAmount = 50_000m, CurrentPeriodicity = RepaymentPeriodicity.Monthly,
        });
        await _a.GenerarAsync(cuenta, new DateOnly(2027, 1, 20));
        var cuotas = await _a.Db.AccountInstallments.AsNoTracking().OrderBy(c => c.DueDate).ToListAsync();
        cuotas.Select(c => (c.DueDate, c.Amount)).Should().Equal(
            (new DateOnly(2026, 12, 15), 50_000m),
            (new DateOnly(2027, 1, 15), 50_000m));
    }

    [Fact]
    public async Task La_fecha_del_primer_descuento_no_puede_ser_anterior_a_hoy_y_la_periodicidad_es_de_la_linea()
    {
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());

        var ayer = await _a.C.AbrirAsync(_a.C.Apertura(linea, _a.C.Ana) with
        {
            ContributionInstallment = new ContributionAccountInstallmentInput(FirstDueDate: CuentasDePrueba.Hoy.AddDays(-1)),
        });
        ayer.Error.Code.Should().Be(CuotaPropiaDeAportes.CodigoCuotaInvalida);
        ayer.Error.Message.Should().Contain("anterior a hoy");
        (await _a.C.AbrirAsync(_a.C.Apertura(linea, _a.C.Ana) with
        {
            ContributionInstallment = new ContributionAccountInstallmentInput(Periodicity: RepaymentPeriodicity.Biweekly, FirstDueDate: CuentasDePrueba.Hoy.AddDays(10)),
        })).Error.Code.Should().Be(CuotaPropiaDeAportes.CodigoCuotaDeLaLinea, "con la cuota de la línea la periodicidad no se digita");
        (await _a.C.AbrirAsync(_a.C.Apertura(linea, _a.C.Ana) with
        {
            ContributionInstallment = new ContributionAccountInstallmentInput(FirstDueDate: CuentasDePrueba.Hoy),
        })).IsSuccess.Should().BeTrue("hoy sí");
    }

    [Fact]
    public async Task Con_la_cuota_de_la_cuenta_sin_periodicidad_rige_la_de_la_linea()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var cuenta = await _a.C.AbiertaAsync(_a.C.Apertura(linea, _a.C.Ana) with
        {
            ContributionInstallment = new ContributionAccountInstallmentInput(70_000m, null, new DateOnly(2026, 12, 20), RepaymentChannel.Cashier),
        });

        cuenta.ContributionInstallment!.Periodicity.Should().BeNull();
        cuenta.ContributionInstallment.CurrentPeriodicity.Should().Be(RepaymentPeriodicity.Monthly);
        cuenta.ContributionInstallment.CurrentAmount.Should().Be(70_000m);
        await _a.GenerarAsync(cuenta, new DateOnly(2027, 1, 20));
        (await _a.Db.AccountInstallments.AsNoTracking().OrderBy(c => c.DueDate).Select(c => c.DueDate).ToListAsync())
            .Should().Equal(new DateOnly(2026, 12, 20), new DateOnly(2027, 1, 20));
    }

    [Fact]
    public async Task Al_corregir_la_fecha_que_ya_tenia_se_conserva_aunque_haya_pasado_pero_una_nueva_no_puede_ser_anterior_a_hoy()
    {
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var cuenta = await _a.C.AbiertaAsync(_a.C.Apertura(linea, _a.C.Ana) with
        {
            ContributionInstallment = new ContributionAccountInstallmentInput(FirstDueDate: new DateOnly(2026, 12, 10)),
        });
        // La fecha cargada del sistema anterior puede ser vieja.
        var entidad = await _a.Db.MemberAccounts.SingleAsync(a => a.PublicId == cuenta.PublicId);
        entidad.ContributionFirstDueDate = new DateOnly(2018, 1, 10);
        await _a.Db.SaveChangesAsync();
        _a.Db.ChangeTracker.Clear();
        var handler = new SetContributionInstallmentCommandHandler(_a.Db, _a.G.Alcance, _a.G.Auditoria, _a.C.Parametros(), _a.G.Reloj);

        var mismaFecha = await handler.Handle(new SetContributionInstallmentCommand(cuenta.PublicId,
            new ContributionAccountInstallmentInput(FirstDueDate: new DateOnly(2018, 1, 10), PaymentChannel: RepaymentChannel.OwnPayroll), "Pasa a nómina"), default);
        mismaFecha.IsSuccess.Should().BeTrue(mismaFecha.IsFailure ? mismaFecha.Error.Message : string.Empty);
        _a.Db.ChangeTracker.Clear();

        var otraVieja = await handler.Handle(new SetContributionInstallmentCommand(cuenta.PublicId,
            new ContributionAccountInstallmentInput(FirstDueDate: new DateOnly(2026, 11, 20)), "Otra fecha"), default);
        otraVieja.Error.Code.Should().Be(CuotaPropiaDeAportes.CodigoCuotaInvalida);
        _a.Db.ChangeTracker.Clear();

        var soloCanal = await handler.Handle(new SetContributionInstallmentCommand(cuenta.PublicId,
            new ContributionAccountInstallmentInput(PaymentChannel: RepaymentChannel.Cashier), "Vuelve a caja"), default);
        soloCanal.IsSuccess.Should().BeTrue(soloCanal.IsFailure ? soloCanal.Error.Message : string.Empty);
        soloCanal.Value.ContributionInstallment!.FirstDueDate.Should().Be(new DateOnly(2018, 1, 10), "corregir sólo el canal no borra la fecha");
    }

    [Fact]
    public async Task La_apertura_recibe_la_cuota_que_propone_la_linea()
    {
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version(cuota: 35_018m));
        var handler = new GetContributionInstallmentModeQueryHandler(_a.Db, _a.C.Parametros(), _a.G.Reloj, _a.G.Valores);

        var modo = await handler.Handle(new GetContributionInstallmentModeQuery(linea.PublicId), default);

        modo.Value.Mode.Should().Be(ParametrosDeCartera.CuotaDeLaLinea);
        modo.Value.Line.Should().Be(new ContributionLineInstallmentDto(35_018m, RepaymentPeriodicity.Monthly, 5));
        (await handler.Handle(new GetContributionInstallmentModeQuery(), default)).Value.Line.Should().BeNull("sin línea, sólo el modo y los canales");
    }
}
