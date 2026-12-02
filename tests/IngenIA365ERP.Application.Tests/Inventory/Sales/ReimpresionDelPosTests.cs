using System.Text;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Interfaces.Notifications;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Interfaces.Storage;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Pos;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing.Transactions;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Inventory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Inventory.Sales;

/// <summary>
/// 2026-12-01 (pedido del dueño): la reimpresión del POS. «Formato DIAN» devuelve la representación gráfica guardada sólo de una venta validada
/// y queda auditado con su formato; la carta puede pedirse como archivo en vez de enlace; y la lista de «Ventas para reimprimir» filtra por
/// varias clases, por quien hizo el documento (su <c>SEC_Users.Id</c>) y por un solo documento, y dice si ya se puede imprimir el formato DIAN.
/// </summary>
public class ReimpresionDelPosTests
{
    private static readonly byte[] PdfDeLaDian = Encoding.ASCII.GetBytes("%PDF-1.7 representación DIAN");

    private static async Task<(VentaElectronicaDePrueba E, Guid Venta)> FacturadaAsync()
    {
        var e = await VentaElectronicaDePrueba.CrearAsync();
        var (venta, r) = await e.FacturaAsync();
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        return (e, venta);
    }

    /// <summary>Deja guardada la representación gráfica de la versión vigente (adjunto y almacén).</summary>
    private static void ConRepresentacion(VentaElectronicaDePrueba e, Guid venta)
    {
        var adjunto = new Attachment
        {
            TenantId = 1, OwnerEntityType = "ElectronicDocument", OwnerEntityPublicId = e.Electronico(venta).PublicId, FileName = "dian.pdf",
            ContentType = "application/pdf", SizeBytes = PdfDeLaDian.Length, Sha256Hex = "abc", StoragePath = "1/dian.pdf", EncryptedDek = "dek",
            CreatedBy = "sistema",
        };
        e.Db.Attachments.Add(adjunto);
        e.Electronico(venta).Versions.OrderByDescending(v => v.VersionNumber).First().FijarArtefacto(ArtefactoDeVersion.RepresentacionGrafica, adjunto.PublicId);
        e.Db.SaveChanges();
    }

    private static EntregaDeDocumentos Entrega(VentaElectronicaDePrueba e)
    {
        var almacen = Substitute.For<IBlobStore>();
        almacen.GetAsync(Arg.Any<BlobReference>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<Stream>(new MemoryStream(PdfDeLaDian)));
        var comprador = new EntregaAlComprador(e.Db, Substitute.For<IEmailSender>(), almacen, Substitute.For<IReconstruccionDelCanonico>(),
            e.V.Compras.C.Reloj, NullLogger<EntregaAlComprador>.Instance);
        return new EntregaDeDocumentos(e.Db, e.V.K.Alcance, new ConstructorDeTirilla(e.Db), Substitute.For<IEmailSender>(), [], null, comprador,
            e.V.Compras.C.Reloj);
    }

    private static IActorActual Actor(int? usuario)
    {
        var actor = Substitute.For<IActorActual>();
        actor.ObtenerAsync(Arg.Any<CancellationToken>()).Returns(new Actor(ActorKind.Person, usuario, Guid.NewGuid(), Guid.NewGuid(), "Cajero", null,
            ExecutionChannel.Web, "/pos", null, null));
        return actor;
    }

    [Fact]
    public async Task Formato_DIAN_devuelve_la_representacion_guardada_de_una_venta_validada_y_lo_audita()
    {
        var (e, venta) = await FacturadaAsync();
        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('c', 96));
        ConRepresentacion(e, venta);
        var auditoria = Substitute.For<IAuditoriaDelPuntoDeVenta>();

        var r = await new ReprintDocumentCommandHandler(e.Db, Entrega(e), auditoria)
            .Handle(new ReprintDocumentCommand(venta, CashRegisterPrintFormat.Letter, "El cliente la pidió", DianRepresentation: true), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        r.Value.Pdf.Should().Equal(PdfDeLaDian);
        r.Value.FileName.Should().EndWith("-dian.pdf");
        r.Value.Copy.Should().BeTrue();
        r.Value.Ticket.Should().BeNull();
        await auditoria.Received(1).AnotarAsync(Arg.Any<string>(), Arg.Any<object>(), venta, Arg.Any<object>(), Arg.Any<CancellationToken>(),
            Arg.Is<IReadOnlyDictionary<string, string>>(d => d[AuditoriaDelPuntoDeVenta.ClaveDeFormato] == ReprintDocumentCommandHandler.FormatoDian));
    }

