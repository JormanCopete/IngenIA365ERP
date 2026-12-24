using FluentAssertions;
using IngenIA365ERP.Application.Common.Approvals;
using IngenIA365ERP.Application.Inventory.Counts;
using IngenIA365ERP.Application.Inventory.Periods;
using IngenIA365ERP.Domain.Entities.Inventory.Periods;
using IngenIA365ERP.Domain.Enums.Approvals;


namespace IngenIA365ERP.Application.Tests.Inventory.Counts;

/// <summary>
/// 2026-12-22 (revisión del cierre comercial): contar con el código del producto cuando no tiene código de barras, confirmar en 0 un
/// producto que nadie encontró sin digitar el 0 dos veces, y el aviso del cierre del mes por un conteo cerrado sin su ajuste.
/// </summary>
public class ConteoSinCodigoDeBarrasYNoEncontradoTests
{
    [Fact]
    public async Task Un_producto_sin_codigo_de_barras_se_cuenta_con_su_codigo()
    {
        var c = await ConteosDePrueba.CrearAsync();
        await c.EntradaAsync(c.K.P1, 10m, 1_000m);
        var conteo = await c.AbiertoAsync();
        c.ComoUsuario(ConteosDePrueba.ContadorA);
        var codigo = c.Db.Products.Single(p => p.PublicId == c.K.P1).Code;
        c.Db.ProductBarcodes.Any(b => b.Barcode == codigo).Should().BeFalse("el código no es un código de barras");

        var r = await c.CapturarAsync(conteo, 1, new CountReadRequest(codigo, null, null, 10m, null), new CountReadRequest("NOEXISTE", null, null, 1m, null));

        r.Value.Accepted.Should().Be(1);
        r.Value.Rejected.Should().ContainSingle().Which.Code.Should().Be("Inventory.Barcode.NotFound");
        c.ComoUsuario(ConteosDePrueba.Jefe);
        (await c.CerrarAsync(conteo)).Value.WithDifference.Should().Be(0);
    }

    [Fact]
    public async Task Un_producto_que_nadie_encontro_se_confirma_en_cero_directo_en_la_ronda_dos()
    {
        var c = await ConteosDePrueba.CrearAsync();
        await c.EntradaAsync(c.K.P1, 10m, 1_000m);
        await c.EntradaAsync(c.K.P2, 4m, 500m);
        var conteo = await c.AbiertoAsync();
        c.ComoUsuario(ConteosDePrueba.ContadorA);

        ConteosDePrueba.Codigo(await c.CapturarAsync(conteo, 2, c.Lectura(c.K.P2, 0m))).Should().Be("Inventory.Count.RoundNotOpen", "nadie ha contado nada todavía");
        (await c.CapturarAsync(conteo, 1, c.Lectura(c.K.P1, 10m))).IsSuccess.Should().BeTrue();
        c.ComoUsuario(ConteosDePrueba.Jefe);
        ConteosDePrueba.Codigo(await c.CerrarAsync(conteo)).Should().Be("Inventory.Count.RecountRequired", "P2 no se contó: hay que confirmarlo");
        c.ComoUsuario(ConteosDePrueba.ContadorA);
        (await c.CapturarAsync(conteo, 2, c.Lectura(c.K.P2, 0m))).Value.Accepted.Should().Be(1);
        c.ComoUsuario(ConteosDePrueba.Jefe);

        var cerrado = await c.CerrarAsync(conteo);
        cerrado.IsSuccess.Should().BeTrue(cerrado.IsFailure ? cerrado.Error.Message : string.Empty);
        cerrado.Value.WithDifference.Should().Be(1);
        c.Lineas(conteo).Single(l => l.ProductId == c.K.ProductoId(c.K.P2)).Difference.Should().Be(-4m);
    }

    [Fact]
    public async Task El_cierre_del_mes_avisa_de_un_conteo_con_diferencias_sin_ajuste_y_deja_de_avisar_con_el()
    {
        var c = await ConteosDePrueba.CrearAsync();
        c.Parametro("Conteo.ToleranciaReconteoUnidades", "100");
        c.Parametro("Conteo.ToleranciaReconteoPorcentaje", "100");
        await c.EntradaAsync(c.K.P1, 10m, 1_000m);
        var conteo = await c.CerradoAsync((c.K.P1, 8m));
        var foto = c.Documento(conteo).OperationDate;
        c.Db.InventorySetups.Add(new InventorySetup { StartDate = new DateOnly(foto.Year, foto.Month, 1), StartedAt = DateTime.UtcNow, StartedByUserId = ConteosDePrueba.Jefe });
        await c.Db.SaveChangesAsync();

        async Task<CloseWarningsDto> AvisosAsync() =>
            (await new GetPeriodCloseCheckQueryHandler(new RevisionDeCierre(c.Db, c.K.C.Reloj)).Handle(new GetPeriodCloseCheckQuery(foto.Year, foto.Month), default)).Value.Warnings;

        var aviso = (await AvisosAsync()).UnadjustedCounts.Should().ContainSingle().Which;
        aviso.CountPublicId.Should().Be(conteo);
        aviso.Lines.Should().Be(1);

        var ajuste = (await c.GenerarAjusteAsync(conteo)).Value.Documents.Single().DocumentPublicId;
        var enAprobacion = await AvisosAsync();
        enAprobacion.UnadjustedCounts.Should().BeEmpty("su ajuste ya existe");
        enAprobacion.PendingApproval.Should().Be(1, "y avisa como documento en aprobación");
        (await c.DecidirAsync(ajuste, ConteosDePrueba.Aprobador, ApprovalDecisionKind.Approve)).IsSuccess.Should().BeTrue();
        var aprobado = await AvisosAsync();
        aprobado.UnadjustedCounts.Should().BeEmpty();
        aprobado.PendingApproval.Should().Be(0);
    }

    [Fact]
    public async Task Un_conteo_cerrado_sin_diferencias_no_avisa()
    {
        var c = await ConteosDePrueba.CrearAsync();
        await c.EntradaAsync(c.K.P1, 10m, 1_000m);
        var conteo = await c.CerradoAsync((c.K.P1, 10m));
        var foto = c.Documento(conteo).OperationDate;
        c.Db.InventorySetups.Add(new InventorySetup { StartDate = new DateOnly(foto.Year, foto.Month, 1), StartedAt = DateTime.UtcNow, StartedByUserId = ConteosDePrueba.Jefe });
        await c.Db.SaveChangesAsync();

        var r = await new GetPeriodCloseCheckQueryHandler(new RevisionDeCierre(c.Db, c.K.C.Reloj)).Handle(new GetPeriodCloseCheckQuery(foto.Year, foto.Month), default);

        r.Value.Warnings.UnadjustedCounts.Should().BeEmpty();
    }
}
