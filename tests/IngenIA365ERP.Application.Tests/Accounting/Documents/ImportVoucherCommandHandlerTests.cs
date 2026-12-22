using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Audit;
using IngenIA365ERP.Application.Common.Interfaces.Files;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using C = IngenIA365ERP.Application.Accounting.Documents.PlantillaDeComprobante.C;

namespace IngenIA365ERP.Application.Tests.Accounting.Documents;

/// <summary>
/// Feature 038: cargar un comprobante manual desde un archivo. Revisar no guarda; un solo error impide cargar; cada error dice su fila y su columna y se
/// ven todos de una vez; lo cargado es un borrador nuevo; y las reglas son las de digitar y contabilizar.
/// </summary>
public class ImportVoucherCommandHandlerTests
{
    private sealed class Escenario
    {
        public ContabilidadTestData D { get; } = new();
        public ITabularFileReader Lector { get; } = Substitute.For<ITabularFileReader>();
        public IAuditService Consola { get; } = Substitute.For<IAuditService>();
        public IAuditAppendOnlyWriter Auditoria { get; } = Substitute.For<IAuditAppendOnlyWriter>();

        public Escenario()
        {
            D.Cuenta("11050501");
            D.Cuenta("51100101");
            Cargado();
        }

        public void Cargado(params AuditLogEntry[] anteriores) =>
            Consola.QueryAsync(Arg.Any<AuditQueryParameters>(), Arg.Any<CancellationToken>())
                .Returns(new PagedList<AuditLogEntry>(anteriores, anteriores.Length, 1, 1));

        public void Archivo(params Dictionary<string, string?>[] filas) => ArchivoCon(PlantillaDeComprobante.Definicion.Hojas[0].Columnas.Select(c => c.Nombre).ToArray(), filas);

        public void ArchivoCon(string[] columnas, params Dictionary<string, string?>[] filas)
        {
            var tabla = new TablaLeida(columnas, filas.Select((f, i) => new FilaLeida(i + 2, columnas.Select(c => f.GetValueOrDefault(c)).ToArray())).ToList(), "xlsx");
            Lector.LeerHojaAsync(Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Success(tabla)));
        }

        public async Task<Result<ImportResultDto>> ImportarAsync(ModoDeImportacion modo = ModoDeImportacion.Review, string tipo = "CG", DateOnly? fecha = null)
        {
            var permisos = Substitute.For<ICurrentUserPermissions>();
            permisos.EsMaestroGlobal.Returns(true);
            var servicios = new ServiceCollection().AddSingleton(Substitute.For<IAuditService>()).BuildServiceProvider();
            var emisor = new AccountingAuditEmitter(Auditoria, D.User, D.Clock, NullLogger<AccountingAuditEmitter>.Instance, CooperativaDePrueba.Actual);
            var r = await new ImportVoucherCommandHandler(D.Db, new EjecutorDeImportacion(D.Db, Lector, permisos, servicios), D.Poster, D.Clock, D.User, D.Alcance,
                    Consola, CooperativaDePrueba.Actual, emisor, NullLogger<ImportVoucherCommandHandler>.Instance)
                .Handle(new ImportVoucherCommand(modo, new ArchivoDeImportacion("comprobante.xlsx", [1, 2, 3]), tipo, fecha ?? ContabilidadTestData.Marzo15, "Nómina de marzo"), default);
            D.Db.ChangeTracker.Clear();
            return r;
        }

