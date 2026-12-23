using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Budgets;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Interfaces.Audit;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Files;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Security;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Identity.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Accounting.Budgets;

/// <summary>
/// Feature 042, P1: guardar sólo lo que cambió sin pisar a otra persona, y cargar el presupuesto desde un archivo (revisar no guarda, un error impide
/// cargar, actualizar conserva lo demás y reemplazar lo retira).
/// </summary>
public class PresupuestoFlexibleTests
{
    private sealed class Escenario
    {
        public ContabilidadTestData D { get; } = new();
        public ITabularFileReader Lector { get; } = Substitute.For<ITabularFileReader>();
        public AccountingAuditEmitter Emisor { get; }
        public ChartOfAccount Gasto { get; }
        public ChartOfAccount Otro { get; }

        public Escenario()
        {
            Emisor = new AccountingAuditEmitter(Substitute.For<IAuditAppendOnlyWriter>(), D.User, D.Clock, NullLogger<AccountingAuditEmitter>.Instance, CooperativaDePrueba.Actual);
            Gasto = D.Cuenta("5105061");
            Otro = D.Cuenta("5105062");
        }

        public Task<Result<BudgetDto>> GuardarAsync(string revision, string? motivo, params BudgetLineInput[] cambios) =>
            new SaveBudgetLinesCommandHandler(D.Db, D.Alcance, D.Clock, D.User, Emisor, PresupuestoDePrueba.Guarda(D)).Handle(new SaveBudgetLinesCommand(2026, revision, cambios, motivo), default);

        public Task<Result<BudgetDto>> AprobarAsync(string? revision = null) =>
            new ApproveBudgetCommandHandler(D.Db, D.Alcance, D.Clock, D.User, Emisor, PresupuestoDePrueba.Guarda(D)).Handle(new ApproveBudgetCommand(2026, revision), default);

        public async Task<BudgetDto> LeerAsync() => (await new GetBudgetQueryHandler(D.Db, D.Alcance).Handle(new GetBudgetQuery(2026, null), default)).Value;

        public static BudgetLineInput Linea(ChartOfAccount cuenta, decimal enero, Guid? sucursal = null) =>
            new(cuenta.PublicId, sucursal, null, [enero, .. new decimal[11]]);

        public void Archivo(params Dictionary<string, string?>[] filas)
        {
            var columnas = PlantillaDePresupuesto.Definicion.Hojas[0].Columnas.Select(c => c.Nombre).ToArray();
            var tabla = new TablaLeida(columnas, filas.Select((f, i) => new FilaLeida(i + 2, columnas.Select(c => f.GetValueOrDefault(c)).ToArray())).ToList(), "xlsx");
            Lector.LeerHojaAsync(Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Success(tabla)));
        }

