using System.Globalization;
using Carter;
using IngenIA365ERP.API.Endpoints.Common;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Reports;
using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.Common.Interfaces;

namespace IngenIA365ERP.API.Endpoints.Accounting;

/// <summary>
/// Cargar un comprobante manual desde un archivo (feature 038): la guía, la plantilla y <c>POST /import?mode=review|apply</c>, bajo
/// <c>/api/accounting/documents/plano</c>. Todo pide crear comprobantes <b>y</b> cargarlos desde archivo. El tipo, la fecha y la descripción van como
/// campos del formulario (<c>voucherType</c>, <c>date</c>, <c>description</c>), no en la dirección.
/// </summary>
public class VoucherFileEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(PlantillaDeComprobante.RutaBase)
            .WithTags("AccountingDocuments")
            .RequireAuthorization()
            .RequirePermission(PlantillaDeComprobante.PermisoDeCrear);

        grupo.MapGet("/guide", () => PlantillaDeComprobante.Guia)
            .WithName("Accounting_Documents_File_Guide")
            .RequirePermission(PlantillaDeComprobante.PermisoDeCargar);

        grupo.MapGet("/guide.pdf", (IDateTimeService reloj) => Results.File(
                GuiaDePlantillaReport.Generate(PlantillaDeComprobante.Guia, reloj.AhoraLocal), "application/pdf",
                $"{GuiaDePlantillaReport.NombreDelArchivo(PlantillaDeComprobante.Guia)}.pdf"))
            .WithName("Accounting_Documents_File_GuidePdf")
            .RequirePermission(PlantillaDeComprobante.PermisoDeCargar);

        grupo.MapPlantilla(
            () => PlantillaDeComprobante.Definicion, "plantilla-comprobante-contable",
            PlantillaDeComprobante.PermisoDeCargar, PlantillaDeComprobante.PermisoDeCargar, "Accounting_Documents_File",
            RutasDePlantilla.PermisoDeDatosPersonales, RutasDePlantilla.EventoDeExportacion,
            importar: (modo, archivo, motivo, clave) =>
                new ImportVoucherCommand(modo, archivo, string.Empty, null, string.Empty, motivo ?? string.Empty) { OperationKey = clave },
            camposDelFormulario: (comando, formulario) => (ImportVoucherCommand)comando with
            {
                VoucherTypeCode = formulario["voucherType"].ToString().Trim(),
                Date = DateOnly.TryParseExact(formulario["date"].ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha) ? fecha : null,
                Description = formulario["description"].ToString().Trim(),
            });
    }
}