    [Fact]
    public async Task Formato_DIAN_de_una_venta_sin_validar_no_se_entrega()
    {
        var (e, venta) = await FacturadaAsync();
        var auditoria = Substitute.For<IAuditoriaDelPuntoDeVenta>();

        var r = await new ReprintDocumentCommandHandler(e.Db, Entrega(e), auditoria)
            .Handle(new ReprintDocumentCommand(venta, CashRegisterPrintFormat.Letter, DianRepresentation: true), default);

        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be(ErroresDeDocumentosElectronicos.NotDeliverableCode);
        auditoria.ReceivedCalls().Should().BeEmpty("una copia que no salió no se audita");
    }

    [Fact]
    public async Task Formato_DIAN_validada_sin_representacion_guardada_queda_pendiente()
    {
        var (e, venta) = await FacturadaAsync();
        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('c', 96));

        var r = await new ReprintDocumentCommandHandler(e.Db, Entrega(e), Substitute.For<IAuditoriaDelPuntoDeVenta>())
            .Handle(new ReprintDocumentCommand(venta, CashRegisterPrintFormat.Letter, DianRepresentation: true), default);

        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be(ErroresDeDocumentosElectronicos.RepresentationPending().Code);
    }

    [Fact]
    public async Task La_carta_en_linea_devuelve_el_archivo_y_no_el_enlace()
    {
        var (e, venta) = await FacturadaAsync();
        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('c', 96));
        ConRepresentacion(e, venta);

        var r = await new ReprintDocumentCommandHandler(e.Db, Entrega(e), Substitute.For<IAuditoriaDelPuntoDeVenta>())
            .Handle(new ReprintDocumentCommand(venta, CashRegisterPrintFormat.Letter, InlinePdf: true), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        r.Value.Pdf.Should().Equal(PdfDeLaDian);
        r.Value.Link.Should().BeNull();
    }

    [Fact]
    public async Task La_lista_filtra_por_clases_por_quien_la_hizo_y_por_un_documento_y_dice_si_sale_el_formato_DIAN()
    {
        var (e, venta) = await FacturadaAsync();
        var hizo = e.V.Documento(venta).CreatedByUserId;

        async Task<IReadOnlyList<SalesDocumentSummaryDto>> Listar(ListSalesDocumentsQuery q, int? usuario = null) =>
            (await new ListSalesDocumentsQueryHandler(e.Db, e.V.K.Alcance, null, Actor(usuario ?? hizo)).Handle(q, default)).Value.Items;

        (await Listar(new ListSalesDocumentsQuery(Classes: [DocumentClass.SalesInvoice, DocumentClass.PosEquivalentDocument])))
            .Should().Contain(i => i.DocumentPublicId == venta);
        (await Listar(new ListSalesDocumentsQuery(Classes: [DocumentClass.CreditNote]))).Should().NotContain(i => i.DocumentPublicId == venta);
        (await Listar(new ListSalesDocumentsQuery(Mine: true))).Should().Contain(i => i.DocumentPublicId == venta);
        (await Listar(new ListSalesDocumentsQuery(Mine: true), hizo + 1000)).Should().NotContain(i => i.DocumentPublicId == venta,
            "«Sólo mías» compara el usuario de la petición con quien hizo el documento");
        (await Listar(new ListSalesDocumentsQuery(Document: Guid.NewGuid()))).Should().BeEmpty();

        var pendiente = (await Listar(new ListSalesDocumentsQuery(Document: venta))).Should().ContainSingle().Subject;
        pendiente.DianPrintable.Should().BeFalse("sin validar no hay formato DIAN");

        e.Estado(venta, ElectronicDocumentStatus.Validated, new string('c', 96));
        (await Listar(new ListSalesDocumentsQuery(Document: venta))).Single().DianPrintable.Should().BeFalse("validada pero sin la representación guardada");

        ConRepresentacion(e, venta);
        (await Listar(new ListSalesDocumentsQuery(Document: venta))).Single().DianPrintable.Should().BeTrue();
    }

    [Fact]
    public async Task Solo_mias_sin_usuario_resuelto_no_trae_nada()
    {
        var (e, venta) = await FacturadaAsync();
        var r = await new ListSalesDocumentsQueryHandler(e.Db, e.V.K.Alcance, null, Actor(null)).Handle(new ListSalesDocumentsQuery(Mine: true), default);
        r.Value.Items.Should().NotContain(i => i.DocumentPublicId == venta);
    }
}