        public async Task<List<(int Fila, string Columna, string Codigo)>> ErroresAsync()
        {
            var r = await ImportarAsync();
            r.IsSuccess.Should().BeTrue(r.Error?.Message);
            return r.Value.Errors.Select(e => (e.Row, e.Column, e.Code)).ToList();
        }
    }

    private static Dictionary<string, string?> Fila(string? cuenta, string? debito = null, string? credito = null, params (string Columna, string Valor)[] mas)
    {
        var fila = new Dictionary<string, string?> { [C.Cuenta] = cuenta, [C.Debito] = debito, [C.Credito] = credito };
        foreach (var (columna, valor) in mas) fila[columna] = valor;
        return fila;
    }

    [Fact]
    public async Task Revisar_no_guarda_y_cargar_deja_un_borrador_nuevo_con_todas_sus_lineas()
    {
        var e = new Escenario();
        e.Archivo(
            Fila("51100101", "150000.50", null, (C.Detalle, "Papelería"), (C.Tercero, "1000000001"), (C.Sucursal, "norte"), (C.TipoDocumento, "fv"), (C.NumeroDocumento, "77")),
            Fila("11050501", null, "150000.50"));

        var revision = await e.ImportarAsync();
        revision.Value.Valid.Should().BeTrue(string.Join(" | ", revision.Value.Errors.Select(x => $"{x.Row}/{x.Column}: {x.Message}")));
        revision.Value.Warnings.Should().BeEmpty();
        revision.Value.Extra[ImportVoucherCommandHandler.ExtraDebitos].Should().Be(150000.50m);
        ((List<LineaRevisadaDto>)revision.Value.Extra[ImportVoucherCommandHandler.ExtraLineas]!)[0]
            .Should().Be(new LineaRevisadaDto(2, "51100101", "Cuenta 51100101", "Ana Prueba", 150000.50m, null, "Papelería", "Ok"));
        (await e.D.Db.AccountingDocuments.CountAsync()).Should().Be(0, "revisar no guarda");

        var carga = await e.ImportarAsync(ModoDeImportacion.Apply);
        carga.IsSuccess.Should().BeTrue(carga.Error?.Message);
        carga.Value.Applied.Should().BeTrue();
        var borrador = await e.D.Db.AccountingDocuments.Include(d => d.Lines).SingleAsync();
        borrador.PublicId.Should().Be((Guid)carga.Value.Extra[ImportVoucherCommandHandler.ExtraBorrador]!);
        borrador.Status.Should().Be(DocumentStatus.Draft);
        borrador.Number.Should().BeNull();
        borrador.Description.Should().Be("Nómina de marzo");
        borrador.TotalDebit.Should().Be(150000.50m);
        var primera = borrador.Lines.OrderBy(l => l.LineNumber).First();
        primera.PersonId.Should().Be(e.D.Tercero.Id);
        primera.BranchId.Should().Be(e.D.Norte.Id);
        primera.CrossDocumentNumber.Should().Be("77");
        primera.CrossDocumentTypeId.Should().NotBeNull();
        borrador.Lines.Should().HaveCount(2).And.OnlyContain(l => !l.IsPosted);
        await e.Auditoria.Received(1).AppendAsync(Arg.Is<AuditEventDocument>(a => a.Action == "Accounting.Vouchers.Imported"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cargar_dos_veces_crea_dos_borradores_y_no_toca_el_primero()
    {
        var e = new Escenario();
        e.Archivo(Fila("51100101", "100"), Fila("11050501", null, "100"));
        await e.ImportarAsync(ModoDeImportacion.Apply);
        await e.ImportarAsync(ModoDeImportacion.Apply);
        (await e.D.Db.AccountingDocuments.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task Todos_los_errores_de_una_fila_se_ven_de_una_vez_y_sin_repetirse()
    {
        var e = new Escenario();
        e.D.Cuenta("13050501", tercero: true, cruce: true);
        e.Archivo(
            Fila("99999999", "100", null, (C.Tercero, "555"), (C.Sucursal, "Luna"), (C.CentroCosto, "77")),
            Fila("13050501", null, "100"));

        (await e.ErroresAsync()).Should().BeEquivalentTo(new[]
        {
            (2, C.Cuenta, "Accounting.Line.AccountNotFound"), (2, C.Tercero, "Accounting.Line.ThirdPartyInvalid"),
            (2, C.Sucursal, "Accounting.Line.BranchInvalid"), (2, C.CentroCosto, "Accounting.Line.CostCenterInvalid"),
            (3, C.Tercero, "Accounting.Line.ThirdPartyRequired"), (3, C.TipoDocumento, "Accounting.Line.CrossDocumentRequired"),
        });
    }

    [Theory]
    [InlineData("1.234", C.Debito, ImportErrors.CellFormat)]
    [InlineData("1.000", C.Debito, ImportErrors.CellFormat)]
    [InlineData("1,234,567.89", C.Debito, ImportErrors.CellFormat)]
    [InlineData("abc", C.Debito, ImportErrors.CellFormat)]
    [InlineData("10.0055", C.Debito, ImportErrors.CellFormat)]
    [InlineData("-100", C.Debito, "Accounting.Line.AmountInvalid")]
    public async Task Un_importe_que_no_es_claro_se_rechaza_sin_adivinar_y_una_sola_vez(string importe, string columna, string codigo)
    {
        var e = new Escenario();
        e.Archivo(Fila("51100101", importe), Fila("11050501", null, "100"));
        (await e.ErroresAsync()).Should().Equal([(2, columna, codigo)], "ni el cuadre ni la regla repiten lo ilegible");
    }

    [Fact]
    public async Task Debito_y_credito_a_la_vez_o_ninguno_es_error()
    {
        var e = new Escenario();
        e.Archivo(Fila("51100101", "100", "100"), Fila("11050501"), Fila(null, "5", null), Fila("11050501", null, "5"));
        (await e.ErroresAsync()).Should().Contain((2, C.Debito, "Accounting.Line.AmountInvalid")).And.Contain((3, C.Debito, "Accounting.Line.AmountInvalid"))
            .And.ContainSingle(x => x.Fila == 4 && x.Columna == C.Cuenta);
    }

    [Fact]
    public async Task La_cuenta_debe_ser_de_movimiento_activa_y_de_Contabilidad()
    {
        var e = new Escenario();
        e.D.Cuenta("110505", movimiento: false);
        e.D.Cuenta("11050502", activa: false);
        e.D.Cuenta("11050503", modulos: AccountingModules.Payroll);
        e.Archivo(Fila("110505", "10"), Fila("11050502", "10"), Fila("11050503", null, "20"));
        (await e.ErroresAsync()).Should().BeEquivalentTo(new[]
        {
            (2, C.Cuenta, "Accounting.Line.AccountNotMovement"), (3, C.Cuenta, "Accounting.Line.AccountInactive"), (4, C.Cuenta, "Accounting.Line.AccountNotEnabledForModule"),
        });
    }

    [Fact]
    public async Task Descuadrado_no_se_carga_y_no_queda_nada()
    {
        var e = new Escenario();
        e.Archivo(Fila("51100101", "100"), Fila("11050501", null, "99.99"));
        (await e.ErroresAsync()).Should().Equal((0, C.Debito, "Accounting.Document.Unbalanced"));

        var carga = await e.ImportarAsync(ModoDeImportacion.Apply);
        carga.IsFailure.Should().BeTrue();
        carga.Error.Code.Should().Be(ImportErrors.InvalidCode);
        (await e.D.Db.AccountingDocuments.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task El_tipo_debe_ser_manual_y_el_periodo_abierto()
    {
        var e = new Escenario();
        e.Archivo(Fila("51100101", "100"), Fila("11050501", null, "100"));
        (await e.ImportarAsync(tipo: "NM")).Value.Errors.Should().ContainSingle().Which.Column.Should().Be("tipo");
        (await e.ImportarAsync(tipo: "AP")).Value.Errors.Should().ContainSingle().Which.Column.Should().Be("tipo");
        (await e.ImportarAsync(tipo: "ZZ")).Value.Errors.Should().ContainSingle().Which.Column.Should().Be("tipo");
        (await e.ImportarAsync(fecha: new DateOnly(2026, 2, 10))).Value.Errors.Should().ContainSingle().Which.Column.Should().Be("fecha");
        (await e.ImportarAsync(fecha: new DateOnly(2026, 3, 25))).Value.Errors.Should().ContainSingle().Which.Column.Should().Be("fecha");
        (await e.ImportarAsync(ModoDeImportacion.Apply, tipo: "NM")).IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Una_sucursal_que_no_es_de_quien_carga_es_error()
    {
        var e = new Escenario();
        e.D.RestringirA(e.D.Norte);
        e.Archivo(Fila("51100101", "100", null, (C.Sucursal, "Principal")), Fila("11050501", null, "100"));
        (await e.ErroresAsync()).Should().Equal((2, C.Sucursal, "Accounting.Line.BranchOutOfScope"));
    }

    [Fact]
    public async Task El_numero_de_dos_personas_pide_el_tipo_de_documento()
    {
        var e = new Escenario();
        e.D.Db.People.AddRange(
            new Person { FirstName = "Luis", LastName = "Uno", TaxId = "700", IdType = "C", Status = "A", CreatedBy = "test" },
            new Person { FirstName = "Luz", LastName = "Dos", TaxId = "700", IdType = "CE", Status = "A", CreatedBy = "test" });
        e.D.Db.SaveChanges();

        e.Archivo(Fila("51100101", "100", null, (C.Tercero, "700")), Fila("11050501", null, "100"));
        (await e.ErroresAsync()).Should().Equal((2, C.Tercero, "Person.DocumentAmbiguous"));

        e.Archivo(Fila("51100101", "100", null, (C.Tercero, "700"), (C.TipoTercero, "CE")), Fila("11050501", null, "100"));
        (await e.ErroresAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Menos_de_dos_lineas_o_mas_del_tope_no_se_carga()
    {
        var e = new Escenario();
        e.Archivo(Fila("51100101", "100"));
        (await e.ErroresAsync()).Should().Equal((0, C.Cuenta, "Accounting.Document.TooFewLines"));

        e.Archivo(Enumerable.Repeat(Fila("51100101", "100"), PlantillaDeComprobante.MaximoDeLineas + 1).ToArray());
        (await e.ErroresAsync()).Should().Equal((0, C.Cuenta, ImportVoucherCommandHandler.DemasiadasLineas));
    }

    [Fact]
    public async Task Sin_la_columna_del_credito_se_dice_cual_falta()
    {
        var e = new Escenario();
        e.ArchivoCon([C.Cuenta, C.Debito], Fila("51100101", "100"), Fila("11050501", "100"));
        (await e.ErroresAsync()).Should().Contain(x => x.Fila == 0 && x.Columna == C.Credito);
    }

    [Fact]
    public async Task El_mismo_archivo_ya_cargado_avisa_con_fecha_y_usuario_y_no_impide()
    {
        var e = new Escenario();
        e.Cargado(new AuditLogEntry("1", null, null, "contadora@demo", EjecutorDeImportacion.EventoAplicada, PlantillaDeComprobante.Clave, null, null, null, null, null, null, null, 0,
            new DateTime(2026, 3, 19, 2, 30, 0, DateTimeKind.Utc)));
        e.Archivo(Fila("51100101", "100"), Fila("11050501", null, "100"));

        var r = await e.ImportarAsync();
        r.Value.Valid.Should().BeTrue();
        r.Value.Warnings.Should().ContainSingle().Which.Message.Should().Contain("18/03/2026 21:30").And.Contain("contadora@demo");
        await e.Consola.Received(1).QueryAsync(Arg.Is<AuditQueryParameters>(q => q.TenantId == CooperativaDePrueba.Actual.TenantId && q.EntityId == r.Value.FileSha256), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Si_no_se_puede_saber_si_es_repetido_se_dice()
    {
        var e = new Escenario();
        e.Consola.QueryAsync(Arg.Any<AuditQueryParameters>(), Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException());
        e.Archivo(Fila("51100101", "100"), Fila("11050501", null, "100"));
        (await e.ImportarAsync()).Value.Warnings.Should().ContainSingle().Which.Code.Should().Be(ImportVoucherCommandHandler.AvisoSinHistorial);
    }

    [Fact]
    public void El_validador_pide_tipo_fecha_y_descripcion() =>
        new ImportVoucherCommandValidator().Validate(new ImportVoucherCommand(ModoDeImportacion.Review, new ArchivoDeImportacion("a.xlsx", [1]), "", null, " "))
            .Errors.Select(x => x.PropertyName).Should().BeEquivalentTo("VoucherTypeCode", "Date", "Description");
}
