using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Application.Tests.Accounting.Documents;

/// <summary>
/// 2026-12-02 (pedido del dueño): la lista de comprobantes con más filtros, orden por cualquier columna y Excel con lo mismo; la descripción
/// obligatoria al digitar; los períodos abiertos que la ventana usa para avisar la fecha; y los saldos informativos de la línea que se digita
/// (cuenta, tercero, documento cruce y centro a la fecha, por naturaleza), los terceros con saldo y los documentos cruce de un tercero.
/// </summary>
public class ListaYSaldosDeComprobantesTests
{
    private sealed class Escenario
    {
        public ContabilidadTestData D { get; } = new();
        public ChartOfAccount Cartera { get; }
        public ChartOfAccount Ingreso { get; }
        public Person Bob { get; }
        public AccountingDocument VentaAna { get; }
        public AccountingDocument AbonoAna { get; }
        public AccountingDocument VentaBob { get; }
        public AccountingDocument Varios { get; }

        public Escenario()
        {
            Cartera = D.Cuenta("13050501", tercero: true, cruce: true, centro: true);
            Ingreso = D.Cuenta("41350501", AccountNature.Credit);
            Bob = new Person { FirstName = "Bob", LastName = "Segundo", TaxId = "1000000002", Status = "A", CreatedBy = "test" };
            D.Db.People.Add(Bob);
            D.Db.SaveChanges();

            VentaAna = Contabilizar(new DateOnly(2026, 3, 2), "Venta a Ana", [Linea(Cartera, 500m, 0, D.Tercero, "001"), Linea(Ingreso, 0, 500m, null, null)]);
            AbonoAna = Contabilizar(new DateOnly(2026, 3, 9), "Abono de Ana", [Linea(Ingreso, 120m, 0, null, null), Linea(Cartera, 0, 120m, D.Tercero, "001")]);
            VentaBob = Contabilizar(new DateOnly(2026, 3, 10), "Venta a Bob", [Linea(Cartera, 300m, 0, Bob, "002"), Linea(Ingreso, 0, 300m, null, null)]);
            Varios = Contabilizar(new DateOnly(2026, 3, 12), "Ajuste varios", [Linea(Cartera, 80m, 0, D.Tercero, "003"), Linea(Cartera, 0, 80m, Bob, "002")]);
        }

        private PostingLine Linea(ChartOfAccount cuenta, decimal debito, decimal credito, Person? tercero, string? cruce) => new()
        {
            AccountId = cuenta.Id, Debit = debito, Credit = credito, PersonId = tercero?.Id, CrossDocumentType = cruce is null ? null : "FV",
            CrossDocumentNumber = cruce, CostCenterId = cuenta.RequiresCostCenter ? D.Centro.Id : null, Detail = "x",
        };

        private AccountingDocument Contabilizar(DateOnly fecha, string descripcion, IReadOnlyList<PostingLine> lineas)
        {
            var r = D.Poster.PrepareAsync(new PostingRequest("CG", fecha, descripcion, ContabilidadTestData.Manual(), lineas), CancellationToken.None).GetAwaiter().GetResult();
            r.IsSuccess.Should().BeTrue(r.Error.Message);
            D.Db.SaveChanges();
            return r.Value;
        }

        public async Task<IReadOnlyList<ComprobanteResumenDto>> Lista(ListDocumentsQuery q)
        {
            var r = await new ListDocumentsQueryHandler(D.Db, D.Alcance).Handle(q, CancellationToken.None);
            r.IsSuccess.Should().BeTrue(r.Error.Message);
            return r.Value.Items;
        }
    }

    [Fact]
    public async Task La_descripcion_es_obligatoria_al_digitar_pero_no_para_un_modulo()
    {
        var d = new ContabilidadTestData();
        var caja = d.Cuenta("110505");
        var ingreso = d.Cuenta("413505", AccountNature.Credit);
        var lineas = new[] { PostingLine.Debito(caja.Id, 100m), PostingLine.Credito(ingreso.Id, 100m) };

        var manual = await d.Poster.PrepareAsync(new PostingRequest("CG", ContabilidadTestData.Marzo15, "  ", ContabilidadTestData.Manual(), lineas), CancellationToken.None);
        manual.Error.Code.Should().Be(AccountingErrors.DescriptionRequired.Code);

        var nomina = await d.Poster.PrepareAsync(new PostingRequest("NM", ContabilidadTestData.Marzo15, "", ContabilidadTestData.Nomina(), lineas), CancellationToken.None);
        nomina.IsSuccess.Should().BeTrue(nomina.Error.Message);
    }

