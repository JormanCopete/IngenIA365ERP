using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Taxation;
using IngenIA365ERP.Application.Core.Taxes;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Taxes;
using Microsoft.EntityFrameworkCore;
using ClaseContable = IngenIA365ERP.Domain.Enums.Accounting.TaxKind;
using ImpuestoCore = IngenIA365ERP.Domain.Enums.Core.TaxKind;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>La cuenta, el centro y el concepto que se usaron la última vez. (nuevo)</summary>
public sealed record UltimaImputacion(int? AccountId, int? CostCenterId, int? WithholdingConceptId);

/// <summary>
/// Lo que se propone para no digitar dos veces lo mismo (feature 039, D1): la cuenta y el centro de cada línea, los últimos con ese proveedor y esa
/// descripción —o los últimos con ese proveedor, si la descripción es nueva—, y la cuenta de cada retención, la última usada con esa tarifa o la única
/// del plan que la lleva. Todo se puede cambiar. (nuevo)
/// </summary>
public sealed class PropuestasDeLaFactura(IApplicationDbContext db, LectorDeCatalogoTributario catalogo)
{
    private const int LineasQueSeMiran = 400;

    public async Task<IReadOnlyList<UltimaImputacion?>> ImputacionesAsync(int? proveedorId, IReadOnlyList<string> descripciones, CancellationToken ct)
    {
        if (proveedorId is not { } proveedor || descripciones.Count == 0) return descripciones.Select(_ => (UltimaImputacion?)null).ToList();
        var usadas = await (from l in db.ServiceInvoiceLines.AsNoTracking()
                            join f in db.ServiceInvoices.AsNoTracking() on l.ServiceInvoiceId equals f.Id
                            join a in db.ChartOfAccounts.AsNoTracking() on l.AccountId equals a.Id
                            where f.SupplierPersonId == proveedor && f.Status == ServiceInvoiceStatus.Confirmed && a.IsActive && a.IsMovement
                            orderby f.IssueDate descending, f.Id descending, l.LineNumber
                            select new { l.DescriptionKey, Imputacion = new UltimaImputacion(a.Id, l.CostCenterId, l.WithholdingConceptId) }).Take(LineasQueSeMiran).ToListAsync(ct);
        // Lo de esa misma descripción, después los valores fijados para el proveedor y por último lo de la última vez.
        var fijados = await db.ServiceInvoiceDefaults.AsNoTracking().Include(d => d.Account).FirstOrDefaultAsync(d => d.SupplierPersonId == proveedor, ct);
        var cuentaFija = fijados?.Account is { IsActive: true, IsMovement: true } ? fijados.AccountId : null;
        var ultima = usadas.FirstOrDefault()?.Imputacion;
        var propuesta = fijados is null ? ultima : new UltimaImputacion(cuentaFija ?? ultima?.AccountId, fijados.CostCenterId ?? (cuentaFija is null ? ultima?.CostCenterId : null),
            fijados.WithholdingConceptId ?? ultima?.WithholdingConceptId);
        return descripciones.Select(d =>
        {
            var clave = ServiceInvoiceLine.Clave(d);
            return usadas.FirstOrDefault(u => u.DescriptionKey == clave)?.Imputacion ?? propuesta;
        }).ToList();
    }

