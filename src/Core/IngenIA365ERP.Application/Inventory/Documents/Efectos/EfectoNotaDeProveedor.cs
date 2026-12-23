using IngenIA365ERP.Application.Common.Integration.FacturasDeProveedor;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Integration.Treasury;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Integration;
using IngenIA365ERP.Application.Inventory.Kardex;
using IngenIA365ERP.Application.Inventory.Purchasing;
using IngenIA365ERP.Application.Inventory.Purchasing.Common;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Entities.Inventory.Purchasing;
using IngenIA365ERP.Domain.Enums.Inventory;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Documents.Efectos;

/// <summary>
/// La estrategia de <c>SupplierNote</c> (feature 012, T342; FR-050; contracts/api.md §14.5; E9). (nuevo)
/// <list type="bullet">
/// <item>contra una factura confirmada del mismo proveedor (<c>NoteOf</c>, líneas enlazadas a las de la factura);</item>
/// <item>una nota crédito no pasa de lo que queda de la factura tras las otras notas (<c>Inventory.SupplierNote.ExceedsInvoice</c>,
/// <c>data.remaining</c>);</item>
/// <item>impuestos y retenciones con la <b>foto de la factura</b>, en proporción y sin volver a probar la base mínima (E9);</item>
/// <item>la misma unicidad del documento del proveedor que la factura;</item>
/// <item>no mueve existencia; con <c>affectsCost</c> deja la diferencia de precio sobre la recepción y su
/// <c>AjusteDeCostoReconocido</c>;</item>
/// <item>feature 039: también contra una <b>factura anterior</b> del proveedor: acredita lo que ya se devolvió contra ella, con sus impuestos y
/// retenciones en proporción, por la bodega y el camino a Contabilidad de la devolución;</item>
/// <item>feature 039: lo que queda por acreditar se vuelve a mirar dentro del cerrojo, toda nota crédito llega a Tesorería (lo que no baja una deuda es
/// saldo a favor) y no se anula la nota cuyo saldo ya se usó;</item>
/// <item>emite <c>FacturaProveedorRegistrada</c> con su signo (negativa la crédito) y copia el modo de la factura
/// (relacionado); el monto que se aprueba es su <c>Total</c> (rige el límite de <c>Purchases.Confirm</c>).</item>
/// </list>
/// </summary>
public class EfectoNotaDeProveedor(
    RegistroDeKardex registro,
    EmisionDeInventario emision,
    IMaestrosDelDocumento maestros,
    CalculoTributarioDeCompra calculo,
    VinculosDeCompra vinculos,
    DiferenciasDePrecioDeCompra diferencias,
    IApplicationDbContext db,
    ConsumoDeFacturasAnteriores? anteriores = null,
    ISaldosAFavorDeProveedor? saldosAFavor = null,
    IFacturasDeServiciosRegistradas? deServicios = null) : EfectoDeClaseBase
{
    private readonly ConsumoDeFacturasAnteriores _anteriores = anteriores ?? new ConsumoDeFacturasAnteriores(db);

    /// <summary>La factura anterior que corrige la nota y la devolución que la originó (feature 039).</summary>
    private sealed record DeFacturaAnterior(PriorSupplierInvoice Factura, InventoryDocument? Devolucion);

    private readonly Dictionary<Guid, DeFacturaAnterior> _deAnterior = [];

    private sealed record Preparado(
        CalculoDeCompra Calculo,
        InventoryDocument? Factura,
        IReadOnlyList<DiferenciaDePrecioPedida> Diferencias,
        PedidoDeCerrojo Cerrojo);

    private readonly Dictionary<Guid, Preparado> _preparados = [];
    private readonly Dictionary<Guid, IReadOnlyList<DiferenciaDePrecioRegistrada>> _registradas = [];

    public override DocumentClass Clase => DocumentClass.SupplierNote;

    /// <summary>La clase del documento que corrige: la factura del proveedor; en la nota de ajuste, el documento soporte. (I4, T740)</summary>
    /// <summary>La base, para las clases que se montan sobre ésta (I4, T740).</summary>
    protected IApplicationDbContext BaseDeDatos => db;

    protected virtual DocumentClass ClaseCorregida => DocumentClass.SupplierInvoice;

    /// <summary>
    /// Las reglas del documento del proveedor de la nota (su número, CUFE y unicidad) y si es débito. La nota de ajuste del documento soporte
    /// no lleva documento del proveedor: la numera la cooperativa y siempre disminuye (crédito). (I4, T740)
    /// </summary>
    protected virtual async Task<Result<SupplierInvoiceDetail>> DetalleDeLaNotaAsync(InventoryDocument documento, CancellationToken ct)
    {
        var detalle = await vinculos.DetalleAsync(documento, ct);
        if (detalle is null) return Result.Failure<SupplierInvoiceDetail>(InventoryErrors.FieldRequired("supplier"));
        if (detalle.IsElectronic && detalle.Cufe is null) return Result.Failure<SupplierInvoiceDetail>(ErroresDeCompras.CufeRequired());
        var duplicado = await ColisionDeFacturaDeProveedor.BuscarAsync(db, detalle, ct, deServicios);
        return duplicado is not null ? Result.Failure<SupplierInvoiceDetail>(duplicado) : Result.Success(detalle);
    }

    /// <summary>El documento del proveedor que viaja en el mensaje de la nota. (I4, T740)</summary>
    protected virtual Task<SupplierInvoiceDetail?> DetalleDelMensajeAsync(InventoryDocument documento, CancellationToken ct) =>
        vinculos.DetalleAsync(documento, ct);

    /// <summary>El <c>supplierDocument.kind</c> de la nota. (I4, T740)</summary>
    protected virtual string TipoDelMensaje(SupplierInvoiceDetail detalle) => detalle.IsDebitNote ? "DebitNote" : "CreditNote";

    public override async Task<IReadOnlyList<InventoryDocument>> OrigenesDelModoAsync(ContextoDeEfecto contexto, CancellationToken ct) =>
        _preparados.TryGetValue(contexto.Documento.PublicId, out var p) && p.Factura is { } factura
            ? [factura]
            : _deAnterior.TryGetValue(contexto.Documento.PublicId, out var anterior)
            ? anterior.Devolucion is { } devolucion ? [devolucion] : []
            : (await vinculos.OrigenesAsync(contexto.Documento, DocumentLinkKind.NoteOf, ct)).Where(f => f.Status == DocumentStatus.Confirmed).ToList();

    public override async Task<Result> ValidarAsync(ContextoDeEfecto contexto, CancellationToken ct)
    {
        var documento = contexto.Documento;
        if (contexto.EsAnulacion)
        {
            var original = contexto.Original!;
            // Feature 039: si su saldo a favor ya pagó otra factura, primero se retira esa aplicación en Tesorería.
            if (saldosAFavor is not null && await saldosAFavor.ImpedimentoParaAnularAsync(original.PublicId, ct) is { } usado) return Result.Failure(usado);
            var detalleOriginal = await db.SupplierInvoiceDetails.AsNoTracking().FirstOrDefaultAsync(d => d.DocumentId == original.Id, ct);
            var reversa = await diferencias.DeNotaAsync(original, detalleOriginal?.IsDebitNote == true, await diferencias.AlCostoGuardadoAsync(original, ct),
                documento.Lines.Where(l => !l.IsDeleted).ToList(), -1m, ct);
            var cerrojoDeReversa = await registro.CerrojoDeDiferenciasAsync(documento, reversa, ct);
            if (cerrojoDeReversa.IsFailure) return Result.Failure(cerrojoDeReversa.Error);
            _preparados[documento.PublicId] = new Preparado(new CalculoDeCompra([], TotalesDeCompra.Cero, [], false), null, reversa, cerrojoDeReversa.Value);
            return Result.Success();
        }

        var comunes = await ReglasDeCompra.ComunesAsync(contexto, maestros, ct);
        if (comunes is not null) return Result.Failure(comunes);
        var delDocumento = await DetalleDeLaNotaAsync(documento, ct);
        if (delDocumento.IsFailure) return Result.Failure(delDocumento.Error);
        var detalle = delDocumento.Value;

        if (documento.Lines.Any(l => !l.IsDeleted && l.PriorInvoiceLineId is not null)) return await ValidarContraFacturaAnteriorAsync(contexto, detalle, ct);

        var facturas = await vinculos.OrigenesAsync(documento, DocumentLinkKind.NoteOf, ct);
        if (facturas.Count != 1 || facturas[0].Class != ClaseCorregida)
            return Result.Failure(InventoryErrors.FieldRequired(ClaseCorregida == DocumentClass.SupportDocument ? "supportDocumentPublicId" : "supplierInvoice"));
        var factura = facturas[0];
        var numero = VistaDeDocumentos.NumeroVisible(factura.Prefix, factura.Number);
        if (factura.Status != DocumentStatus.Confirmed) return Result.Failure(ErroresDeCompras.NoteInvoiceNotConfirmed(factura.PublicId, numero));
        if (factura.CounterpartyPersonId != documento.CounterpartyPersonId)
            return Result.Failure(ErroresDeCompras.NoteInvoiceFromOtherSupplier(factura.PublicId, numero));

        var pares = await vinculos.DeAsync(documento, DocumentLinkKind.NoteOf, ct);
        var porLinea = pares.GroupBy(p => p.TargetLineId).ToDictionary(g => g.Key, g => g.First().SourceLineId);
        var vivas = documento.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList();
        foreach (var linea in vivas)
            if (!porLinea.ContainsKey(linea.Id)) return Result.Failure(ErroresDeCompras.NoteLineRequired(linea.LineNumber));

        // Impuestos y retenciones con la foto de la factura, en proporción (E9).
        var numeros = factura.Lines.ToDictionary(l => l.Id, l => l.LineNumber);
        var foto = await db.DocumentTaxLines.AsNoTracking().Where(t => t.DocumentId == factura.Id).OrderBy(t => t.Id).ToListAsync(ct);
        var lineaOriginal = vivas.ToDictionary(l => l.LineNumber, l => numeros.GetValueOrDefault(porLinea[l.Id]));
        var calculado = await calculo.CalcularAsync(documento, contexto.Tipo, ct, CalculoTributarioDeCompra.DesdeLaFoto(foto, numeros), lineaOriginal);
        if (calculado.IsFailure) return Result.Failure(calculado.Error);
        CalculoTributarioDeCompra.AplicarTotales(documento, calculado.Value.Totales);

        if (!detalle.IsDebitNote)
        {
            var restante = await vinculos.RestanteDeFacturaAsync(factura, documento.Id, ct);
            if (documento.Total > restante) return Result.Failure(ErroresDeCompras.NoteExceedsInvoice(restante));
        }

        var alCosto = vivas.ToDictionary(l => l.LineNumber, l => calculado.Value.AlCostoDeLinea(l.LineNumber));
        var pedidas = await diferencias.DeNotaAsync(documento, detalle.IsDebitNote, alCosto, vivas, 1m, ct);
        var cerrojo = await registro.CerrojoDeDiferenciasAsync(documento, pedidas, ct);
        if (cerrojo.IsFailure) return Result.Failure(cerrojo.Error);
        _preparados[documento.PublicId] = new Preparado(calculado.Value, factura, pedidas, cerrojo.Value with { DocumentosDeOrigen = [factura.Id] });
        return Result.Success();
    }

    /// <summary>Feature 039: la nota crédito contra una factura anterior, con los impuestos de esa factura en proporción.</summary>
    private async Task<Result> ValidarContraFacturaAnteriorAsync(ContextoDeEfecto contexto, SupplierInvoiceDetail detalle, CancellationToken ct)
    {
        var documento = contexto.Documento;
        if (detalle.IsDebitNote || Clase != DocumentClass.SupplierNote) return Result.Failure(ErroresDeFacturaAnterior.OnlyCreditNote());
        if (await _anteriores.RevisarNotaAsync(documento, ct) is { } problema) return Result.Failure(problema);

        var ids = ConsumoDeFacturasAnteriores.LineasDe(documento);
        var lineas = await _anteriores.LineasAsync(ids, ct);
        var lineaOriginal = documento.Lines.Where(l => !l.IsDeleted).ToDictionary(l => l.LineNumber, l => lineas[l.PriorInvoiceLineId!.Value].LineNumber);
        var calculado = await calculo.CalcularAsync(documento, contexto.Tipo, ct, await _anteriores.RenglonesAsync(lineas.Values, ct), lineaOriginal);
        if (calculado.IsFailure) return Result.Failure(calculado.Error);
        CalculoTributarioDeCompra.AplicarTotales(documento, calculado.Value.Totales);

        var factura = lineas.Values.First().Invoice!;
        _deAnterior[documento.PublicId] = new DeFacturaAnterior(factura, await _anteriores.DevolucionDeAsync(ids, ct));
        _preparados[documento.PublicId] = new Preparado(calculado.Value, null, [], new PedidoDeCerrojo { FacturasAnteriores = [factura.Id] });
        return Result.Success();
    }

    public override decimal MontoParaAprobar(ContextoDeEfecto contexto) => contexto.Documento.Total;

    public override PedidoDeCerrojo Cerrojo(ContextoDeEfecto contexto) =>
        _preparados.TryGetValue(contexto.Documento.PublicId, out var p)
            ? p.Cerrojo with { Bodegas = base.Cerrojo(contexto).Bodegas.Concat(p.Cerrojo.Bodegas).Distinct().ToList() }
            : base.Cerrojo(contexto);

    public override async Task<Result> AplicarAsync(ContextoDeEfecto contexto, CancellationToken ct)
    {
        var documento = contexto.Documento;
        var p = _preparados[documento.PublicId];
        // Feature 039: con la factura ya bloqueada, otra nota pudo llevarse lo que quedaba.
        if (_deAnterior.ContainsKey(documento.PublicId))
        {
            if (await _anteriores.RevisarNotaAsync(documento, ct) is { } deMas) return Result.Failure(deMas);
        }
        else if (p.Factura is { } corregida && (await DetalleDeLaNotaAsync(documento, ct)) is { IsSuccess: true, Value.IsDebitNote: false }
                 && await vinculos.RestanteDeFacturaAsync(corregida, documento.Id, ct) is var restante && documento.Total > restante)
        {
            return Result.Failure(ErroresDeCompras.NoteExceedsInvoice(restante));
        }
        var registradas = await registro.RegistrarDiferenciasDePrecioAsync(documento, p.Diferencias, ct);
        if (registradas.IsFailure) return Result.Failure(registradas.Error);
        _registradas[documento.PublicId] = registradas.Value;

        var lineas = documento.Lines.Where(l => !l.IsDeleted).ToDictionary(l => l.LineNumber);
        foreach (var r in p.Calculo.Renglones)
            db.DocumentTaxLines.Add(CalculoTributarioDeCompra.Foto(documento.Id, r.Linea is int n && lineas.TryGetValue(n, out var l) ? l.Id : null, r));
        return Result.Success();
    }

    public override async Task<IReadOnlyList<object>> MensajesAsync(ContextoDeEfecto contexto, CancellationToken ct)
    {
        var documento = contexto.Documento;
        if (!_preparados.TryGetValue(documento.PublicId, out var p)) return [];
        var anterior = _deAnterior.GetValueOrDefault(documento.PublicId);
        if (p.Factura is null && anterior is null) return [];
        var detalle = await DetalleDelMensajeAsync(documento, ct);
        if (detalle is null) return [];
        if (anterior is not null) return await MensajesDeFacturaAnteriorAsync(documento, detalle, p.Calculo, anterior.Factura, ct);
        var corregida = p.Factura!;

        // Cada línea hereda la bodega de la recepción de la línea de factura que corrige (o ninguna, si es un servicio).
        var pares = await vinculos.DeAsync(documento, DocumentLinkKind.NoteOf, ct);
        var lineaDeFactura = pares.GroupBy(x => x.TargetLineId).ToDictionary(g => g.Key, g => g.First().SourceLineId);
        var idsDeFactura = lineaDeFactura.Values.Distinct().ToList();
        var bodegas = await db.DocumentLineLinks.AsNoTracking()
            .Where(x => idsDeFactura.Contains(x.TargetLineId))
            .Join(db.DocumentLinks.AsNoTracking(), x => x.DocumentLinkId, l => l.Id, (x, l) => new { x.TargetLineId, l.Kind, l.SourceDocumentId })
            .Where(y => y.Kind == DocumentLinkKind.InvoiceOfReceipt)
            .Join(db.InventoryDocuments.AsNoTracking(), y => y.SourceDocumentId, d => d.Id, (y, d) => new { y.TargetLineId, d.WarehouseId })
            .ToDictionaryAsync(y => y.TargetLineId, y => y.WarehouseId, ct);

        var lineas = documento.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).Select(l =>
        {
            int? bodega = lineaDeFactura.TryGetValue(l.Id, out var lf) && bodegas.TryGetValue(lf, out var b) ? b : null;
            return new EmisionDeInventario.LineaDeFacturaDeProveedor(l.LineNumber, l.ProductId, bodega, bodega is null,
                l.GrossAmount, l.DiscountAmount, l.NetAmount, p.Calculo.AlCostoDeLinea(l.LineNumber));
        }).ToList();

        var signo = detalle.IsDebitNote ? 1m : -1m;
        var contenidos = new List<object>
        {
            await emision.FacturaProveedorRegistradaAsync(documento, detalle, TipoDelMensaje(detalle), [], lineas,
                p.Calculo.Renglones, signo, ct, await CruceDeLaFacturaAsync(corregida, ct)),
        };
        if (_registradas.TryGetValue(documento.PublicId, out var hechas))
            contenidos.AddRange(await EfectoFacturaDeProveedor.AjustesPorRecepcionAsync(emision, db, documento.OperationDate, hechas, ct));
        // Revisión comercial (2026-11-12): si la factura quedó por pagar en Tesorería, la nota ajusta esa deuda (la crédito la baja, la débito la sube).
        if (await PorPagarAsync(documento, detalle, corregida, ct) is { } porPagar) contenidos.Add(porPagar);
        return contenidos;
    }

    /// <summary>
    /// Feature 039: el número con que la factura corregida quedó en la cuenta por pagar —el del proveedor—. Nulo en la nota de un documento soporte,
    /// que cruza con el número propio del soporte.
    /// </summary>
    protected virtual async Task<string?> CruceDeLaFacturaAsync(InventoryDocument factura, CancellationToken ct) =>
        Clase != DocumentClass.SupplierNote ? null
            : await db.SupplierInvoiceDetails.AsNoTracking().Where(d => d.DocumentId == factura.Id).Select(d => d.SupplierPrefix + d.SupplierNumber).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Feature 039: la nota de una factura anterior a Contabilidad —cruzada con el número de esa factura, por la bodega de la devolución, así la
    /// mercancía por facturar que dejó la devolución queda en cero— y a Tesorería, que decide cuánto baja una deuda y cuánto es saldo a favor.
    /// </summary>
    private async Task<IReadOnlyList<object>> MensajesDeFacturaAnteriorAsync(InventoryDocument documento, SupplierInvoiceDetail detalle, CalculoDeCompra calculado,
        PriorSupplierInvoice factura, CancellationToken ct)
    {
        var lineas = documento.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).Select(l => new EmisionDeInventario.LineaDeFacturaDeProveedor(
            l.LineNumber, l.ProductId, documento.WarehouseId, false, l.GrossAmount, l.DiscountAmount, l.NetAmount, calculado.AlCostoDeLinea(l.LineNumber))).ToList();
        var contenidos = new List<object>
        {
            await emision.FacturaProveedorRegistradaAsync(documento, detalle, TipoDelMensaje(detalle), [], lineas, calculado.Renglones, -1m, ct, factura.CrossDocumentNumber),
        };
        if (documento.AmountDue > 0m && await ProveedorAsync(detalle, ct) is { } proveedor)
            contenidos.Add(new IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.NotaDeProveedorPorPagarV1
            {
                NotePublicId = documento.PublicId, NoteNumber = $"{documento.Prefix}{documento.Number}",
                Kind = IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.ClasesDeNotaPorPagar.Credito,
                InvoicePublicId = factura.PublicId, InvoiceNumber = factura.NumeroVisible, InvoiceCrossNumber = factura.CrossDocumentNumber, IsPriorInvoice = true,
                SupplierDocumentNumber = detalle.NumeroVisible, SupplierPersonPublicId = proveedor, IssueDate = detalle.IssueDate, DueDate = detalle.DueDate ?? detalle.IssueDate,
                Total = documento.Total, WithholdingTotal = documento.WithholdingTotal, AmountDue = documento.AmountDue,
            });
        return contenidos;
    }

    private Task<Guid?> ProveedorAsync(SupplierInvoiceDetail detalle, CancellationToken ct) =>
        db.People.AsNoTracking().IgnoreQueryFilters().Where(x => x.Id == detalle.SupplierPersonId).Select(x => (Guid?)x.PublicId).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Feature 039: ¿la nota llega a Tesorería? La crédito del proveedor, siempre (si la factura fue de contado o ya se pagó, lo acreditado es saldo a
    /// favor); la débito y la de un documento soporte, sólo si la factura quedó por pagar.
    /// </summary>
    private async Task<bool> LlegaATesoreriaAsync(SupplierInvoiceDetail detalle, InventoryDocument factura, CancellationToken ct) =>
        (Clase == DocumentClass.SupplierNote && !detalle.IsDebitNote) || await FacturaQuedoPorPagarAsync(factura, ct);

    /// <summary>
    /// ¿La factura (o el documento soporte) que corrige quedó por pagar en Tesorería? Lo mismo que decide <c>EfectoFacturaDeProveedor</c> al emitir
    /// <c>FacturaDeProveedorPorPagar</c>: a crédito y con algo por pagar. (nuevo)
    /// </summary>
    protected virtual async Task<bool> FacturaQuedoPorPagarAsync(InventoryDocument factura, CancellationToken ct) =>
        factura.AmountDue > 0m && await db.SupplierInvoiceDetails.AsNoTracking().AnyAsync(d => d.DocumentId == factura.Id && d.IsCredit, ct);

    /// <summary>
    /// <c>NotaDeProveedorPorPagar</c> v1 a Tesorería (revisión comercial del 2026-11-12): la nota sobre una factura que quedó por pagar, con su clase, lo que
    /// cambia la deuda (total menos retenciones) y la fecha de pago de la factura. Nula si la factura no quedó por pagar o la nota no cambia nada. (nuevo)
    /// </summary>
    private async Task<object?> PorPagarAsync(InventoryDocument nota, SupplierInvoiceDetail detalle, InventoryDocument factura, CancellationToken ct)
    {
        if (nota.AmountDue <= 0m || !await LlegaATesoreriaAsync(detalle, factura, ct)) return null;
        var proveedor = await ProveedorAsync(detalle, ct);
        if (proveedor is null) return null;
        var vence = await db.SupplierInvoiceDetails.AsNoTracking().Where(d => d.DocumentId == factura.Id).Select(d => d.DueDate).FirstOrDefaultAsync(ct)
                    ?? factura.DueDate ?? detalle.DueDate ?? detalle.IssueDate;
        return new IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.NotaDeProveedorPorPagarV1
        {
            NotePublicId = nota.PublicId, NoteNumber = $"{nota.Prefix}{nota.Number}",
            Kind = detalle.IsDebitNote
                ? IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.ClasesDeNotaPorPagar.Debito
                : IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.ClasesDeNotaPorPagar.Credito,
            InvoicePublicId = factura.PublicId, InvoiceNumber = $"{factura.Prefix}{factura.Number}", InvoiceCrossNumber = await CruceDeLaFacturaAsync(factura, ct),
            SupplierDocumentNumber = $"{detalle.SupplierPrefix}{detalle.SupplierNumber}", SupplierPersonPublicId = proveedor.Value,
            IssueDate = detalle.IssueDate, DueDate = vence, Total = nota.Total, WithholdingTotal = nota.WithholdingTotal, AmountDue = nota.AmountDue,
        };
    }

    public override async Task<Result> RevertirAsync(ContextoDeEfecto contexto, CancellationToken ct)
    {
        if (saldosAFavor is not null && await saldosAFavor.BloquearPorAnulacionAsync(contexto.Original!.PublicId, ct) is { } usado) return Result.Failure(usado);
        var p = _preparados[contexto.Documento.PublicId];
        var registradas = await registro.RegistrarDiferenciasDePrecioAsync(contexto.Documento, p.Diferencias, ct);
        if (registradas.IsFailure) return Result.Failure(registradas.Error);
        _registradas[contexto.Documento.PublicId] = registradas.Value;

        var detalle = await db.SupplierInvoiceDetails.FirstOrDefaultAsync(d => d.DocumentId == contexto.Original!.Id, ct);
        if (detalle is not null) detalle.IsReleased = true;
        return Result.Success();
    }

    public override async Task<IReadOnlyList<object>> MensajesDeAnulacionAsync(ContextoDeEfecto contexto, CancellationToken ct)
    {
        var contenidos = new List<object>(await emision.AnulacionAsync(contexto.Documento, contexto.Original!, [], ct));
        if (_registradas.TryGetValue(contexto.Documento.PublicId, out var hechas))
            contenidos.AddRange(await EfectoFacturaDeProveedor.AjustesPorRecepcionAsync(emision, db, contexto.Documento.OperationDate, hechas, ct));
        // Revisión comercial (2026-11-12): si la nota había ajustado la deuda en Tesorería, su anulación lo revierte (Tesorería sabe qué hizo por su recibo).
        var original = contexto.Original!;
        if (ConsumoDeFacturasAnteriores.LineasDe(original) is { Count: > 0 } anterioresDeLaNota)
        {
            var anterior = (await _anteriores.LineasAsync(anterioresDeLaNota, ct)).Values.Select(l => l.Invoice).FirstOrDefault();
            if (anterior is not null && original.AmountDue > 0m)
                contenidos.Add(new IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.AnulacionDeNotaDeProveedorV1
                {
                    NotePublicId = original.PublicId, NoteNumber = $"{original.Prefix}{original.Number}",
                    Kind = IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.ClasesDeNotaPorPagar.Credito,
                    InvoicePublicId = anterior.PublicId, InvoiceNumber = anterior.NumeroVisible, Total = original.Total, AmountDue = original.AmountDue,
                    Reason = contexto.Documento.Reason ?? contexto.Documento.Notes,
                });
            return contenidos;
        }
        var factura = (await vinculos.OrigenesAsync(original, DocumentLinkKind.NoteOf, ct)).FirstOrDefault(f => f.Class == ClaseCorregida);
        if (factura is not null && original.AmountDue > 0m && await DetalleDelMensajeAsync(original, ct) is { } detalle
            && await LlegaATesoreriaAsync(detalle, factura, ct))
            contenidos.Add(new IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.AnulacionDeNotaDeProveedorV1
            {
                NotePublicId = original.PublicId, NoteNumber = $"{original.Prefix}{original.Number}",
                Kind = detalle.IsDebitNote
                    ? IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.ClasesDeNotaPorPagar.Debito
                    : IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.ClasesDeNotaPorPagar.Credito,
                InvoicePublicId = factura.PublicId, InvoiceNumber = $"{factura.Prefix}{factura.Number}", Total = original.Total, AmountDue = original.AmountDue,
                Reason = contexto.Documento.Reason ?? contexto.Documento.Notes,
            });
        return contenidos;
    }
}
