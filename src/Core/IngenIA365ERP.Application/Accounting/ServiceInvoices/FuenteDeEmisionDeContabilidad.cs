using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.ElectronicInvoicing;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using Microsoft.EntityFrameworkCore;
using ImpuestoCore = IngenIA365ERP.Domain.Enums.Core.TaxKind;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// Contabilidad como fuente de documentos electrónicos (feature 039, D2): arma la entrada del documento soporte y su nota de ajuste desde
/// <c>ACC_ServiceInvoices</c> y hace en su base lo que piden los casos de un rechazo de la DIAN —la versión nueva del proveedor, el borrador de reemplazo,
/// la anulación sin efecto fiscal y la confirmación con el mismo número—. La plataforma nunca lee tablas de Contabilidad: llega aquí por el mismo
/// puerto que usa Inventario. (nuevo)
/// </summary>
public sealed class FuenteDeEmisionDeContabilidad(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario, ConfirmacionDeFacturaDeServicios confirmacion,
    AnulacionDeFacturaDeServicios anulacion) : IFuenteDeDocumentoElectronico
{
    /// <summary>«Unidad» de la Rec. 20: un servicio no tiene otra unidad de medida.</summary>
    private const string Unidad = "94";

    /// <summary>«Instrumento no definido»: al causar todavía no se sabe con qué se paga.</summary>
    private const string MedioNoDefinido = "1";

    public string SourceModule => ParametrosDeFacturasDeServicios.Modulo;

    public string PermisoDeConfirmar(ElectronicDocumentKind tipo) => "Accounting.ServiceInvoices.Confirm";

    // ------------------------------------------------------------------------------------------------- lectura --

    public async Task<Result<EntradaDeDocumentoElectronico>> LeerAsync(Guid sourceDocumentPublicId, CancellationToken ct)
    {
        var f = await db.ServiceInvoices.AsNoTracking().Include(x => x.Lines).Include(x => x.Taxes).Include(x => x.CorrectsInvoice)
            .FirstOrDefaultAsync(x => x.PublicId == sourceDocumentPublicId, ct);
        if (f is null) return Result.Failure<EntradaDeDocumentoElectronico>(ErroresDeFacturaDeServicios.NotFound);
        if (EmisionDeServicios.TipoElectronicoDe(f.Kind) is not { } tipo || f.Status is not (ServiceInvoiceStatus.Confirmed or ServiceInvoiceStatus.Voided))
            return Result.Failure<EntradaDeDocumentoElectronico>(ErroresDeFacturaDeServicios.NotIssuable);

        var copias = await db.ServiceInvoicePartySnapshots.AsNoTracking().Where(c => c.ServiceInvoiceId == f.Id).OrderBy(c => c.Version).ToListAsync(ct);
        var lineas = f.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList();
        var impuestos = f.Taxes.Where(t => !t.IsDeleted).OrderBy(t => t.Id).ToList();
        var total = f.Total;
        return Result.Success(new EntradaDeDocumentoElectronico
        {
            SourceModule = SourceModule,
            DocumentPublicId = f.PublicId,
            DocumentClass = f.Kind.ToString(),
            DocumentTypeCode = f.EsNota ? "NAS" : "DS",
            DocumentNumber = f.NumeroVisible,
            Kind = tipo,
            OperationDate = f.IssueDate,
            ConfirmedAtUtc = f.ConfirmedAt ?? reloj.UtcNow,
            DueDate = f.DueDate ?? f.CorrectsInvoice?.DueDate,
            Currency = "COP",
            Contrapartes = copias.Select(CopiaFiscalDelProveedor.Leer).ToList(),
            Lineas = lineas.Select(l => new LineaDeEntrada(l.LineNumber, l.LineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
                l.ServiceDate is { } dia ? $"{l.Description} ({dia:dd/MM/yyyy})" : l.Description, l.Quantity, "UND", Unidad, l.UnitPrice, l.NetAmount + l.Discount, l.Discount)).ToList(),
            Impuestos = impuestos.Select(t => new ImpuestoDeEntrada(t.LineNumber, t.TaxRateCode ?? string.Empty, t.DianTaxCode ?? CodigoDeRetencion(t.Kind), t.IsWithholding, t.Rate, null, null,
                t.Base, t.Amount)).ToList(),
            Pagos = [new PagoDeEntrada("CXP", "Cuenta por pagar", f.IsCredit ? PaymentMeansClass.CustomerCredit : PaymentMeansClass.Other, MedioNoDefinido, total - f.WithholdingTotal, null)],
            Totales = new TotalesDeEntrada(f.Subtotal, lineas.Sum(l => l.Discount), f.TaxTotal, f.WithholdingTotal, total, total - f.WithholdingTotal),
            Correccion = f.CorrectsInvoice is { } c ? new CorreccionDeEntrada(c.PublicId, c.NumeroVisible, c.IssueDate, f.CorrectionConceptCode) : null,
            DocumentoSoporte = new DocumentoSoporteDeEntrada(f.PeriodFrom is null ? ConstructorDelCanonico.GeneracionPorOperacion : "Weekly", f.PeriodFrom, f.PeriodTo),
            Notas = string.IsNullOrWhiteSpace(f.Description) ? [] : [f.Description],
        });
    }

    /// <summary>El código DIAN de la retención cuando el catálogo de impuestos de la empresa no lo tiene.</summary>
    private static string? CodigoDeRetencion(ImpuestoCore clase) => clase switch { ImpuestoCore.ReteIva => "05", ImpuestoCore.ReteFuente => "06", ImpuestoCore.ReteIca => "07", _ => null };

    // --------------------------------------------------------------------------- casos b y c de un rechazo --

    public async Task<Result<BorradorDeReemplazo>> CrearBorradorDeReemplazoAsync(Guid rejectedSourceDocumentPublicId, CancellationToken ct)
    {
        var original = await db.ServiceInvoices.AsNoTracking().Include(x => x.Lines).Include(x => x.Taxes).FirstOrDefaultAsync(x => x.PublicId == rejectedSourceDocumentPublicId, ct);
        if (original is null) return Result.Failure<BorradorDeReemplazo>(ErroresDeFacturaDeServicios.NotFound);
        if (!original.EsSoporte || original.Status != ServiceInvoiceStatus.Confirmed) return Result.Failure<BorradorDeReemplazo>(ErroresDeFacturaDeServicios.NotIssuable);
        var vivo = await db.ServiceInvoices.AsNoTracking().Where(x => x.ReplacesInvoiceId == original.Id && x.Status == ServiceInvoiceStatus.Draft).Select(x => (Guid?)x.PublicId).FirstOrDefaultAsync(ct);
        if (vivo is { } existente) return Result.Failure<BorradorDeReemplazo>(ErroresDeFacturacionElectronica.ReplacementDraftExists(existente));

        var borrador = CopiaDeFactura.De(original, original.Kind, original.IssueDate, reloj.UtcNow, usuario.UserName ?? "system", usuario.UserId ?? 0);
        borrador.ReplacesInvoiceId = original.Id;
        db.ServiceInvoices.Add(borrador);
        await db.SaveChangesAsync(ct);
        return Result.Success(new BorradorDeReemplazo(borrador.PublicId, SourceModule, $"/api/accounting/service-invoices/{borrador.PublicId}"));
    }

    public async Task<Result<AnulacionSinEfectoFiscal>> AnularSinEfectoFiscalAsync(Guid rejectedSourceDocumentPublicId, CasoFiscalDeAnulacion caso, string motivo, CancellationToken ct)
    {
        var f = await anulacion.BuscarAsync(rejectedSourceDocumentPublicId, ct);
        if (f is null) return Result.Failure<AnulacionSinEfectoFiscal>(ErroresDeFacturaDeServicios.NotFound);
        if (await anulacion.ImpedimentoAsync(f, caso == CasoFiscalDeAnulacion.DianRejectionReplaced, ct) is { } impedimento) return Result.Failure<AnulacionSinEfectoFiscal>(impedimento);
        var deshecha = await anulacion.DeshacerAsync(f, motivo, null, ct);
        if (deshecha.IsFailure) return Result.Failure<AnulacionSinEfectoFiscal>(deshecha.Error);
        // Contabilidad no tiene un documento de anulación aparte: lo que deshace es el comprobante de reversa (o la misma factura si no se había contabilizado).
        return Result.Success(new AnulacionSinEfectoFiscal(deshecha.Value?.PublicId ?? f.PublicId, deshecha.Value is { } r ? r.Referencia() : f.NumeroVisible));
    }

    public async Task<Result<ReemplazoConfirmado>> ConfirmarReemplazoAsync(Guid rejectedSourceDocumentPublicId, Guid replacementDocumentPublicId,
        Action<IDocumentoConNumeroFiscal> asignarNumeroFiscal, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(asignarNumeroFiscal);
        var par = await (from r in db.ServiceInvoices.AsNoTracking()
                         join o in db.ServiceInvoices.AsNoTracking() on r.ReplacesInvoiceId equals o.Id
                         where r.PublicId == replacementDocumentPublicId && o.PublicId == rejectedSourceDocumentPublicId
                         select new { r.Status, MismaClase = r.Kind == o.Kind, MismoProveedor = r.SupplierPersonId == o.SupplierPersonId }).FirstOrDefaultAsync(ct);
        if (par is not { Status: ServiceInvoiceStatus.Draft, MismaClase: true, MismoProveedor: true }) return Result.Failure<ReemplazoConfirmado>(ErroresDeFacturacionElectronica.NotReplacementDraft());
        var confirmada = await confirmacion.ConfirmarAsync(replacementDocumentPublicId, asignarNumeroFiscal, ct: ct);
        return confirmada.IsFailure ? Result.Failure<ReemplazoConfirmado>(confirmada.Error)
            : Result.Success(new ReemplazoConfirmado(replacementDocumentPublicId, confirmada.Value.DisplayNumber));
    }

    // -------------------------------------------------------------------------------- caso a: el proveedor --

    public async Task<Result<FotoFiscalDeEntrada?>> ContraparteDelMaestroAsync(Guid sourceDocumentPublicId, CancellationToken ct)
    {
        var f = await db.ServiceInvoices.AsNoTracking().Include(x => x.Supplier).FirstOrDefaultAsync(x => x.PublicId == sourceDocumentPublicId, ct);
        if (f?.Supplier is null) return Result.Failure<FotoFiscalDeEntrada?>(ErroresDeFacturaDeServicios.NotFound);
        return Result.Success<FotoFiscalDeEntrada?>(await CopiaFiscalDelProveedor.DeLaFichaAsync(db, f.Supplier, f.IssueDate, await VersionAsync(f.Id, ct) + 1, ct));
    }

    public async Task<Result> RegistrarVersionDeContraparteAsync(Guid sourceDocumentPublicId, FotoFiscalDeEntrada foto, string motivo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(foto);
        var id = await db.ServiceInvoices.AsNoTracking().Where(x => x.PublicId == sourceDocumentPublicId).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
        if (id is not { } factura) return Result.Failure(ErroresDeFacturaDeServicios.NotFound);
        var vigente = await VersionAsync(factura, ct);
        if (foto.Version != vigente + 1)
            throw new InvalidOperationException($"La copia fiscal de {sourceDocumentPublicId} va en la versión {vigente}: la nueva es la {vigente + 1}, no la {foto.Version}.");
        db.ServiceInvoicePartySnapshots.Add(CopiaFiscalDelProveedor.Guardar(factura, foto, motivo.Trim(), reloj.UtcNow, usuario.UserName ?? "system"));
        return Result.Success();
    }

    private async Task<int> VersionAsync(int factura, CancellationToken ct) =>
        await db.ServiceInvoicePartySnapshots.AsNoTracking().Where(c => c.ServiceInvoiceId == factura).MaxAsync(c => (int?)c.Version, ct) ?? 0;

    // ------------------------------------------------------------------------------------------ eventos RADIAN --

    public Task<Result<IReadOnlyList<EventoRadianPreparado>>> PrepararEventosRadianAsync(Guid sourceDocumentPublicId, IReadOnlyList<ElectronicDocumentKind> tipos, CancellationToken ct) =>
        Task.FromResult(Result.Failure<IReadOnlyList<EventoRadianPreparado>>(ErroresDeFacturaDeServicios.NotIssuable));

    public Task<Result<EntradaDeEventoRadian>> LeerEventoRadianAsync(Guid sourceDocumentPublicId, ElectronicDocumentKind tipo, CancellationToken ct) =>
        Task.FromResult(Result.Failure<EntradaDeEventoRadian>(ErroresDeFacturaDeServicios.NotIssuable));

    public Task<Result> EnlazarEventoRadianAsync(Guid sourceDocumentPublicId, ElectronicDocumentKind tipo, Guid electronicDocumentPublicId, CancellationToken ct) =>
        Task.FromResult(Result.Failure(ErroresDeFacturaDeServicios.NotIssuable));

    public Task<Result> RegistrarResultadoDeEventoRadianAsync(Guid sourceDocumentPublicId, ElectronicDocumentKind tipo, ResultadoDeEventoRadian resultado, CancellationToken ct) =>
        Task.FromResult(Result.Failure(ErroresDeFacturaDeServicios.NotIssuable));
}

