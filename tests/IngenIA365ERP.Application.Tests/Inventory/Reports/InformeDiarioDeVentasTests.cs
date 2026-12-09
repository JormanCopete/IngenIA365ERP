using FluentAssertions;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Reports;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Application.Tests.Inventory.Catalog;
using IngenIA365ERP.Application.Tests.Inventory.Sales;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Inventory.Catalog;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Inventory;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Inventory.Reports;

/// <summary>
/// El informe diario de ventas (pedido del dueño del 2026-12-09) sobre la venta conocida de <see cref="VentasDePrueba"/>: 2 arroces a 2.000
/// (excluidos) y un aceite a 10.000 + IVA 1.900 = 15.900, de la categoría Abarrotes, cobrada con 5.000 en efectivo, 6.900 con tarjeta y 4.000
/// con bono. Las secciones cuadran entre sí al peso, lo anulado no suma y las notas crédito se restan en el neto. (nuevo)
/// </summary>
public class InformeDiarioDeVentasTests
{
    private static async Task<TablaExportable> InformeAsync(VentasDePrueba v, FiltrosDeInformeDeInventario? f = null, string? nivel = null)
    {
        var r = await new DailySalesReportQueryHandler(v.Db, v.K.Alcance, v.Compras.C.Reloj)
            .Handle(new DailySalesReportQuery(f ?? new FiltrosDeInformeDeInventario(), nivel), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        return r.Value;
    }

    private static TablaExportable Bloque(TablaExportable t, string titulo) => t.Bloques.Single(b => b.Titulo == titulo);

    private static object? Dato(TablaExportable t, string etiqueta) => t.Encabezado.Single(d => d.Etiqueta == etiqueta).Valor;

    private static object? Celda(TablaExportable t, FilaExportable f, string columna)
    {
        var i = t.Columnas.Select((c, n) => (c, n)).Single(x => x.c.Nombre == columna).n;
        return f.Valores[i];
    }

    private static async Task<InventoryDocument> VentaAsync(VentasDePrueba v) =>
        await v.VentaConfirmadaAsync(total =>
        [
            v.Pago(v.Efectivo, 5000m),
            new DocumentPaymentInput(v.Tarjeta.PublicId, 6900m, AuthorizationCode: "123456", Last4: "4242", CashSessionPublicId: v.Sesion.PublicId),
            v.Pago(v.Bono, total - 11900m, "BN-9"),
        ], lineas: [v.Linea(v.P1, 2m), v.Linea(v.P3, 1m)]);

    [Fact]
    public async Task Categoria_tarifa_y_medios_cuadran_con_el_valor_de_las_transacciones()
    {
        var v = await VentasDePrueba.CrearAsync();
        await VentaAsync(v);

        var t = await InformeAsync(v);

        t.Titulo.Should().Be("Informe diario de ventas");
        t.Subtitulo.Should().Be("25/09/2026", "sin fechas es el día de hoy");
        t.Columnas.Should().BeEmpty("todo va en el encabezado y los bloques");
        Dato(t, "Documentos de venta").Should().Be(1);
        Dato(t, "Valor de las transacciones").Should().Be(15900m);
        Dato(t, "Neto").Should().Be(15900m);
        t.Encabezado.Should().NotContain(d => d.Etiqueta == "Retenciones practicadas por clientes", "no hubo retenciones");

        var categorias = Bloque(t, "Por categoría");
        categorias.Filas.Select(f => ((string)Celda(categorias, f, "Categoría")!, (string)Celda(categorias, f, "Tarifa de IVA")!,
                (decimal)Celda(categorias, f, "Base")!, (decimal)Celda(categorias, f, "IVA")!, (decimal)Celda(categorias, f, "Total")!))
            .Should().Equal(("Abarrotes", "Excluido", 4000m, 0m, 4000m), ("Abarrotes", "IVA 19 %", 10000m, 1900m, 11900m));
        Celda(categorias, categorias.Totales!, "Total").Should().Be(15900m);
        categorias.Columnas.Should().NotContain(c => c.Nombre == "Otros impuestos", "sin INC no hay columna de otros impuestos");
        categorias.Columnas.Should().Contain(c => c.Nombre == "Total" && c.Tipo == TipoDeColumna.MonedaConCentavos, "cuadra al centavo");

        var tarifas = Bloque(t, "Por tarifa de IVA");
        tarifas.Filas.Select(f => ((string)f.Valores[0]!, (decimal)Celda(tarifas, f, "IVA")!)).Should().Equal(("Excluido", 0m), ("IVA 19 %", 1900m));
        Celda(tarifas, tarifas.Totales!, "Total").Should().Be(15900m);

        var medios = Bloque(t, "Por medio de pago");
        medios.Filas.Select(f => ((string)Celda(medios, f, "Medio")!, (decimal)Celda(medios, f, "Valor")!)).Should().BeEquivalentTo(
            [("EFECTIVO · EFECTIVO", 5000m), ("VISA · VISA", 6900m), ("BONO · BONO", 4000m)]);
        medios.Filas.Should().NotContain(f => f.Resaltada, "lo pagado cuadra con el valor de las transacciones");
        Celda(medios, medios.Totales!, "Valor").Should().Be(15900m);
        Celda(medios, medios.Totales!, "Transacciones").Should().Be(3);

        var puntos = Bloque(t, "Por punto de venta y caja");
        var oficina = puntos.Filas.Should().ContainSingle().Which;
        Celda(puntos, oficina, "Punto de venta").Should().Be("PV1", "la factura de oficina va a la caja donde se cobró");
        Celda(puntos, oficina, "Caja").Should().Be("CJ1");
        Celda(puntos, oficina, "Neto").Should().Be(15900m);

        var numeracion = Bloque(t, "Numeración");
        var serie = numeracion.Filas.Should().ContainSingle().Which;
        Celda(numeracion, serie, "Serie").Should().Be("RV");
        Celda(numeracion, serie, "Primero").Should().Be("RV 1");
        Celda(numeracion, serie, "Último").Should().Be("RV 1");
        Celda(numeracion, serie, "Confirmados").Should().Be(1);
        Celda(numeracion, serie, "Sin documento").Should().Be(0L);

        t.Bloques.Should().NotContain(b => b.Titulo == "Notas crédito y devoluciones" || b.Titulo == "Por día", "sin notas y en un solo día");
    }

    [Fact]
    public async Task Las_anuladas_se_cuentan_en_la_numeracion_y_no_suman()
    {
        var v = await VentasDePrueba.CrearAsync();
        await VentaAsync(v);
        var anulada = await v.VentaConfirmadaAsync(lineas: [v.Linea(v.P1, 1m)]);
        var r = await v.Anular().Handle(new VoidInventoryDocumentCommand(anulada.PublicId, DocumentClassGroup.Sales, "Venta duplicada"), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);

        var t = await InformeAsync(v);

        Dato(t, "Documentos de venta").Should().Be(1);
        Dato(t, "Anulados").Should().Be(1);
        Dato(t, "Valor de las transacciones").Should().Be(15900m);
        var numeracion = Bloque(t, "Numeración");
        var serie = numeracion.Filas.Single(f => (string)Celda(numeracion, f, "Serie")! == "RV");
        Celda(numeracion, serie, "Último").Should().Be("RV 2");
        Celda(numeracion, serie, "Confirmados").Should().Be(1);
        Celda(numeracion, serie, "Anulados").Should().Be(1);
        Celda(numeracion, serie, "Sin documento").Should().Be(0L);
        Celda(Bloque(t, "Por medio de pago"), Bloque(t, "Por medio de pago").Totales!, "Valor").Should().Be(15900m, "los pagos de la anulada no cuentan");
    }

    [Fact]
    public async Task Las_notas_credito_van_aparte_y_se_restan_en_el_neto()
    {
        var v = await VentasDePrueba.CrearAsync();
        var venta = await VentaAsync(v);
        var linea = v.Db.InventoryDocumentLines.First(l => l.DocumentId == venta.Id && !l.IsDeleted && l.ProductId == v.K.ProductoId(v.P3));
        var nota = await v.NotaAsync(new CreditNoteDraftInput(venta.PublicId, "Devuelve el aceite", false, true, [new CreditNoteLineInput(linea.PublicId, 1m)], []));
        nota.IsSuccess.Should().BeTrue(nota.IsFailure ? nota.Error.Message : null);
        (await v.ConfirmarAsync(nota.Value.PublicId)).IsSuccess.Should().BeTrue();
        var totalNota = v.Documento(nota.Value.PublicId).Total;

        var t = await InformeAsync(v);

        Dato(t, "Notas crédito").Should().Be(1);
        Dato(t, "Valor de las notas crédito").Should().Be(totalNota);
        Dato(t, "Neto").Should().Be(15900m - totalNota);
        Celda(Bloque(t, "Por categoría"), Bloque(t, "Por categoría").Totales!, "Total").Should().Be(15900m, "la nota no se descuenta de cada categoría");
        var notas = Bloque(t, "Notas crédito y devoluciones");
        var fila = notas.Filas.Should().ContainSingle().Which;
        Celda(notas, fila, "Afecta a").Should().Be(venta.Prefix + " " + venta.Number);
        Celda(notas, fila, "Total").Should().Be(totalNota);
        var puntos = Bloque(t, "Por punto de venta y caja");
        Celda(puntos, puntos.Totales!, "Notas crédito").Should().Be(totalNota);
        Bloque(t, "Numeración").Filas.Should().HaveCount(2, "la serie de las ventas y la de las notas");
    }

    /// <summary>
    /// Pedido del dueño del 2026-12-09: el informe sólo mostraba la caja del POS. La factura de oficina guarda la caja sólo en sus pagos, así
    /// que cuenta en la caja donde se cobró (también para el filtro); la que no pasó por ninguna caja va en su propio renglón.
    /// </summary>
    [Fact]
    public async Task La_factura_de_oficina_cuenta_en_la_caja_donde_se_cobro()
    {
        var v = await VentasDePrueba.CrearAsync();
        var cobrada = await VentaAsync(v);
        var sinCaja = await v.VentaConfirmadaAsync(total => [v.Pago(v.Transferencia, total)], lineas: [v.Linea(v.P1, 1m)]);
        cobrada.CashRegisterId.Should().BeNull("la factura de oficina no lleva la caja en el encabezado");
        v.Db.DocumentPayments.Where(p => p.DocumentId == sinCaja.Id).Should().OnlyContain(p => p.CashSessionId == null, "la transferencia no se arquea");

        var t = await InformeAsync(v);

        var puntos = Bloque(t, "Por punto de venta y caja");
        puntos.Filas.Select(f => ((string)Celda(puntos, f, "Punto de venta")!, (string)Celda(puntos, f, "Caja")!, (int)Celda(puntos, f, "Documentos")!,
                (decimal)Celda(puntos, f, "Neto")!))
            .Should().Equal(("PV1", "CJ1", 1, 15900m),
                (DailySalesReportQueryHandler.SinPunto, DailySalesReportQueryHandler.SinCaja, 1, 2000m));
        Celda(puntos, puntos.Totales!, "Neto").Should().Be(Dato(t, "Neto"), "repartir por caja no cambia el total");
        t.Notas.Should().Contain(n => n.Contains("caja donde se cobró"));

        var deLaCaja = await InformeAsync(v, new FiltrosDeInformeDeInventario { CashRegister = v.Caja.PublicId });
        Dato(deLaCaja, "Documentos de venta").Should().Be(1, "el filtro de caja trae la factura de oficina cobrada en ella");
        Dato(deLaCaja, "Neto").Should().Be(15900m);
        Dato(await InformeAsync(v, new FiltrosDeInformeDeInventario { Session = v.Sesion.PublicId }), "Neto").Should().Be(15900m);
        Dato(await InformeAsync(v, new FiltrosDeInformeDeInventario { PointOfSale = v.Punto.PublicId }), "Neto").Should().Be(15900m);
    }

    [Fact]
    public async Task Agrupa_por_categoria_principal_o_por_subcategoria()
    {
        var v = await VentasDePrueba.CrearAsync();
        var abarrotes = v.Db.ProductCategories.Single(c => c.Code == "ABARROTES");
        var aceites = new ProductCategory { Code = "ACEITES", Name = "Aceites", Level = 2, ParentId = abarrotes.Id, IsActive = true };
        v.Db.ProductCategories.Add(aceites);
        await v.Db.SaveChangesAsync();
        aceites.Path = ProductCategory.RutaDe(abarrotes.Path, aceites.Id);
        v.Db.Products.Single(p => p.PublicId == v.P3).CategoryId = aceites.Id;
        await v.Db.SaveChangesAsync();
        await VentaAsync(v);

        var principal = Bloque(await InformeAsync(v), "Por categoría");
        principal.Filas.Select(f => (string)Celda(principal, f, "Categoría")!).Should().OnlyContain(c => c == "Abarrotes");
        principal.Columnas.Should().NotContain(c => c.Nombre == "Subcategoría");

        var t = await InformeAsync(v, nivel: DailySalesReportQueryHandler.NivelSubcategoria);
        Dato(t, "Agrupado por").Should().Be("Subcategoría");
        var sub = Bloque(t, "Por subcategoría");
        sub.Filas.Select(f => ((string)Celda(sub, f, "Categoría")!, (string)Celda(sub, f, "Subcategoría")!, (decimal)Celda(sub, f, "Total")!))
            .Should().Equal(("Abarrotes", "Aceites", 11900m), ("Abarrotes", "Sin subcategoría", 4000m));
    }

    [Fact]
    public async Task Los_pagos_dados_de_baja_no_cuentan()
    {
        var v = await VentasDePrueba.CrearAsync();
        var venta = await VentaAsync(v);
        v.Db.DocumentPayments.Add(new DocumentPayment
        {
            DocumentId = venta.Id, LineNumber = 9, PaymentMeansId = v.Efectivo.Id, MeansCode = v.Efectivo.Code, MeansName = v.Efectivo.Name,
            MeansClass = v.Efectivo.Class, DianPaymentMeansCode = "10", Amount = 194000m, IsDeleted = true,
        });
        await v.Db.SaveChangesAsync();

        var medios = Bloque(await InformeAsync(v), "Por medio de pago");

        medios.Filas.Should().NotContain(f => f.Resaltada, "el pago dado de baja no descuadra");
        medios.Filas.Single(f => (string)Celda(medios, f, "Medio")! == "EFECTIVO · EFECTIVO").Valores[3].Should().Be(5000m);
    }

    [Fact]
    public async Task Con_varios_dias_agrega_el_bloque_por_dia_y_sin_ventas_sale_vacio()
    {
        var v = await VentasDePrueba.CrearAsync();
        await VentaAsync(v);
        var hoy = CatalogoDePrueba.Hoy;

        var rango = await InformeAsync(v, new FiltrosDeInformeDeInventario { From = hoy.AddDays(-2), To = hoy });
        rango.Subtitulo.Should().Be("Del 23/09/2026 al 25/09/2026");
        var dias = Bloque(rango, "Por día");
        dias.Filas.Should().ContainSingle().Which.Valores[0].Should().Be(hoy);

        var soloUna = await InformeAsync(v, new FiltrosDeInformeDeInventario { To = hoy.AddDays(-1) });
        soloUna.Subtitulo.Should().Be("24/09/2026", "con una sola fecha es ese día");
        soloUna.Bloques.Should().BeEmpty();
        soloUna.Notas.Should().ContainSingle().Which.Should().Contain("No hay documentos de venta");
        Dato(soloUna, "Fecha").Should().Be("24/09/2026");
    }

    /// <summary>
    /// 2026-12-09 (diseño como el PDF de muestra): el informe trae quién lo emite —la empresa viva más antigua, con el NIT en puntos y su
    /// dígito—, dónde está en el menú y cuándo se generó, y el neto es el dato destacado. También sin ventas.
    /// </summary>
    [Fact]
    public async Task Trae_el_membrete_de_la_cooperativa_y_el_neto_destacado()
    {
        var v = await VentasDePrueba.CrearAsync();
        v.Db.Companies.Add(new Company { Name = "  Cooperativa de Prueba ", TaxId = "900123456", TaxIdCheckDigit = "7", CreatedBy = "test" });
        v.Db.Companies.Add(new Company { Name = "Otra", TaxId = "800000001", CreatedBy = "test" });
        await v.Db.SaveChangesAsync();
        var generado = new DateTimeOffset(2026, 9, 25, 10, 30, 0, TimeSpan.FromHours(-5));
        v.Compras.C.Reloj.AhoraLocal.Returns(generado);
        await VentaAsync(v);

        var t = await InformeAsync(v);

        t.Membrete.Should().Be(new MembreteDeInforme("Cooperativa de Prueba", "900.123.456-7"));
        t.Ubicacion.Should().Be("Ventas › Informes de ventas");
        t.GeneradoEl.Should().Be(generado);
        t.Encabezado.Where(d => d.Destacado).Select(d => d.Etiqueta).Should().Equal(["Neto"], "sólo el neto se destaca");

        var vacio = await InformeAsync(v, new FiltrosDeInformeDeInventario { To = CatalogoDePrueba.Hoy.AddDays(-1) });
        vacio.Membrete.Should().NotBeNull("el informe sin ventas también lleva el membrete");
        vacio.GeneradoEl.Should().Be(generado);
    }

    [Fact]
    public async Task Sin_empresa_no_hay_membrete()
    {
        var v = await VentasDePrueba.CrearAsync();
        await VentaAsync(v);

        (await InformeAsync(v)).Membrete.Should().BeNull("el PDF abre con el título");
    }

    [Theory]
    [InlineData("800121426", "5", "800.121.426-5")]
    [InlineData("800121426", null, "800.121.426")]
    [InlineData(" 900123456 ", " 7 ", "900.123.456-7")]
    [InlineData("AB-123", "1", "AB-123-1")]
    [InlineData("", "5", null)]
    public void El_nit_va_en_puntos_con_su_digito(string numero, string? digito, string? esperado) =>
        DailySalesReportQueryHandler.NitConPuntos(numero, digito).Should().Be(esperado);

    [Fact]
    public async Task Un_rango_al_reves_se_rechaza()
    {
        var v = await VentasDePrueba.CrearAsync();
        var hoy = CatalogoDePrueba.Hoy;

        var r = await new DailySalesReportQueryHandler(v.Db, v.K.Alcance, v.Compras.C.Reloj)
            .Handle(new DailySalesReportQuery(new FiltrosDeInformeDeInventario { From = hoy, To = hoy.AddDays(-1) }), default);

        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be(FiltrosDeInformeDeInventario.RangoInvalidoCodigo);
    }

    [Fact]
    public void La_vista_va_por_el_registro_con_sus_filtros()
    {
        var vista = DailySalesReportQueryHandler.Vista;
        vista.Key.Should().Be("daily-sales");
        vista.Filters.Should().BeEquivalentTo(["from", "to", "pointOfSale", "cashRegister", "documentType"]);
        vista.OwnFilters.Should().BeEquivalentTo(["categoryLevel"]);
        vista.PersonalData.Should().BeFalse("no trae datos de clientes");
    }
}