    [Fact]
    public async Task Los_ajustes_de_digitacion_traen_los_periodos_abiertos_y_el_dia_de_hoy()
    {
        var d = new ContabilidadTestData();

        var r = await new GetVoucherEntrySettingsQueryHandler(d.Db, d.Alcance, d.Clock).Handle(new GetVoucherEntrySettingsQuery(), CancellationToken.None);

        r.Value.Today.Should().Be(ContabilidadTestData.Hoy);
        r.Value.OpenPeriods.Should().Equal(new PeriodoAbiertoDto(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)), new PeriodoAbiertoDto(new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30)));
    }

    [Fact]
    public async Task La_lista_filtra_por_tercero_cuenta_texto_valor_y_documento_cruce()
    {
        var e = new Escenario();

        (await e.Lista(new ListDocumentsQuery(Person: e.Bob.PublicId))).Select(x => x.PublicId).Should().BeEquivalentTo([e.VentaBob.PublicId, e.Varios.PublicId]);
        (await e.Lista(new ListDocumentsQuery(Account: "1305"))).Should().HaveCount(4);
        (await e.Lista(new ListDocumentsQuery(Text: "ABONO"))).Single().PublicId.Should().Be(e.AbonoAna.PublicId);
        (await e.Lista(new ListDocumentsQuery(AmountFrom: 100m, AmountTo: 400m))).Select(x => x.PublicId).Should().BeEquivalentTo([e.AbonoAna.PublicId, e.VentaBob.PublicId]);
        (await e.Lista(new ListDocumentsQuery(CrossDocument: "003"))).Single().PublicId.Should().Be(e.Varios.PublicId);
        (await e.Lista(new ListDocumentsQuery(Number: e.AbonoAna.Number, NumberTo: e.VentaBob.Number))).Should().HaveCount(2);
    }

    [Fact]
    public async Task La_lista_ordena_por_la_columna_pedida_y_dice_el_tercero()
    {
        var e = new Escenario();

        var porValor = await e.Lista(new ListDocumentsQuery(SortBy: "debit", SortDescending: true));
        porValor.Select(x => x.TotalDebit).Should().Equal(500m, 300m, 120m, 80m);

        var porFecha = await e.Lista(new ListDocumentsQuery(SortBy: "date"));
        porFecha.First().PublicId.Should().Be(e.VentaAna.PublicId);

        porValor.Single(x => x.PublicId == e.VentaAna.PublicId).ThirdParty.Should().Contain("1000000001");
        porValor.Single(x => x.PublicId == e.Varios.PublicId).ThirdParty.Should().Be("2 terceros");
        porValor.Should().OnlyContain(x => x.VoucherTypeName == "Comprobante general");
    }

    [Fact]
    public void Un_orden_desconocido_se_rechaza()
    {
        new ListDocumentsQueryValidator().Validate(new ListDocumentsQuery(SortBy: "inventado")).IsValid.Should().BeFalse();
        new ListDocumentsQueryValidator().Validate(new ListDocumentsQuery(SortBy: "postedAt", SortDescending: true)).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task El_excel_lleva_los_mismos_filtros_y_el_total()
    {
        var e = new Escenario();

        var r = await new ExportDocumentListQueryHandler(e.D.Db, e.D.Alcance).Handle(new ExportDocumentListQuery(new ListDocumentsQuery(Person: e.Bob.PublicId)), CancellationToken.None);

        r.IsSuccess.Should().BeTrue();
        r.Value.Filas.Should().HaveCount(2);
        r.Value.Totales!.Valores[9].Should().Be(380m);
    }

    [Fact]
    public async Task Los_saldos_de_la_linea_van_por_naturaleza_y_por_cada_dimension()
    {
        var e = new Escenario();
        var handler = new EntryBalancesQueryHandler(e.D.Db, e.D.Alcance, e.D.Clock);

        var r = await handler.Handle(new EntryBalancesQuery(e.Cartera.PublicId, new DateOnly(2026, 3, 20), e.D.Tercero.PublicId, "FV", "001", e.D.Centro.PublicId), CancellationToken.None);

        r.IsSuccess.Should().BeTrue(r.Error.Message);
        r.Value.Nature.Should().Be("Debit");
        r.Value.Account.Should().Be(500m - 120m + 300m + 80m - 80m);
        r.Value.ThirdParty.Should().Be(500m - 120m + 80m);
        r.Value.CrossDocument.Should().Be(380m);
        r.Value.CostCenter.Should().Be(680m);

        // Antes del abono, el saldo es el de la venta: el corte es la fecha del comprobante.
        var antes = await handler.Handle(new EntryBalancesQuery(e.Cartera.PublicId, new DateOnly(2026, 3, 5), e.D.Tercero.PublicId), CancellationToken.None);
        antes.Value.ThirdParty.Should().Be(500m);

        // La cuenta crédito lo dice en positivo.
        (await handler.Handle(new EntryBalancesQuery(e.Ingreso.PublicId, new DateOnly(2026, 3, 20)), CancellationToken.None)).Value.Account.Should().Be(680m);
    }

    [Fact]
    public async Task Los_terceros_con_saldo_van_del_mayor_al_menor_y_se_buscan()
    {
        var e = new Escenario();
        var handler = new EntryThirdPartiesQueryHandler(e.D.Db, e.D.Alcance, e.D.Clock);

        var todos = await handler.Handle(new EntryThirdPartiesQuery(e.Cartera.PublicId, new DateOnly(2026, 3, 20)), CancellationToken.None);
        todos.Value.Items.Select(t => (t.TaxId, t.Balance)).Should().Equal(("1000000001", 460m), ("1000000002", 220m));

        var bob = await handler.Handle(new EntryThirdPartiesQuery(e.Cartera.PublicId, new DateOnly(2026, 3, 20), "segundo"), CancellationToken.None);
        bob.Value.Items.Single().TaxId.Should().Be("1000000002");
    }

    [Fact]
    public async Task Los_documentos_cruce_del_tercero_salen_del_ultimo_al_primero_con_su_saldo()
    {
        var e = new Escenario();
        var handler = new EntryCrossDocumentsQueryHandler(e.D.Db, e.D.Alcance, e.D.Clock);

        var r = await handler.Handle(new EntryCrossDocumentsQuery(e.Cartera.PublicId, e.D.Tercero.PublicId, new DateOnly(2026, 3, 20)), CancellationToken.None);

        r.Value.Select(x => (x.Number, x.Balance)).Should().Equal(("003", 80m), ("001", 380m));
        r.Value[1].FirstMovement.Should().Be(new DateOnly(2026, 3, 2));
    }
}
