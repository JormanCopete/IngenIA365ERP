using FluentAssertions;
using IngenIA365ERP.Application.Accounting.ServiceInvoices;
using IngenIA365ERP.Application.Attachments.Common;
using IngenIA365ERP.Application.Attachments.UploadAttachment;
using IngenIA365ERP.Application.Common.FacturasElectronicas;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Domain.Entities.Core;
using MediatR;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Accounting.ServiceInvoices;

/// <summary>Feature 039, D1: el XML y el PDF de la factura quedan como soportes del borrador, y dejan de poder borrarse al confirmarla.</summary>
public class AdjuntosDeFacturaDeServiciosTests
{
    private readonly FacturasDeServiciosDePrueba _x = new();
    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly IPermissionChecker _permisos = Substitute.For<IPermissionChecker>();
    private readonly List<UploadAttachmentCommand> _subidos = [];

    public AdjuntosDeFacturaDeServiciosTests()
    {
        _permisos.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        _sender.Send(Arg.Any<UploadAttachmentCommand>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var c = ci.Arg<UploadAttachmentCommand>();
            _subidos.Add(c);
            var a = new Attachment
            {
                TenantId = 1, OwnerEntityType = AdjuntosDeModulo.FacturaDeServicios, OwnerEntityPublicId = c.OwnerEntityPublicId, FileName = c.FileName, ContentType = c.ContentType,
                SizeBytes = c.Content.Length, Sha256Hex = "abc", StoragePath = "1/" + c.FileName, EncryptedDek = "", CreatedBy = "test",
            };
            _x.Db.Attachments.Add(a);
            _x.Db.SaveChanges();
            return Result.Success(a.PublicId);
        });
    }

    private Task<Result<int>> AdjuntarAsync(Guid id, byte[] archivo, string nombre) =>
        new AttachServiceInvoiceSourceFileCommandHandler(_x.Db, new LectorDeFacturaUbl(), _sender).Handle(new AttachServiceInvoiceSourceFileCommand(id, archivo, nombre), default);

    private async Task<Guid> BorradorDelXmlAsync()
    {
        var entrada = (await _x.PrellenarAsync(FacturasDeServiciosDePrueba.XmlDeSoftware())).Value.Input;
        return (await _x.GuardarAsync(entrada with { Lines = [.. entrada.Lines.Select(l => l with { AccountCode = _x.Software.Code })] })).Value.PublicId;
    }

    [Fact]
    public async Task Del_zip_quedan_el_xml_y_el_pdf_y_repetirlo_no_los_duplica()
    {
        var id = await BorradorDelXmlAsync();
        var zip = FacturasDeServiciosDePrueba.Zip(FacturasDeServiciosDePrueba.XmlDeSoftware());

        (await AdjuntarAsync(id, zip, "factura.zip")).Value.Should().Be(2);
        (await AdjuntarAsync(id, zip, "factura.zip")).Value.Should().Be(0);

        _subidos.Select(s => Path.GetExtension(s.FileName)).Should().BeEquivalentTo(".xml", ".pdf");
        _subidos.Should().OnlyContain(s => s.OwnerEntityPublicId == id);
    }

    [Fact]
    public async Task El_archivo_de_otra_factura_no_se_guarda()
    {
        var r = await AdjuntarAsync(await BorradorDelXmlAsync(), FacturasDeServiciosDePrueba.XmlDeTelefonia(), "otra.xml");

        r.Error.Should().Be(ErroresDeFacturaDeServicios.SourceFileMismatch);
        _subidos.Should().BeEmpty();
    }

    [Fact]
    public async Task El_soporte_se_borra_en_borrador_y_no_despues_de_confirmar()
    {
        var id = await BorradorDelXmlAsync();
        (await AdjuntosDeModulo.PuedeBorrarAsync(_x.Db, AdjuntosDeModulo.FacturaDeServicios, id, default, _permisos)).Should().BeNull();

        (await _x.ConfirmarAsync(id)).IsSuccess.Should().BeTrue();

        (await AdjuntosDeModulo.PuedeBorrarAsync(_x.Db, AdjuntosDeModulo.FacturaDeServicios, id, default, _permisos))!.Code.Should().Be(AttachmentErrorCodes.OwnerLocked);
        (await AdjuntarAsync(id, FacturasDeServiciosDePrueba.XmlDeSoftware(), "f.xml")).Error.Should().Be(ErroresDeFacturaDeServicios.NotDraft);
    }
}
