using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Integration.Treasury;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.ElectronicInvoicing.Numeracion;
using IngenIA365ERP.Domain.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// El único camino de la confirmación (feature 039): lo usan el botón «Confirmar», la nota de ajuste que nace al anular un documento soporte y el
/// reemplazo de uno que la DIAN rechazó. El orden importa: se comprueba todo —la emisión, el asiento, lo que queda por corregir— antes de tomar el
/// número, y el número, el comprobante y el documento electrónico se guardan en la misma transacción. (nuevo)
/// </summary>
public sealed class ConfirmacionDeFacturaDeServicios(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario, ConfiguracionDeFacturasDeServicios configuracion,
    ArmadorDelAsiento armador, GuardaDeDuplicados duplicados, AccountingPoster poster, EmisionDeServicios emision, IAlertas alertas)
{
    /// <param name="factura">El borrador.</param>
    /// <param name="numeroDelRechazado">Sólo en el reemplazo de un rechazado: le pone el mismo número; no registra otro documento electrónico.</param>
    /// <param name="deUnaAnulacion">La nota que nace de anular: la decisión ya la tomó quien puede anular, no se le piden cuatro ojos.</param>
    public async Task<Result<ServiceInvoiceConfirmedDto>> ConfirmarAsync(Guid factura, Action<IDocumentoConNumeroFiscal>? numeroDelRechazado = null, bool deUnaAnulacion = false,
        CancellationToken ct = default)
    {
        var f = await db.ServiceInvoices.Include(x => x.Lines).Include(x => x.Taxes).Include(x => x.Supplier).Include(x => x.CorrectsInvoice)
            .FirstOrDefaultAsync(x => x.PublicId == factura, ct);
        if (f is null) return Falla(ErroresDeFacturaDeServicios.NotFound);
        if (f.Status != ServiceInvoiceStatus.Draft) return Falla(ErroresDeFacturaDeServicios.NotDraft);
        if (f.Supplier is null) return Falla(ErroresDeFacturaDeServicios.SupplierNotFound);
        if (f.EsNota && f.CorrectsInvoice?.Status != ServiceInvoiceStatus.Confirmed) return Falla(ErroresDeFacturaDeServicios.CorrectsInvalid);
        if (f.ReplacesInvoiceId is not null && numeroDelRechazado is null) return Falla(ErroresDeFacturaDeServicios.IsReplacement);
        if (ReglaDelProveedor.Faltas(f, f.Supplier) is [var falta, ..]) return Falla(falta);

        var config = await configuracion.LeerAsync(f.PostingDate, ct);
        if (config.IsFailure) return Falla(config.Error);
        if (await duplicados.RevisarAsync(f, f.Supplier.PublicId, ct) is { } duplicada) return Falla(duplicada);

        // Cuatro ojos sobre el libro: si confirmar contabiliza, no lo hace quien la digitó. Con el comprobante en borrador la regla la aplica Comprobantes.
        var cuatroOjos = await db.AccountingSetups.AsNoTracking().AnyAsync(s => s.FourEyes, ct);
        if (cuatroOjos && !deUnaAnulacion && config.Value.CausarAlConfirmar && f.RegisteredByUserId == (usuario.UserId ?? 0)) return Falla(AccountingErrors.DocumentFourEyes);

        EmisionPreparada? preparada = null;
        if (f.EsSoporte && numeroDelRechazado is null)
        {
            if (f.CorrectsInvoice is { } corregido && await EmisionDeServicios.DeAsync(db, corregido.PublicId, ct) is { Status: ElectronicDocumentStatus.Rejected })
                return Falla(ErroresDeFacturaDeServicios.SupportRejected(corregido.NumeroVisible));
            var evaluada = await emision.PrepararAsync(f.Kind, f.IssueDate, config.Value, ct);
            if (evaluada.IsFailure) return Falla(evaluada.Error);
            preparada = evaluada.Value;
        }

        var nombre = ConstructorDeFactura.NombreDe(f.Supplier);
        var asiento = await armador.ArmarAsync(f, nombre, config.Value, f.CorrectsInvoice, ct);
        if (!asiento.Listo) return Falla(ErroresDeFacturaDeServicios.NotReady(asiento.Vista.Issues));
        ArmadorDelAsiento.AplicarTotales(f, asiento.Calculo);
        if (f.CorrectsInvoice is { } original)
        {
            var queda = original.Total - await NotasAsync(original.Id, f.Id, ct);
            if (f.Total > queda) return Falla(ErroresDeFacturaDeServicios.NoteExceedsInvoice(queda));
        }

        var ahora = reloj.UtcNow;
        var quien = string.IsNullOrWhiteSpace(usuario.UserName) ? "system" : usuario.UserName;
        NumeroFiscal? numero = null;
        if (f.EsSoporte)
        {
            if (numeroDelRechazado is not null) numeroDelRechazado(f);
            else
            {
                var tomado = await emision.NumerarAsync(f, preparada!, ct);
                if (tomado.IsFailure) return Falla(tomado.Error);
                numero = tomado.Value;
            }
            db.ServiceInvoicePartySnapshots.Add(CopiaFiscalDelProveedor.Guardar(f.Id, await CopiaFiscalDelProveedor.DeLaFichaAsync(db, f.Supplier, f.IssueDate, 1, ct), null, ahora, quien));
            // Otra vez con el número puesto: es el documento cruce de la cuenta por pagar.
            asiento = await armador.ArmarAsync(f, nombre, config.Value, f.CorrectsInvoice, ct);
            if (!asiento.Listo) return Falla(ErroresDeFacturaDeServicios.NotReady(asiento.Vista.Issues));
        }

        var eventos = EventosRadianDeServicios.Iniciales(f, ahora, quien).ToList();
        if (eventos.Count > 0)
        {
            db.ServiceInvoiceRadianEvents.AddRange(eventos);
            db.ServiceInvoicePartySnapshots.Add(CopiaFiscalDelProveedor.Guardar(f.Id, await CopiaFiscalDelProveedor.DeLaFichaAsync(db, f.Supplier, f.IssueDate, 1, ct), null, ahora, quien));
        }

        AccountingDocument comprobante;
        if (config.Value.CausarAlConfirmar)
        {
            var preparado = await poster.PrepareAsync(asiento.Pedido, ct);
            if (preparado.IsFailure) return Falla(preparado.Error);
            comprobante = preparado.Value;
        }
        else
        {
            comprobante = await BorradorAsync(asiento.Pedido, f, ct);
        }

        f.AccountingDocument = comprobante;
        f.PayableAccountId = asiento.CuentaPorPagarId;
        f.Status = ServiceInvoiceStatus.Confirmed;
        f.ConfirmedAt = ahora;
        f.ConfirmedBy = quien;
        f.UpdatedAt = ahora;
        f.UpdatedBy = quien;
        await db.SaveChangesAsync(ct);

        if (preparada is not null)
        {
            var registrado = await emision.RegistrarAsync(f, preparada, numero, ct);
            if (registrado.IsFailure) return Falla(registrado.Error);
            await db.SaveChangesAsync(ct);
        }

        if (f.PeriodFrom is not null) await alertas.AtenderPorProcesoAsync(RevisionDeSoportesSemanales.ClaveDeLaAlerta(f.PublicId), $"Se confirmó como {f.NumeroVisible}.", ct);

        var contabilizado = comprobante.Status == DocumentStatus.Posted;
        var avisos = new List<string>();
        if (!contabilizado) avisos.Add("El comprobante quedó en borrador: Tesorería verá la factura cuando se contabilice en Comprobantes.");
        if (eventos.Count > 0) avisos.Add("Es electrónica y a crédito: faltan sus eventos RADIAN, el acuse de recibo (030) y el recibo del servicio (032).");
        if (preparada is not null) avisos.Add($"{f.NumeroVisible} va a la DIAN: su respuesta se ve aquí y en Ventas > Documentos electrónicos.");
        return Result.Success(new ServiceInvoiceConfirmedDto(f.PublicId, f.NumeroVisible, comprobante.PublicId, contabilizado ? comprobante.Referencia() : null, contabilizado) { Notices = avisos });
    }

    private async Task<decimal> NotasAsync(int factura, int propia, CancellationToken ct) =>
        await db.ServiceInvoices.AsNoTracking().Where(n => n.CorrectsInvoiceId == factura && n.Id != propia && n.Status == ServiceInvoiceStatus.Confirmed)
            .SumAsync(n => (decimal?)n.Total, ct) ?? 0m;

    /// <summary>El comprobante en borrador, con el origen de la factura: se contabiliza en Comprobantes y sólo se corrige desde la factura.</summary>
    private async Task<AccountingDocument> BorradorAsync(PostingRequest pedido, ServiceInvoice f, CancellationToken ct)
    {
        var tipo = await db.VoucherTypes.AsNoTracking().FirstAsync(v => v.Code == pedido.VoucherTypeCode, ct);
        var cruces = await db.CrossDocumentTypes.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id, StringComparer.OrdinalIgnoreCase, ct);
        var documento = poster.NuevoBorrador();
        documento.SourceType = ServiceInvoice.TipoDeOrigen;
        documento.SourcePublicId = f.PublicId;
        documento.VoucherTypeId = tipo.Id;
        documento.Date = pedido.Date;
        documento.Description = pedido.Description;
        documento.PeriodId = await db.AccountingPeriods.AsNoTracking().Where(p => p.StartDate <= pedido.Date && p.EndDate >= pedido.Date).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        documento.TotalDebit = pedido.Lines.Sum(l => l.Debit);
        documento.TotalCredit = pedido.Lines.Sum(l => l.Credit);
        for (var i = 0; i < pedido.Lines.Count; i++)
        {
            var l = pedido.Lines[i];
            var linea = poster.NuevaLineaDeBorrador();
            linea.LineNumber = i + 1;
            linea.AccountId = l.AccountId!.Value;
            linea.BranchId = l.BranchId!.Value;
            linea.CostCenterId = l.CostCenterId;
            linea.PersonId = l.PersonId;
            linea.CrossDocumentTypeId = l.CrossDocumentType is { } cruce && cruces.TryGetValue(cruce, out var cruceId) ? cruceId : null;
            linea.CrossDocumentNumber = l.CrossDocumentNumber;
            linea.Debit = l.Debit;
            linea.Credit = l.Credit;
            linea.Description = l.Detail;
            linea.TaxBase = l.TaxBase;
            linea.Date = pedido.Date;
            documento.Lines.Add(linea);
        }
        return documento;
    }

    private static Result<ServiceInvoiceConfirmedDto> Falla(Error error) => Result.Failure<ServiceInvoiceConfirmedDto>(error);
}

