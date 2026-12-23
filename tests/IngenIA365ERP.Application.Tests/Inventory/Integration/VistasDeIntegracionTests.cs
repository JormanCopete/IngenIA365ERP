using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Integration.Contracts.Inventory;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Inventory.Reports;
using IngenIA365ERP.Application.Tests.Inventory.Kardex;
using IngenIA365ERP.Domain.Entities.Inventory.Periods;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Inventory.Parameters;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Inventory.Integration;

/// <summary>
/// Feature 012, T524 y T525 (FR-080, FR-081, SC-005; contracts/api.md §27): las vistas <c>messages</c>, <c>accounting-batches</c> y
/// <c>reconciliation</c> del centro de informes de Inventario, leyendo sólo la bandeja y la consulta de saldos de Contabilidad.
/// </summary>
public class VistasDeIntegracionTests
{
    private static int Columna(TablaExportable t, string nombre) => t.Columnas.ToList().FindIndex(c => c.Nombre == nombre && !c.EsOculta);

    [Fact]
    public async Task La_vista_messages_trae_cada_entrega_con_su_estado_y_el_documento()
    {
        var k = await KardexDePrueba.CrearAsync();
        var documento = await k.EntradaAsync(k.P1, 10m, 1000m);

        var r = await new MessagesReportQueryHandler(k.C.Db, k.Alcance, k.C.Reloj).Handle(new MessagesReportQuery(new FiltrosDeInformeDeInventario()), default);

        r.IsSuccess.Should().BeTrue();
        var fila = r.Value.Filas.Should().ContainSingle().Which;
        fila.Valores[Columna(r.Value, "Tipo")].Should().Be("AjusteInventarioAprobado");
        fila.Valores[Columna(r.Value, "Estado")].Should().Be(DeliveryStatus.Pending.ToString());
        fila.Valores[Columna(r.Value, "Destino")].Should().Be(IntegrationDestinations.Accounting);
        fila.Valores[^1].Should().Be(documento.ToString(), "la oculta _documento abre el documento");

        var soloRechazados = await new MessagesReportQueryHandler(k.C.Db, k.Alcance, k.C.Reloj)
            .Handle(new MessagesReportQuery(new FiltrosDeInformeDeInventario(), DeliveryStatus.Rejected), default);
        soloRechazados.Value.Filas.Should().BeEmpty();
    }

    [Fact]
    public async Task La_vista_accounting_batches_lista_los_lotes()
    {
        var p = await Periods.PeriodosDePrueba.CrearAsync();
        var ajp = p.K.Tipo("AJP").Id;
        p.K.Parametro(ParametrosDeInventario.ContabilidadModoDePaso, "PorLotes", ParameterScopeKind.DocumentType, ajp);
        p.K.Parametro(ParametrosDeInventario.ContabilidadDisparadorDeLote, "CierreDePeriodo", ParameterScopeKind.DocumentType, ajp);
        await p.AjusteAsync("AJP", new DateOnly(2026, 7, 10), p.K.P1, 10m, 1000m);
        (await p.CerrarAsync(2026, 7)).IsSuccess.Should().BeTrue();
        p.K.C.Reloj.AhoraLocal.Returns(new DateTimeOffset(2026, 9, 25, 10, 0, 0, TimeSpan.FromHours(-5)));

        var r = await new AccountingBatchesReportQueryHandler(p.K.C.Db, p.K.Alcance, p.K.C.Reloj)
            .Handle(new AccountingBatchesReportQuery(new FiltrosDeInformeDeInventario()), default);

        var fila = r.Value.Filas.Should().ContainSingle().Which;
        fila.Valores[Columna(r.Value, "Disparador")].Should().Be(BatchTrigger.PeriodClose.ToString());
        fila.Valores[Columna(r.Value, "Mensajes")].Should().Be(1);
        fila.Valores[Columna(r.Value, "Tarde")].Should().Be("No");
    }

    [Fact]
    public async Task La_conciliacion_compara_el_valorizado_del_conjunto_con_el_saldo_y_explica_lo_pendiente()
    {
        var k = await KardexDePrueba.CrearAsync();
        await k.EntradaAsync(k.P1, 10m, 1000m);
        var contabilidad = Substitute.For<IContabilidadParaInventario>();
        contabilidad.SaldosDeCuentasMapeadasAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<ConjuntoDeCuentasDto>>(
        [
            new ConjuntoDeCuentasDto(["ABARR"], [new ParGrupoBodegaDto("ABARR", "*")],
                [new CuentaDelConjuntoDto("14350501", "Mercancías", "Inventario", [])], 0m),
        ]));

        var r = await new ConciliacionReportQueryHandler(k.C.Db, k.Lector(), k.C.Reloj, contabilidad)
            .Handle(new ConciliacionReportQuery(new FiltrosDeInformeDeInventario()), default);