    /// <summary>
    /// Las retenciones según el perfil del proveedor, el concepto de cada línea y el catálogo vigente. A un autorretenedor no se le propone ninguna en la
    /// fuente (la practica él mismo). En una nota, las de la factura en proporción a lo que se devuelve.
    /// </summary>
    public async Task<Result<(IReadOnlyList<ServiceInvoiceTax> Retenciones, IReadOnlyList<string> Notas)>> RetencionesAsync(FacturaArmada armada, CancellationToken ct)
    {
        var f = armada.Factura;
        if (armada.Corregida is { } original) return Result.Success(await EnProporcionAsync(f, original, ct));

        var notas = new List<string>();
        var foto = await catalogo.FotoAsync(f.IssueDate, ct);
        if (foto.IsFailure) return Result.Failure<(IReadOnlyList<ServiceInvoiceTax>, IReadOnlyList<string>)>(foto.Error);
        // El concepto de la línea; si no lo dice, el del proveedor y, si no tiene, el de la configuración.
        var delProveedor = await db.ServiceInvoiceDefaults.AsNoTracking().Where(d => d.SupplierPersonId == f.SupplierPersonId).Select(d => d.WithholdingConceptId).FirstOrDefaultAsync(ct);
        var conceptoPorDefecto = delProveedor ?? (armada.Configuracion.ConceptoDeRetencion is { } codigo
            ? foto.Value.Conceptos.FirstOrDefault(c => string.Equals(c.Code, codigo, StringComparison.OrdinalIgnoreCase))?.Id
            : null);

        var cobraIva = f.Taxes.Any(t => !t.IsWithholding && t.Kind == ImpuestoCore.Iva && t.Amount != 0m);
        var perfil = PerfilDeLaPersona.De(armada.Proveedor);
        // La factura manda sobre la ficha: si cobró IVA es responsable, y si dice que es autorretenedor, lo es.
        perfil = perfil with { IsVatResponsible = perfil.IsVatResponsible || cobraIva, IsSelfWithholder = f.SupplierIsSelfWithholder };

        var entrada = new EntradaTributaria
        {
            Fecha = f.IssueDate,
            Perspectiva = TaxAppliesTo.Purchases,
            Vendedor = perfil,
            Comprador = foto.Value.Cooperativa,
            MunicipioDane = f.MunicipalityDaneCode,
            Lineas = f.Lines.OrderBy(l => l.LineNumber).Select(l => new LineaTributaria(l.LineNumber, l.NetAmount, 1m, VatSaleTreatment.Taxed,
                f.Taxes.Where(t => t.LineNumber == l.LineNumber && t.TaxDefinitionId is not null && t.TaxRateCode is not null)
                    .Select(t => new ImpuestoDeLinea(t.TaxDefinitionId!.Value, t.TaxRateCode)).ToList(),
                l.WithholdingConceptId ?? conceptoPorDefecto)).ToList(),
        };
        var resultado = MotorTributario.Calcular(foto.Value, entrada);
        notas.AddRange(resultado.Rechazos.Select(r => r.Mensaje));

        if (f.SupplierIsSelfWithholder) notas.Add("El proveedor es autorretenedor: no se le practica retención en la fuente.");
        else if (f.Lines.All(l => l.WithholdingConceptId is null) && conceptoPorDefecto is null)
            notas.Add("Elija el concepto de retención de las líneas para proponer la retención en la fuente.");

        var propuestas = new List<ServiceInvoiceTax>();
        foreach (var r in resultado.Renglones.Where(r => r.EsRetencion && r.Amount != 0m))
        {
            if (r.Kind == ImpuestoCore.ReteFuente && f.SupplierIsSelfWithholder) continue;
            var (b, valor) = (r.Base, r.Amount);
            if (r.Kind == ImpuestoCore.ReteIva)
            {
                // Sobre el IVA que de verdad trae la factura, que por redondeo puede no ser base × tarifa.
                b = f.Taxes.Where(t => !t.IsWithholding && t.Kind == ImpuestoCore.Iva).Sum(t => t.Amount);
                valor = decimal.Round(b * (r.Rate ?? 0m), foto.Value.DecimalesDeMonto, MidpointRounding.AwayFromZero);
            }
            var tarifa = foto.Value.Tarifas.First(t => t.Id == r.TaxRateId);
            propuestas.Add(new ServiceInvoiceTax
            {
                IsWithholding = true, Kind = r.Kind, TaxDefinitionId = r.TaxDefinitionId, TaxRateId = r.TaxRateId, TaxRateCode = r.TaxRateCode, DianTaxCode = r.DianTaxCode,
                Name = tarifa.Name.Length <= 100 ? tarifa.Name : tarifa.Name[..100], WithholdingConceptId = r.WithholdingConceptId, Base = b, Rate = r.Rate, Amount = valor,
            });
        }
        await PonerCuentasAsync(propuestas, f.PostingDate, ct);
        // Lo que se evaluó y no aplicó (bajo la base mínima, sin tarifa en el municipio) se dice: así nadie cree que se olvidó.
        notas.AddRange(resultado.Omisiones.Where(o => !o.StartsWith("Línea", StringComparison.Ordinal)));
        return Result.Success<(IReadOnlyList<ServiceInvoiceTax>, IReadOnlyList<string>)>((propuestas, notas));
    }