/// <summary>
/// Deshace una factura confirmada (feature 039): su comprobante se reversa por el contrato contable —o se retira si seguía en borrador— y su número
/// queda libre. No se hace si tiene notas vivas ni, salvo en un reemplazo, si Tesorería la tomó o el libro ya tiene pagos aplicados. (nuevo)
/// </summary>
public sealed class AnulacionDeFacturaDeServicios(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario, AccountingPoster poster, SaldoDeLaFactura saldo,
    ICuentasPorPagarEnTesoreria tesoreria, IAlertas alertas)
{
    public Task<ServiceInvoice?> BuscarAsync(Guid id, CancellationToken ct) =>
        db.ServiceInvoices.Include(x => x.Supplier).Include(x => x.AccountingDocument!.Lines).Include(x => x.AccountingDocument!.VoucherType).FirstOrDefaultAsync(x => x.PublicId == id, ct);

    /// <summary>Lo que impide anularla; nulo si se puede.</summary>
    /// <param name="seReemplaza">El reemplazo conserva el número y el proveedor: lo pagado sigue aplicado a la misma cuenta por pagar.</param>
    public async Task<Error?> ImpedimentoAsync(ServiceInvoice f, bool seReemplaza, CancellationToken ct)
    {
        if (f.Status != ServiceInvoiceStatus.Confirmed) return ErroresDeFacturaDeServicios.NotConfirmed;
        if (f.EsNota) return null;
        var notas = await db.ServiceInvoices.AsNoTracking()
            .Where(n => n.CorrectsInvoiceId == f.Id && (n.Status == ServiceInvoiceStatus.Confirmed || n.Status == ServiceInvoiceStatus.Draft))
            .Select(n => new { n.Prefix, n.Number }).ToListAsync(ct);
        if (notas.Count > 0) return ErroresDeFacturaDeServicios.HasNotes(string.Join(", ", notas.Select(n => n.Number is null ? "borrador" : $"{n.Prefix}{n.Number}")));
        if (seReemplaza) return null;
        if (await tesoreria.OrdenQueLaPagaAsync(f.Supplier!.PublicId, f.NumeroVisible, ct) is { } orden) return ErroresDeFacturaDeServicios.TakenByTreasury(orden);
        var pagado = await saldo.AplicadoPorOtrosAsync(f, ct);
        return pagado > 0m ? ErroresDeFacturaDeServicios.AlreadyPaid(pagado) : null;
    }

    /// <summary>La reversa y el cambio de estado, ya comprobados; guarda.</summary>
    public async Task<Result<AccountingDocument?>> DeshacerAsync(ServiceInvoice f, string motivo, DateOnly? fecha, CancellationToken ct)
    {
        var ahora = reloj.UtcNow;
        var quien = usuario.UserName ?? "system";
        AccountingDocument? reverso = null;
        if (f.AccountingDocument is { Status: DocumentStatus.Posted } contabilizado)
        {
            var preparado = await poster.PrepareReversalAsync(contabilizado, fecha ?? reloj.HoyLocal, motivo,
                new AccountingOrigin(ModuloContable.Contabilidad, ServiceInvoice.TipoDeOrigen, f.PublicId), ct);
            if (preparado.IsFailure) return Result.Failure<AccountingDocument?>(preparado.Error);
            reverso = preparado.Value;
        }
        else if (f.AccountingDocument is { Status: DocumentStatus.Draft } borrador)
        {
            borrador.IsDeleted = true;
            borrador.DeletedAt = borrador.UpdatedAt = ahora;
            borrador.DeletedBy = borrador.UpdatedBy = quien;
            foreach (var l in borrador.Lines.Where(l => !l.IsDeleted))
            {
                l.IsDeleted = true;
                l.DeletedAt = l.UpdatedAt = ahora;
                l.UpdatedBy = quien;
            }
        }

        f.Status = ServiceInvoiceStatus.Voided;
        f.IsReleased = true;
        f.VoidedAt = f.UpdatedAt = ahora;
        f.VoidedBy = f.UpdatedBy = quien;
        f.VoidReason = motivo.Trim();
        await db.SaveChangesAsync(ct);
        if (f is { Kind: ServiceInvoiceKind.Invoice, Cufe: not null }) await alertas.AtenderPorProcesoAsync(RevisionDeRadianDeServicios.ClaveDeLaAlerta(f.PublicId), "Se anuló la factura.", ct);
        return Result.Success(reverso);
    }
}
