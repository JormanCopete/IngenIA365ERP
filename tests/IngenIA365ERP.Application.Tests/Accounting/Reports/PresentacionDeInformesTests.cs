using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Identity.Profile.Preferencias;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Domain.Entities.Admin;
using MediatR;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Accounting.Reports;

/// <summary>
/// 2026-12-21 (pedido del dueño): la presentación común de los informes contables. Con qué fechas se compara, cómo se juntan dos períodos sin perder
/// renglones, cómo se pasa a miles o millones sin tocar los porcentajes, y qué lleva el encabezado.
/// </summary>
public class PresentacionDeInformesTests
{
    private static readonly VistaContable Balance = VistaContable.Balance;

    private static TablaExportable Tabla(params (string Codigo, decimal Inicial, decimal Final)[] cuentas) => new("Balance de prueba", "Del rango",
        [new("Código"), new("Nombre"), new("Saldo inicial", TipoDeColumna.MontoContable), new("Saldo final", TipoDeColumna.MontoContable), new("_nodo", Clave: "_nodo")],
        cuentas.Select(c => new FilaExportable([c.Codigo, "Cuenta " + c.Codigo, c.Inicial, c.Final, "account:" + c.Codigo])).ToList(),
        new FilaExportable(["Totales", null, cuentas.Sum(c => c.Inicial), cuentas.Sum(c => c.Final), null]),
        ["Empresa: Coop de prueba · NIT 900", "Período: 01/12/2026 a 31/12/2026", "Filtros: Sucursal Norte", "Generado por ana el 21/12/2026 UTC", "Una nota."]);