    private async Task<(IReadOnlyList<ServiceInvoiceTax>, IReadOnlyList<string>)> EnProporcionAsync(ServiceInvoice nota, ServiceInvoice original, CancellationToken ct)
    {
        var practicadas = await db.ServiceInvoiceTaxes.AsNoTracking().Where(t => t.ServiceInvoiceId == original.Id && t.IsWithholding).OrderBy(t => t.Id).ToListAsync(ct);
        var subtotal = nota.Lines.Sum(l => l.NetAmount);
        if (practicadas.Count == 0 || original.Subtotal == 0m || subtotal == 0m) return ([], []);
        var parte = Math.Min(1m, subtotal / original.Subtotal);
        var propuestas = practicadas.Select(t => new ServiceInvoiceTax
        {
            IsWithholding = true, Kind = t.Kind, TaxDefinitionId = t.TaxDefinitionId, TaxRateId = t.TaxRateId, TaxRateCode = t.TaxRateCode, DianTaxCode = t.DianTaxCode, Name = t.Name,
            WithholdingConceptId = t.WithholdingConceptId, Rate = t.Rate, AccountId = t.AccountId,
            Base = decimal.Round(t.Base * parte, 2, MidpointRounding.AwayFromZero), Amount = decimal.Round(t.Amount * parte, 2, MidpointRounding.AwayFromZero),
        }).ToList();
        return (propuestas, ["Las retenciones de la factura, en proporción a lo que se devuelve."]);
    }

    private async Task PonerCuentasAsync(List<ServiceInvoiceTax> retenciones, DateOnly fecha, CancellationToken ct)
    {
        if (retenciones.Count == 0) return;
        var codigos = retenciones.Select(r => r.TaxRateCode).Distinct().ToList();
        var usadas = await (from t in db.ServiceInvoiceTaxes.AsNoTracking()
                            join f in db.ServiceInvoices.AsNoTracking() on t.ServiceInvoiceId equals f.Id
                            join a in db.ChartOfAccounts.AsNoTracking() on t.AccountId equals a.Id
                            where t.IsWithholding && codigos.Contains(t.TaxRateCode) && f.Status == ServiceInvoiceStatus.Confirmed && a.IsActive && a.IsMovement
                            orderby f.Id descending
                            select new { t.TaxRateCode, t.Kind, AccountId = a.Id }).Take(LineasQueSeMiran).ToListAsync(ct);
        List<ChartOfAccount>? delPlan = null;
        foreach (var r in retenciones)
        {
            r.AccountId = usadas.FirstOrDefault(u => u.TaxRateCode == r.TaxRateCode && u.Kind == r.Kind)?.AccountId;
            if (r.AccountId is not null) continue;
            delPlan ??= await db.ChartOfAccounts.AsNoTracking().Include(c => c.TaxRates).Where(c => c.IsMovement && c.IsActive && c.TaxKind != ClaseContable.None).ToListAsync(ct);
            var clase = r.Kind switch
            {
                ImpuestoCore.ReteFuente => ClaseContable.Withholding, ImpuestoCore.ReteIva => ClaseContable.VatWithholding, ImpuestoCore.ReteIca => ClaseContable.IcaWithholding,
                _ => ClaseContable.None,
            };
            var candidatas = delPlan.Where(c => c.TaxKind == clase && Rules.CuentaParaReglas.TarifaVigenteDe(c, fecha) == r.Rate).Take(2).ToList();
            if (clase != ClaseContable.None && candidatas.Count == 1) r.AccountId = candidatas[0].Id;
        }
    }
}