/// <summary>
/// Lo que la bandeja de documentos electrónicos muestra de Contabilidad (feature 039, D2): los documentos soporte de las sucursales que la persona
/// alcanza y la ruta de su pantalla. (nuevo)
/// </summary>
public sealed class ConsultaDeEmisionDeContabilidad(IApplicationDbContext db, Common.Interfaces.Security.IUserBranchScope alcance) : IConsultaDeFuenteElectronica
{
    public string SourceModule => ParametrosDeFacturasDeServicios.Modulo;

    public async Task<IQueryable<Guid>?> VisiblesAsync(CancellationToken ct)
    {
        var a = await alcance.ObtenerAsync(ct);
        if (!a.Restringido) return null;
        var sucursales = a.Sucursales.ToList();
        return db.ServiceInvoices.AsNoTracking().Where(f => sucursales.Contains(f.BranchId)).Select(f => f.PublicId);
    }

    public async Task<IReadOnlyDictionary<Guid, OrigenDelDocumentoDto>> DescribirAsync(IReadOnlyCollection<Guid> documentos, CancellationToken ct)
    {
        var filas = await db.ServiceInvoices.AsNoTracking().Where(f => documentos.Contains(f.PublicId)).Select(f => new { f.PublicId, f.Kind }).ToListAsync(ct);
        return filas.ToDictionary(f => f.PublicId, f => new OrigenDelDocumentoDto(SourceModule, f.PublicId, f.Kind.ToString(), $"/contabilidad/facturas-de-servicios/{f.PublicId}"));
    }
}