        public async Task<Result<ImportResultDto>> CargarAsync(ModoDeImportacion modo, bool reemplazar = false, string? revision = null, string motivo = "", int anio = 2026)
        {
            var permisos = Substitute.For<ICurrentUserPermissions>();
            permisos.EsMaestroGlobal.Returns(true);
            var servicios = new ServiceCollection().AddSingleton(Substitute.For<IAuditService>()).BuildServiceProvider();
            var r = await new ImportBudgetCommandHandler(D.Db, new EjecutorDeImportacion(D.Db, Lector, permisos, servicios), D.Alcance, D.Clock, D.User, Emisor, PresupuestoDePrueba.Guarda(D))
                .Handle(new ImportBudgetCommand(modo, new ArchivoDeImportacion("presupuesto.xlsx", [1, 2, 3]), anio, reemplazar, revision, motivo), default);
            D.Db.ChangeTracker.Clear();
            return r;
        }
    }

    private static Dictionary<string, string?> Fila(string cuenta, params (string Columna, string? Valor)[] celdas)
    {
        var fila = new Dictionary<string, string?> { ["cuenta"] = cuenta };
        foreach (var (columna, valor) in celdas) fila[columna] = valor;
        return fila;
    }

    // ---------------------------------------------------------------------------------- guardar sólo cambios --

    [Fact]
    public async Task Guardar_cambios_solo_toca_las_filas_enviadas_y_la_que_queda_en_cero_se_retira()
    {
        var e = new Escenario();
        var creado = await e.GuardarAsync(RevisionDePresupuesto.SinPresupuesto, null, Escenario.Linea(e.Gasto, 100m), Escenario.Linea(e.Otro, 50m));
        creado.IsSuccess.Should().BeTrue(creado.Error?.Message);
        creado.Value.Status.Should().Be("Draft");

        var r = await e.GuardarAsync(creado.Value.Revision, null, Escenario.Linea(e.Gasto, 120m));
        r.Value.Lines.Select(l => (l.AccountCode, l.Amounts[0])).Should().BeEquivalentTo([("5105061", 120m), ("5105062", 50m)]);

        var sinOtro = await e.GuardarAsync(r.Value.Revision, null, Escenario.Linea(e.Otro, 0m));
        sinOtro.Value.Lines.Should().ContainSingle().Which.AccountCode.Should().Be("5105061");
    }

    [Fact]
    public async Task Si_otra_persona_guardo_despues_de_leer_no_se_guarda_y_se_dice_quien_fue()
    {
        var e = new Escenario();
        var leida = (await e.GuardarAsync("0.0", null, Escenario.Linea(e.Gasto, 100m))).Value.Revision;
        (await e.GuardarAsync(leida, null, Escenario.Linea(e.Otro, 50m))).IsSuccess.Should().BeTrue();

        var tarde = await e.GuardarAsync(leida, null, Escenario.Linea(e.Gasto, 999m));

        tarde.IsFailure.Should().BeTrue();
        tarde.Error.Code.Should().Be("Concurrency.BudgetChanged", "el prefijo Concurrency responde 409");
        var ahora = await e.LeerAsync();
        ahora.Lines.Single(l => l.AccountCode == "5105061").Amounts[0].Should().Be(100m);
        ahora.Lines.Should().HaveCount(2, "lo de la otra persona sigue ahí");
        (await e.AprobarAsync(leida)).Error.Code.Should().Be("Concurrency.BudgetChanged", "tampoco se aprueba algo distinto de lo que se vio");
    }

    [Fact]
    public async Task Guardar_sobre_un_aprobado_pide_motivo_y_la_version_nueva_conserva_el_origen_de_lo_que_no_cambio()
    {
        var e = new Escenario();
        e.Archivo(Fila("5105061", ("enero", "100")), Fila("5105062", ("enero", "50")));
        (await e.CargarAsync(ModoDeImportacion.Apply, revision: "0.0")).IsSuccess.Should().BeTrue();
        var aprobado = (await e.AprobarAsync()).Value;

        (await e.GuardarAsync(aprobado.Revision, null, Escenario.Linea(e.Gasto, 130m))).Error.Code.Should().Be("Accounting.Budget.ReasonRequired");
        var r = await e.GuardarAsync(aprobado.Revision, "Aumento aprobado", Escenario.Linea(e.Gasto, 130m));

        r.Value.Version.Should().Be(2);
        r.Value.Lines.Select(l => (l.AccountCode, l.Origin)).Should().BeEquivalentTo([("5105061", "Typed"), ("5105062", "File")]);
    }

    [Fact]
    public async Task Una_cuenta_con_linea_de_empresa_y_de_sucursal_se_avisa_y_dos_sucursales_distintas_no()
    {
        var e = new Escenario();
        var r = await e.GuardarAsync("0.0", null,
            Escenario.Linea(e.Gasto, 100m), Escenario.Linea(e.Gasto, 40m, e.D.Norte.PublicId),
            Escenario.Linea(e.Otro, 10m, e.D.Norte.PublicId), Escenario.Linea(e.Otro, 20m, e.D.Principal.PublicId));

        r.Value.OverlappedAccounts.Should().Equal("5105061");
    }

    [Fact]
    public void Un_centro_de_toda_la_empresa_y_una_sucursal_sin_centro_tambien_se_cruzan()
    {
        AlcancesCruzados.SeCruzan((1, null), (null, 7)).Should().BeTrue("lo movido en la sucursal 1 y el centro 7 cae en las dos");
        AlcancesCruzados.SeCruzan((1, 7), (1, 8)).Should().BeFalse();
        AlcancesCruzados.SeCruzan((1, 7), (2, 7)).Should().BeFalse();
    }

    // ------------------------------------------------------------------------------------------------ archivo --

    [Fact]
    public async Task Revisar_no_guarda_y_dice_que_cambia_y_cargar_actualiza_solo_lo_del_archivo()
    {
        var e = new Escenario();
        await e.GuardarAsync("0.0", null, Escenario.Linea(e.Gasto, 100m), Escenario.Linea(e.Otro, 50m));
        e.Archivo(Fila("5105061", ("total", "1000")));

        var revision = await e.CargarAsync(ModoDeImportacion.Review);
        revision.Value.Valid.Should().BeTrue(string.Join(" | ", revision.Value.Errors.Select(x => x.Message)));
        var linea = ((List<LineaDePresupuestoRevisadaDto>)revision.Value.Extra[ImportBudgetCommandHandler.ExtraLineas]!).Should().ContainSingle().Which;
        (linea.Status, linea.Before, linea.After).Should().Be(("Changed", 100m, 1000m));
        revision.Value.Extra[ImportBudgetCommandHandler.ExtraAntes].Should().Be(150m);
        revision.Value.Extra[ImportBudgetCommandHandler.ExtraDespues].Should().Be(1050m);
        (await e.LeerAsync()).Lines.Sum(l => l.Total).Should().Be(150m, "revisar no guarda");

        var leida = (string)revision.Value.Extra[ImportBudgetCommandHandler.ExtraRevision]!;
        (await e.CargarAsync(ModoDeImportacion.Apply, revision: leida)).IsSuccess.Should().BeTrue();
        var queda = await e.LeerAsync();
        var gasto = queda.Lines.Single(l => l.AccountCode == "5105061");
        gasto.Total.Should().Be(1000m);
        gasto.Amounts[0].Should().Be(83m, "1000 / 12 a pesos");
        gasto.Amounts[11].Should().Be(87m, "la diferencia va a diciembre");
        queda.Lines.Single(l => l.AccountCode == "5105062").Total.Should().Be(50m, "lo que no viene en el archivo queda igual");
    }

    [Fact]
    public async Task Reemplazar_todo_retira_lo_que_no_viene_y_lo_muestra_antes()
    {
        var e = new Escenario();
        await e.GuardarAsync("0.0", null, Escenario.Linea(e.Gasto, 100m), Escenario.Linea(e.Otro, 50m));
        e.Archivo(Fila("5105061", ("enero", "100")));

        var revision = await e.CargarAsync(ModoDeImportacion.Review, reemplazar: true);
        ((List<LineaDePresupuestoRevisadaDto>)revision.Value.Extra[ImportBudgetCommandHandler.ExtraLineas]!).Select(l => (l.Row, l.Account, l.Status))
            .Should().Equal((2, "5105061", "Unchanged"), (null, "5105062", "Retired"));

        await e.CargarAsync(ModoDeImportacion.Apply, reemplazar: true, revision: (string)revision.Value.Extra[ImportBudgetCommandHandler.ExtraRevision]!);
        (await e.LeerAsync()).Lines.Should().ContainSingle().Which.AccountCode.Should().Be("5105061");
    }

    [Fact]
    public async Task Reemplazar_todo_no_retira_ni_muestra_lo_de_una_sucursal_que_el_usuario_no_ve()
    {
        var e = new Escenario();
        await e.GuardarAsync("0.0", null, Escenario.Linea(e.Gasto, 100m, e.D.Principal.PublicId), Escenario.Linea(e.Otro, 50m, e.D.Norte.PublicId));
        e.D.RestringirA(e.D.Norte);
        e.Archivo(Fila("5105062", ("sucursal", "Norte"), ("enero", "70")));

        var revision = await e.CargarAsync(ModoDeImportacion.Review, reemplazar: true);
        ((List<LineaDePresupuestoRevisadaDto>)revision.Value.Extra[ImportBudgetCommandHandler.ExtraLineas]!).Should().ContainSingle();
        (await e.CargarAsync(ModoDeImportacion.Apply, reemplazar: true, revision: (string)revision.Value.Extra[ImportBudgetCommandHandler.ExtraRevision]!)).IsSuccess.Should().BeTrue();

        (await e.D.Db.BudgetLines.Where(l => !l.IsDeleted).Select(l => l.Amount).ToListAsync()).Should().BeEquivalentTo([100m, 70m]);
    }

    [Fact]
    public async Task Cada_error_dice_su_fila_y_columna_y_uno_solo_impide_cargar()
    {
        var e = new Escenario();
        e.D.Cuenta("510506", movimiento: false);
        e.Archivo(
            Fila("5105061", ("enero", "1.234")),
            Fila("5105061", ("enero", "10,5")),
            Fila("5105061", ("enero", "-5")),
            Fila("9999", ("enero", "5")),
            Fila("510506", ("enero", "5")),
            Fila("5105061", ("enero", "5"), ("total", "60")),
            Fila("5105061"),
            Fila("5105061", ("enero", "5"), ("sucursal", "No existe")),
            Fila("5105062", ("enero", "5")),
            Fila("5105062", ("febrero", "5")));

        var r = await e.CargarAsync(ModoDeImportacion.Review);

        r.Value.Errors.Select(x => (x.Row, x.Column)).Should().Equal(
            (2, "enero"), (3, "enero"), (4, "enero"), (5, "cuenta"), (6, "cuenta"), (7, "total"), (8, "total"), (9, "sucursal"), (11, "cuenta"));
        var carga = await e.CargarAsync(ModoDeImportacion.Apply, revision: "0.0");
        carga.IsFailure.Should().BeTrue();
        (await e.D.Db.Budgets.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Si_alguien_guardo_despues_de_revisar_no_se_carga()
    {
        var e = new Escenario();
        e.Archivo(Fila("5105061", ("enero", "100")));
        await e.CargarAsync(ModoDeImportacion.Review);
        await e.GuardarAsync("0.0", null, Escenario.Linea(e.Otro, 50m));

        (await e.CargarAsync(ModoDeImportacion.Apply, revision: "0.0")).IsFailure.Should().BeTrue();
        (await e.LeerAsync()).Lines.Should().ContainSingle().Which.AccountCode.Should().Be("5105062");
    }

    [Fact]
    public async Task Sobre_un_aprobado_la_revision_pide_motivo_sin_el_no_carga_y_con_el_crea_version()
    {
        var e = new Escenario();
        await e.GuardarAsync("0.0", null, Escenario.Linea(e.Gasto, 100m));
        var revision = (await e.AprobarAsync()).Value.Revision;
        e.Archivo(Fila("5105061", ("enero", "200")));

        (await e.CargarAsync(ModoDeImportacion.Review)).Value.RequiresReason.Should().BeTrue();
        (await e.CargarAsync(ModoDeImportacion.Apply, revision: revision)).IsFailure.Should().BeTrue();
        (await e.LeerAsync()).Version.Should().Be(1);
        (await e.CargarAsync(ModoDeImportacion.Apply, revision: revision, motivo: "Ajuste del consejo")).IsSuccess.Should().BeTrue();
        var queda = await e.LeerAsync();
        (queda.Version, queda.Status, queda.ChangeReason, queda.Lines[0].Total).Should().Be((2, "Approved", "Ajuste del consejo", 200m));
    }

    [Fact]
    public async Task Un_archivo_igual_a_lo_guardado_no_crea_version_y_un_ejercicio_que_no_existe_se_dice()
    {
        var e = new Escenario();
        await e.GuardarAsync("0.0", null, Escenario.Linea(e.Gasto, 100m));
        e.Archivo(Fila("5105061", ("enero", "100")));

        (await e.CargarAsync(ModoDeImportacion.Review)).Value.Errors.Should().ContainSingle().Which.Code.Should().Be(ImportBudgetCommandHandler.SinCambios);
        (await e.CargarAsync(ModoDeImportacion.Review, anio: 2040)).Value.Errors.Should().ContainSingle().Which.Code.Should().Be("Accounting.Budget.FiscalYearNotFound");
    }

    [Fact]
    public async Task La_plantilla_con_el_presupuesto_trae_lo_que_se_puede_volver_a_subir()
    {
        var e = new Escenario();
        await e.GuardarAsync("0.0", null, Escenario.Linea(e.Gasto, 100m, e.D.Norte.PublicId));
        e.D.Cuenta("1105051");
        var consulta = new DatosDeLaPlantillaDePresupuestoQueryHandler(e.D.Db, e.D.Alcance);

        var datos = (await consulta.Handle(new DatosDeLaPlantillaDePresupuestoQuery(2026, false), default)).Value.De("Datos");
        datos.Should().ContainSingle().Which.Take(4).Should().Equal("5105061", "Norte", null, 100m);
        var cuentas = (await consulta.Handle(new DatosDeLaPlantillaDePresupuestoQuery(2026, true), default)).Value.De("Datos");
        cuentas.Select(f => f[0]).Should().Equal(["5105061", "5105062"], "sólo cuentas de resultado de movimiento");
        cuentas.Should().OnlyContain(f => f.Count == PlantillaDePresupuesto.Definicion.Hojas[0].Columnas.Count);
    }

    // ----------------------------------------------------------------------------------------------- permisos --

    [Fact]
    public async Task Al_nacer_los_permisos_los_recibe_quien_tenia_Manage_y_si_despues_se_quitan_no_vuelven()
    {
        var db = new ContabilidadTestData().Db;
        var manage = new Permission { Resource = "Accounting.Budget", Action = "Manage", Description = "x", CreatedBy = "test" };
        var conManage = new Role { Code = "Presupuesto", Name = "Presupuesto", IsActive = true, CreatedBy = "test" };
        var sinManage = new Role { Code = "Otro", Name = "Otro", IsActive = true, CreatedBy = "test" };
        db.Permissions.Add(manage);
        db.Roles.AddRange(conManage, sinManage);
        await db.SaveChangesAsync();
        db.RolePermissions.Add(new RolePermission { RoleId = conManage.Id, PermissionId = manage.Id, CreatedBy = "test" });
        await db.SaveChangesAsync();

        await AccountingPermissionCatalogSeeder.SeedAsync(db, NullLogger.Instance);

        var heredados = await db.RolePermissions.Include(rp => rp.Permission).Where(rp => rp.PermissionId != manage.Id).ToListAsync();
        heredados.Select(rp => (rp.RoleId, rp.Permission!.Action)).Should().BeEquivalentTo([(conManage.Id, "Import"), (conManage.Id, "Approve")]);

        db.RolePermissions.RemoveRange(heredados);
        await db.SaveChangesAsync();
        await AccountingPermissionCatalogSeeder.SeedAsync(db, NullLogger.Instance);
        (await db.RolePermissions.CountAsync(rp => rp.PermissionId != manage.Id)).Should().Be(0, "lo que un administrador quita no lo devuelve la siembra");
    }
}
