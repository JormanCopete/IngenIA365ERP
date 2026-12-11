using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Entities.Inventory.Purchasing;
using IngenIA365ERP.Domain.Inventory.Parameters;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Purchasing.Common;

/// <summary>
/// El XML del proveedor como control (2026-11-14, decisiones del dueño), el mismo para la compra directa y, desde el 2026-12-10, para la factura
/// del proveedor que se registra contra sus recepciones: lo que no cuadra exige una nota aclaratoria; las equivalencias marcadas se recuerdan y
/// cada producto sin la unidad del proveedor levanta <c>Compras.ProductoPorRevisar</c>. Salió de <see cref="ConfirmDirectPurchaseCommandHandler"/>
/// sin cambiar lo que hace. (nuevo)
/// </summary>
public static class ControlDelXmlDeCompra
{
    /// <summary>La tolerancia frente al XML cuando el parámetro no se puede leer (su defecto).</summary>
    public const decimal ToleranciaPorDefecto = 1m;

    /// <summary>
    /// Lo que no cuadra con el XML (nulo si todo cuadra): un descuento o cargo de la cabecera, el IVA o el total antes de retenciones del ERP
    /// a más de <c>Compras.ToleranciaFrenteAlXml</c> de los del XML, o productos que no tienen la unidad en que factura el proveedor.
    /// </summary>
    public static async Task<Error?> RevisarAsync(ILectorDeParametros? parametros, DirectPurchaseXmlRequest xml, decimal impuestos, decimal total,
        DateOnly? fecha, CancellationToken ct)
    {
        var tolerancia = await ToleranciaAsync(parametros, fecha ?? DateOnly.FromDateTime(DateTime.Today), ct);
        var motivos = new List<string>();
        if (xml.HeaderDiscount > 0m || xml.HeaderCharges > 0m)
            motivos.Add($"El XML trae {(xml.HeaderDiscount > 0m ? $"un descuento de {xml.HeaderDiscount:N2}" : $"cargos de {xml.HeaderCharges:N2}")} a nivel de la factura, que no se reparte a las líneas.");
        if (Math.Abs(impuestos - xml.TaxTotal) > tolerancia)
            motivos.Add($"El IVA que calcula el ERP ({impuestos:N2}) difiere del XML ({xml.TaxTotal:N2}).");
        if (Math.Abs(total - xml.TaxInclusive) > tolerancia)
            motivos.Add($"El total antes de retenciones que calcula el ERP ({total:N2}) difiere del XML ({xml.TaxInclusive:N2}).");
        var sinUnidad = (xml.Lines ?? []).Count(l => l.UnitNotInProduct);
        if (sinUnidad > 0)
            motivos.Add(sinUnidad == 1 ? "Un producto no tiene la unidad en que factura el proveedor." : $"{sinUnidad} productos no tienen la unidad en que factura el proveedor.");
        return motivos.Count == 0 ? null : ErroresDeCompras.XmlClarificationRequired(motivos, impuestos, xml.TaxTotal, total, xml.TaxInclusive);
    }

    /// <summary><c>Compras.ToleranciaFrenteAlXml</c> a la fecha; sin lector o sin valor legible, su defecto.</summary>
    public static async Task<decimal> ToleranciaAsync(ILectorDeParametros? parametros, DateOnly fecha, CancellationToken ct)
    {
        if (parametros is null) return ToleranciaPorDefecto;
        var leido = await parametros.LeerComoAsync<decimal>(ParametrosDeInventario.Modulo, ParametrosDeInventario.ComprasToleranciaFrenteAlXml, fecha, ct: ct);
        return leido.IsSuccess && leido.Value >= 0m ? leido.Value : ToleranciaPorDefecto;
    }

    /// <summary>
    /// Recuerda las equivalencias marcadas (código del proveedor → producto y empaque) y levanta <c>Compras.ProductoPorRevisar</c> por cada
    /// producto que no tiene la unidad del proveedor. En la transacción de la compra.
    /// </summary>
    public static async Task DespuesAsync(IApplicationDbContext db, IAlertas? alertas, int proveedorId, IReadOnlyList<DirectPurchaseXmlLineRequest> lineas,
        string? nota, SupplierDocumentRequest? documento, CancellationToken ct)
    {
        var publicos = lineas.Select(l => l.ProductPublicId).Distinct().ToList();
        var productos = await db.Products.AsNoTracking().Where(p => publicos.Contains(p.PublicId))
            .Select(p => new { p.Id, p.PublicId, p.Code, p.Name }).ToDictionaryAsync(p => p.PublicId, ct);
        var ids = productos.Values.Select(p => p.Id).ToList();
        var empaques = await db.ProductUnits.AsNoTracking().Where(u => ids.Contains(u.ProductId))
            .Select(u => new { u.Id, u.ProductId, UnitPublicId = u.Unit!.PublicId, UnitCode = u.Unit.Code }).ToListAsync(ct);

        // 2026-12-11 (decisión del dueño): sin código del proveedor, la equivalencia se recuerda por la descripción del XML.
        var recordar = lineas.Where(l => l.Remember && productos.ContainsKey(l.ProductPublicId)
                                         && SupplierItemCode.ClaveDeLinea(l.SupplierItemCode, l.Description) is not null)
            .Select(l =>
            {
                var p = productos[l.ProductPublicId];
                var empaque = empaques.FirstOrDefault(u => u.ProductId == p.Id && u.UnitPublicId == l.UnitPublicId);
                return new EquivalenciaARecordar(SupplierItemCode.ClaveDeLinea(l.SupplierItemCode, l.Description)!, p.Id, empaque?.Id);
            }).ToList();
        if (recordar.Count > 0)
        {
            await EquivalenciasDelProveedor.RecordarAsync(db, proveedorId, recordar, ct);
            await db.SaveChangesAsync(ct);
        }

        if (alertas is null) return;
        var proveedor = await db.People.AsNoTracking().IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == proveedorId, ct);
        var nombre = proveedor is null ? "El proveedor" : Pos.BorradorDelPos.Nombre(proveedor);
        var factura = documento is null ? string.Empty : $" en la factura {documento.Prefix}{documento.Number}";
        foreach (var l in lineas.Where(l => l.UnitNotInProduct && productos.ContainsKey(l.ProductPublicId))
                     .GroupBy(l => (l.ProductPublicId, l.XmlUnitCode)).Select(g => g.First()))
        {
            var p = productos[l.ProductPublicId];
            var unidadDelXml = string.IsNullOrWhiteSpace(l.XmlUnitCode) ? "(sin unidad)" : l.XmlUnitCode.Trim();
            var elegida = empaques.FirstOrDefault(u => u.ProductId == p.Id && u.UnitPublicId == l.UnitPublicId)?.UnitCode ?? "su unidad base";
            await alertas.LevantarAsync(new AlertaALevantar(TiposDeAlerta.ProductoPorRevisar,
                $"Revisar el producto {p.Code}: el proveedor lo factura en «{unidadDelXml}»",
                $"{nombre} facturó {p.Code} · {p.Name}{factura} en la unidad «{unidadDelXml}», que el producto no tiene. Quien la registró la dejó en "
                + $"{elegida}{(string.IsNullOrWhiteSpace(nota) ? "" : $" con esta nota: «{nota}»")}. Revise el producto y agregue la unidad con su factor si corresponde.",
                "InventoryProduct", p.PublicId, DedupKey: $"{TiposDeAlerta.ProductoPorRevisar}:{p.PublicId:N}:{unidadDelXml}", ModuloDeOrigen: "Inventory"), ct);
        }
    }
}