    private static (PresentedReportQueryHandler Handler, List<FiltrosDeInforme> Pedidos) Armar(Func<FiltrosDeInforme, TablaExportable> informe)
    {
        var d = new ContabilidadTestData();
        var pedidos = new List<FiltrosDeInforme>();
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<IRequest<Result<TablaExportable>>>(), Arg.Any<CancellationToken>()).Returns(c =>
        {
            var f = ((TrialBalanceQuery)c.Arg<IRequest<Result<TablaExportable>>>()).Filtros;
            pedidos.Add(f);
            return Result.Success(informe(f));
        });
        return (new PresentedReportQueryHandler(sender, d.Db, d.Clock, d.User), pedidos);
    }

    private static PresentedReportQuery Pedir(FiltrosDeInforme f, VistaContable? vista = null) => new(vista ?? Balance, f, x => new TrialBalanceQuery(x));

    [Theory]
    // Año anterior: el fin de mes sigue siendo fin de mes.
    [InlineData("previous-year", "2026-12-01", "2026-12-31", false, false, "2025-12-01", "2025-12-31")]
    [InlineData("previous-year", "2025-02-01", "2025-02-28", false, false, "2024-02-01", "2024-02-29")]
    // Meses completos: los mismos meses justo antes.
    [InlineData("previous-period", "2026-12-01", "2026-12-31", false, false, "2026-11-01", "2026-11-30")]
    [InlineData("previous-period", "2026-04-01", "2026-06-30", false, false, "2026-01-01", "2026-03-31")]
    // Unos días: los mismos días justo antes.
    [InlineData("previous-period", "2026-12-11", "2026-12-20", false, false, "2026-12-01", "2026-12-10")]
    // Acumulado o a una fecha: el corte un mes atrás.
    [InlineData("previous-period", "2026-01-01", "2026-11-30", true, false, "2026-01-01", "2026-10-31")]
    [InlineData("previous-period", "2026-01-01", "2026-12-21", false, true, "2026-01-01", "2026-11-21")]
    [InlineData("previous-period", "2026-01-01", "2026-01-31", true, false, "2025-01-01", "2025-12-31")]
    public void El_periodo_con_que_se_compara(string compara, string desde, string hasta, bool acumulado, bool aLaFecha, string esperaDesde, string esperaHasta) =>
        ComparacionDeInforme.Rango(new FiltrosDeInforme { Compare = compara, Accumulated = acumulado }, DateOnly.Parse(desde), DateOnly.Parse(hasta), aLaFecha)
            .Should().Be((DateOnly.Parse(esperaDesde), DateOnly.Parse(esperaHasta)));

    [Fact]
    public async Task Comparar_junta_los_dos_periodos_y_no_pierde_la_cuenta_que_ya_no_esta()
    {
        var (handler, pedidos) = Armar(f => f.To!.Value.Month == 12 ? Tabla(("1105", 10m, 150m), ("1305", 0m, 80m)) : Tabla(("1105", 0m, 100m), ("1110", 5m, 40m)));

        var t = (await handler.Handle(Pedir(new() { From = new(2026, 12, 1), To = new(2026, 12, 31), Compare = "previous-period" }), default)).Value;

        t.Columnas.Select(c => c.Nombre).Should().Equal("Código", "Nombre", "Saldo inicial", "Saldo final dic. 2026", "Saldo final nov. 2026", "Variación", "Var. %", "_nodo");
        t.Filas.Select(f => f.Valores[0]).Should().Equal("1105", "1110", "1305");
        t.Filas[0].Valores.Skip(3).Take(4).Should().Equal(150m, 100m, 50m, 50m);
        t.Filas[1].Valores.Skip(2).Take(5).Should().Equal(0m, 0m, 40m, -40m, -100m);
        t.Filas[2].Valores.Skip(3).Take(4).Should().Equal(80m, 0m, 80m, null);
        t.Totales!.Valores.Skip(3).Take(4).Should().Equal(230m, 140m, 90m, 64.29m);
        t.Filas[1].Valores[^1].Should().Be("account:1110", "la fila sigue abriendo su libro auxiliar");
        pedidos.Should().HaveCount(2);
        pedidos[0].Presentation.Should().Be("nature", "con los saldos en dos columnas no hay una cifra que comparar");
        t.Encabezado.Should().BeEmpty("sin pedir el diseño, la tabla va como siempre");
    }

    [Fact]
    public async Task La_segunda_consulta_no_deja_otra_exportacion_ni_filtra_los_contrarios()
    {
        var (handler, pedidos) = Armar(f => f.To!.Value.Year == 2026 ? Tabla(("1105", 0m, -5m)) : Tabla(("1105", 0m, 7m), ("1110", 0m, 3m)));

        var t = (await handler.Handle(Pedir(new() { From = new(2026, 12, 1), To = new(2026, 12, 31), Compare = "previous-year", OnlyContrary = true, Format = "pdf" }), default)).Value;

        pedidos[0].Format.Should().Be("pdf");
        pedidos[1].Format.Should().BeNull();
        pedidos[1].OnlyContrary.Should().BeFalse();
        t.Filas.Should().ContainSingle("la 1110 no es contraria en este período").Which.Valores[4].Should().Be(7m);
    }

    [Fact]
    public async Task Acumulado_arranca_en_enero_y_el_archivo_lleva_el_encabezado()
    {
        var (handler, pedidos) = Armar(_ => Tabla(("1105", 1_000m, 1_234_567m)));

        var t = (await handler.Handle(Pedir(new() { From = new(2026, 12, 1), To = new(2026, 12, 20), Accumulated = true, Unit = "thousands", Format = "xlsx" }), default)).Value;

        pedidos.Should().ContainSingle().Which.From.Should().Be(new DateOnly(2026, 1, 1));
        t.Gerencial.Should().BeTrue();
        t.Encabezado.Should().Contain(d => d.Etiqueta == "Acumulado del año" && Equals(d.Valor, "01/01/2026 – 20/12/2026"));
        t.Encabezado.Should().Contain(d => d.Etiqueta == "Valores en" && Equals(d.Valor, "Miles de pesos"));
        t.Encabezado.Should().Contain(d => d.Etiqueta == "Filtros" && Equals(d.Valor, "Sucursal Norte"));
        t.Encabezado.Should().Contain(d => d.Etiqueta == "Saldo final" && Equals(d.Valor, 1_234.567m), "las cifras clave van en la misma unidad");
        t.Notas.Should().HaveCount(2).And.Contain("Una nota.").And.Contain(n => n.StartsWith("Cifras en miles de pesos"));
        t.Ubicacion.Should().Be("Contabilidad › Informes contables");
    }

    [Fact]
    public void En_miles_o_millones_se_divide_el_dinero_y_nada_mas()
    {
        var t = ComparadorDeInformes.PorFila(Tabla(("1105", 0m, 3_000_500m)), Tabla(("1105", 0m, 1_500_250m)), Balance, "a", "b", false);

        var miles = ComparadorDeInformes.EnUnidad(t, "thousands");
        miles.Filas[0].Valores.Skip(3).Take(4).Should().Equal(3_000.5m, 1_500.25m, 1_500.25m, 100m);
        miles.Columnas[3].Tipo.Should().Be(TipoDeColumna.MontoSinCentavos);
        ComparadorDeInformes.EnUnidad(t, "millions").Totales!.Valores[3].Should().Be(3.0005m);
        ComparadorDeInformes.EnUnidad(t, null).Should().BeSameAs(t);
    }

    [Fact]
    public void Dos_renglones_iguales_se_emparejan_en_orden()
    {
        var t = ComparadorDeInformes.PorFila(Tabla(("1105", 0m, 1m), ("1105", 0m, 2m)), Tabla(("1105", 0m, 10m), ("1105", 0m, 20m), ("1105", 0m, 30m)), Balance, "a", "b", false);
        t.Filas.Select(f => f.Valores[4]).Should().Equal(10m, 20m, 30m);
    }

    [Fact]
    public void Un_libro_de_comprobantes_compara_sus_totales()
    {
        var t = ComparadorDeInformes.PorTotales(Tabla(("1105", 10m, 200m)), Tabla(("9", 0m, 100m)), "dic. 2026", "nov. 2026");
        t.Filas.Should().ContainSingle();
        var cuadro = t.Bloques.Should().ContainSingle().Subject;
        cuadro.Filas[1].Valores.Should().Equal("Saldo final", 200m, 100m, 100m, 100m);
        cuadro.Filas[0].Valores[4].Should().BeNull("sobre cero no hay porcentaje");
    }

    [Theory]
    [InlineData("thousands", "custom", true, true)]
    [InlineData(null, null, false, true)]
    [InlineData("miles", null, false, false)]
    [InlineData(null, "ayer", false, false)]
    [InlineData(null, "custom", false, false)]
    public void Solo_admite_lo_que_existe(string? unidad, string? compara, bool conFecha, bool valida) =>
        new PresentedReportQueryValidator().Validate(Pedir(new() { Unit = unidad, Compare = compara, CompareTo = conFecha ? new DateOnly(2025, 1, 31) : null }))
            .IsValid.Should().Be(valida);

    [Fact]
    public async Task Otro_periodo_al_reves_es_un_error_que_se_dice()
    {
        var (handler, _) = Armar(_ => Tabla());
        var r = await handler.Handle(Pedir(new() { From = new(2026, 3, 1), To = new(2026, 3, 20), Compare = "custom", CompareFrom = new(2025, 5, 1), CompareTo = new(2025, 4, 1) }), default);
        r.IsFailure.Should().BeTrue();
    }

    [Theory]
    [InlineData(UserSettingKeys.InformesContablesUnidad, "millions", true)]
    [InlineData(UserSettingKeys.InformesContablesUnidad, "billones", false)]
    [InlineData(UserSettingKeys.InformesContablesAcumulado, "si", true)]
    [InlineData(UserSettingKeys.InformesContablesComparar, "previous-period", true)]
    [InlineData(UserSettingKeys.EstadosFinancierosComparar, "custom", false)]
    public void Las_preferencias_son_de_lista_cerrada(string clave, string valor, bool valida)
    {
        new SaveMyPreferencesCommandValidator().Validate(new SaveMyPreferencesCommand(new Dictionary<string, string?> { [clave] = valor })).IsValid.Should().Be(valida);
        UserSettingKeys.PorTenant.Should().Contain(clave);
    }
}