        r.IsSuccess.Should().BeTrue();
        var conjunto = r.Value.Filas.Should().ContainSingle(f => f.Seccion == ConciliacionReportQueryHandler.SeccionConjuntos).Which;
        conjunto.Valores[Columna(r.Value, "Valorizado total")].Should().Be(10_000m);
        conjunto.Valores[Columna(r.Value, "Saldo contable")].Should().Be(0m);
        conjunto.Valores[Columna(r.Value, "Diferencia")].Should().Be(10_000m);
        conjunto.Valores[Columna(r.Value, "Pendientes")].Should().Be(10_000m, "el mensaje del ajuste todavía no llega al libro");
        conjunto.Valores[Columna(r.Value, "Sin explicar")].Should().Be(0m);
        r.Value.Filas.Should().Contain(f => f.Seccion == ConciliacionReportQueryHandler.SeccionBodegas);
    }

    /// <summary>
    /// 2026-12-22: el costo que espera el cierre del mes va en su columna, no en «Sin explicar», y no se cuenta dos veces con el mensaje
    /// pendiente de su documento. Cerrado el mes y procesado su mensaje, deja de salir.
    /// </summary>
    [Fact]
    public async Task La_conciliacion_explica_el_costo_que_espera_el_cierre_del_mes()
    {
        var k = await KardexDePrueba.CrearAsync();
        await k.EntradaAsync(k.P1, 10m, 1000m);
        var (salida, confirmada) = await k.AjusteAsync(k.Borrador("AJN", causa: k.Causa(), lineas: [k.Linea(k.P1, 4m)]));
        confirmada.IsSuccess.Should().BeTrue();
        var documento = k.C.Db.InventoryDocuments.Single(d => d.PublicId == salida);
        var bodega = k.Principal.Code;
        var costo = new CostoDeVentaReconocidoV1 { Lines = [new CostLineV1 { AccountingGroupCode = "ABARR", WarehouseCode = bodega, QuantityBase = 4m, Cost = 4_000m }] };
        var diferido = new DeferredCost
        {
            SourceDocumentId = documento.Id, CostDocumentId = documento.Id, Year = (short)documento.OperationDate.Year, Month = (byte)documento.OperationDate.Month,
            OperationDate = documento.OperationDate, ContentType = CostoDeVentaReconocidoV1.Type, ContentVersion = 1,
            ContentJson = JsonSerializer.Serialize(costo, OpcionesDeMensajes.Opciones),
        };
        k.C.Db.DeferredCosts.Add(diferido);
        await k.C.Db.SaveChangesAsync();
        var saldo = 0m;
        var contabilidad = Substitute.For<IContabilidadParaInventario>();
        contabilidad.SaldosDeCuentasMapeadasAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(_ => Result.Success<IReadOnlyList<ConjuntoDeCuentasDto>>(
            [new ConjuntoDeCuentasDto(["ABARR"], [new ParGrupoBodegaDto("ABARR", "*")], [new CuentaDelConjuntoDto("14350501", "Mercancías", "Inventario", [])], saldo)]));

        async Task<(decimal Diferencia, decimal Pendientes, decimal AlCierre, decimal SinExplicar)> ConciliarAsync()
        {
            var r = await new ConciliacionReportQueryHandler(k.C.Db, k.Lector(), k.C.Reloj, contabilidad)
                .Handle(new ConciliacionReportQuery(new FiltrosDeInformeDeInventario()), default);
            var f = r.Value.Filas.Single(x => x.Seccion == ConciliacionReportQueryHandler.SeccionConjuntos);
            r.Value.Filas.Should().OnlyContain(x => x.Valores.Count == r.Value.Columnas.Count, "cada fila trae todas sus columnas");
            decimal V(string nombre) => Convert.ToDecimal(f.Valores[Columna(r.Value, nombre)]);
            return (V("Diferencia"), V("Pendientes"), V("Costo al cierre del mes"), V("Sin explicar"));
        }

        (await ConciliarAsync()).Should().Be((6_000m, 10_000m, -4_000m, 0m), "la entrada está pendiente y el costo espera el cierre");

        foreach (var e in k.C.Db.IntegrationMessageDeliveries.ToList()) e.Status = DeliveryStatus.Processed;
        await k.C.Db.SaveChangesAsync();
        saldo = 10_000m;
        (await ConciliarAsync()).Should().Be((-4_000m, 0m, -4_000m, 0m), "sólo falta el costo del mes");

        // El cierre lo envió, pero el mensaje todavía no llega al libro: sigue explicado.
        var envio = new PeriodCostPosting { CloseVersion = 1, OperationDate = documento.OperationDate, EntryCount = 1, MessagePublicId = Guid.NewGuid() };
        k.C.Db.PeriodCostPostings.Add(envio);
        await k.C.Db.SaveChangesAsync();
        diferido.PeriodCostPostingId = envio.Id;
        await k.C.Db.SaveChangesAsync();
        (await ConciliarAsync()).SinExplicar.Should().Be(0m);

        // Procesado, el saldo ya lo descontó.
        envio.MessagePublicId = k.C.Db.IntegrationMessages.First().PublicId;
        await k.C.Db.SaveChangesAsync();
        saldo = 6_000m;
        (await ConciliarAsync()).Should().Be((0m, 0m, 0m, 0m));
    }

    [Fact]
    public async Task Sin_respuesta_de_contabilidad_la_conciliacion_lo_dice()
    {
        var k = await KardexDePrueba.CrearAsync();

        var r = await new ConciliacionReportQueryHandler(k.C.Db, k.Lector(), k.C.Reloj)
            .Handle(new ConciliacionReportQuery(new FiltrosDeInformeDeInventario()), default);

        r.Value.Filas.Should().NotContain(f => f.Seccion == ConciliacionReportQueryHandler.SeccionConjuntos);
        r.Value.Notas.Should().Contain(n => n.Contains("no respondió"));
    }
}
