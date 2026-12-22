using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Core.Taxes;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;
using ImpuestoCore = IngenIA365ERP.Domain.Enums.Core.TaxKind;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>La factura armada desde la entrada (sin seguimiento) y lo que se leyó para armarla. (nuevo)</summary>
public sealed record FacturaArmada(ServiceInvoice Factura, Person Proveedor, ConfiguracionVigente Configuracion, ServiceInvoice? Corregida);

/// <summary>
/// Convierte lo digitado en una factura de servicios (feature 039, D1): resuelve proveedor, sucursal, cuentas, centros, conceptos e impuestos del
/// catálogo. La usan por igual guardar, la vista previa del asiento y la propuesta de retenciones, para que las tres digan lo mismo. Lo que se puede
/// corregir después (una línea sin cuenta) no es error aquí: lo dice el asiento. (nuevo)
/// </summary>
public sealed class ConstructorDeFactura(IApplicationDbContext db, IDateTimeService reloj, IUserBranchScope alcance, ConfiguracionDeFacturasDeServicios configuracion)
{
    /// <summary>El código DIAN del IVA y del impuesto al consumo, para nombrarlos aunque el catálogo no los tenga.</summary>
    private static readonly Dictionary<string, (ImpuestoCore Clase, string Nombre)> Conocidos = new(StringComparer.Ordinal)
    {
        ["01"] = (ImpuestoCore.Iva, "IVA"), ["04"] = (ImpuestoCore.Inc, "Impuesto al consumo"), ["03"] = (ImpuestoCore.Ica, "ICA"),
    };

    public async Task<Result<FacturaArmada>> ArmarAsync(ServiceInvoiceInput e, CancellationToken ct)
    {
        if (e.SupplierPublicId is not { } proveedorPublico) return Falla(ErroresDeFacturaDeServicios.SupplierRequired);
        var proveedor = await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.PublicId == proveedorPublico, ct);
        if (proveedor is null) return Falla(ErroresDeFacturaDeServicios.SupplierNotFound);

        if (e.IssueDate > reloj.HoyLocal) return Falla(ErroresDeFacturaDeServicios.IssueDateInFuture(reloj.HoyLocal));
        if ((e.IsCredit && e.DueDate is null && !EsNota(e.Kind)) || (e.DueDate is { } vence && vence < e.IssueDate))
            return Falla(ErroresDeFacturaDeServicios.DueDateInvalid(e.IssueDate));

        var cufe = ServiceInvoice.NormalizarCufe(e.Cufe);
        if (cufe is not null && (cufe.Length != ServiceInvoice.LargoDelCufe || !cufe.All(Uri.IsHexDigit))) return Falla(ErroresDeFacturaDeServicios.CufeInvalid);
        var numero = ServiceInvoice.NormalizarNumero(e.Number);
        if (numero.Length == 0 && NumeraElProveedor(e.Kind)) return Falla(ErroresDeFacturaDeServicios.NumberRequired);

        var config = await configuracion.LeerAsync(e.PostingDate, ct);
        if (config.IsFailure) return Falla(config.Error);

        ServiceInvoice? corregida = null;
        if (EsNota(e.Kind))
        {
            if (e.CorrectsPublicId is not { } corrige) return Falla(ErroresDeFacturaDeServicios.CorrectsRequired);
            corregida = await db.ServiceInvoices.AsNoTracking().FirstOrDefaultAsync(f => f.PublicId == corrige, ct);
            var esperada = e.Kind == ServiceInvoiceKind.CreditNote ? ServiceInvoiceKind.Invoice : ServiceInvoiceKind.SupportDocument;
            if (corregida is null || corregida.Kind != esperada || corregida.Status != ServiceInvoiceStatus.Confirmed || corregida.SupplierPersonId != proveedor.Id)
                return Falla(ErroresDeFacturaDeServicios.CorrectsInvalid);
        }

        var sucursal = await SucursalAsync(e.BranchPublicId, ct);
        if (sucursal is null) return Falla(ErroresDeFacturaDeServicios.BranchNotFound);
        var municipio = string.IsNullOrWhiteSpace(e.MunicipalityDaneCode) ? null : e.MunicipalityDaneCode.Trim();
        if (municipio is not null && !await db.Cities.AsNoTracking().AnyAsync(c => c.DaneCode == municipio, ct)) return Falla(ErroresDeFacturaDeServicios.MunicipalityNotFound);

        // ------------------------------------------------------------------------- referencias de una vez --
        var codigos = e.Lines.Select(l => l.AccountCode).Concat(e.Lines.SelectMany(l => l.Taxes).Select(t => t.AccountCode)).Concat(e.Withholdings.Select(w => w.AccountCode))
            .Concat([e.DiscountAccountCode, e.ChargeAccountCode, e.PrepaidAccountCode])
            .Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).Distinct().ToList();
        var cuentas = codigos.Count == 0 ? [] : await db.ChartOfAccounts.AsNoTracking().Where(c => codigos.Contains(c.Code)).ToDictionaryAsync(c => c.Code, StringComparer.Ordinal, ct);
        var centrosPedidos = e.Lines.Where(l => l.CostCenterPublicId is not null).Select(l => l.CostCenterPublicId!.Value).Distinct().ToList();
        var centros = centrosPedidos.Count == 0 ? [] : await db.CostCenters.AsNoTracking().Where(c => centrosPedidos.Contains(c.PublicId)).ToDictionaryAsync(c => c.PublicId, c => c.Id, ct);
        var conceptosPedidos = e.Lines.Where(l => l.WithholdingConceptPublicId is not null).Select(l => l.WithholdingConceptPublicId!.Value).Distinct().ToList();
        var conceptos = conceptosPedidos.Count == 0 ? [] : await db.WithholdingConcepts.AsNoTracking().Where(c => conceptosPedidos.Contains(c.PublicId)).ToDictionaryAsync(c => c.PublicId, c => c.Id, ct);
        var impuestos = await db.TaxDefinitions.AsNoTracking().Where(t => t.IsActive && !t.IsWithholding && t.DianTaxCode != null).ToListAsync(ct);
        var ids = impuestos.Select(i => i.Id).ToList();
        var tarifas = await db.TaxRates.AsNoTracking()
            .Where(r => ids.Contains(r.TaxDefinitionId) && r.ValidFrom <= e.IssueDate && (r.ValidTo == null || r.ValidTo >= e.IssueDate)).ToListAsync(ct);

        Error? falta = null;
        int? Cuenta(string? codigo, int linea)
        {
            if (string.IsNullOrWhiteSpace(codigo)) return null;
            if (cuentas.TryGetValue(codigo.Trim(), out var cuenta)) return cuenta.Id;
            falta ??= ErroresDeFacturaDeServicios.AccountNotFound(linea, codigo.Trim());
            return null;
        }

        var semanal = e.IsWeekly && e.Kind == ServiceInvoiceKind.SupportDocument;
        var factura = new ServiceInvoice
        {
            Kind = e.Kind,
            Source = e.Source,
            SupplierPersonId = proveedor.Id,
            Prefix = ServiceInvoice.NormalizarNumero(e.Prefix),
            Number = numero.Length == 0 ? null : numero,
            Cufe = cufe,
            IssueDate = e.IssueDate,
            PostingDate = e.PostingDate,
            DueDate = e.DueDate,
            IsCredit = e.IsCredit,
            SupplierIsSelfWithholder = e.SupplierIsSelfWithholder || proveedor.IsSelfWithholder,
            BranchId = sucursal.Id,
            MunicipalityDaneCode = municipio ?? sucursal.MunicipalityDaneCode,
            Description = Recortar(string.IsNullOrWhiteSpace(e.Description) ? e.Lines.FirstOrDefault()?.Description : e.Description, 200),
            GroupEntryLines = e.GroupEntryLines,
            HeaderDiscount = Centavos(e.HeaderDiscount),
            HeaderCharge = Centavos(e.HeaderCharge),
            Prepaid = Centavos(e.Prepaid),
            DeclaredTotal = e.Total is { } total ? Centavos(total) : null,
            DiscountAccountId = Cuenta(e.DiscountAccountCode, 0),
            ChargeAccountId = Cuenta(e.ChargeAccountCode, 0),
            PrepaidAccountId = Cuenta(e.PrepaidAccountCode, 0),
            CorrectsInvoiceId = corregida?.Id,
            CorrectionConceptCode = e.Kind == ServiceInvoiceKind.SupportAdjustmentNote && !string.IsNullOrWhiteSpace(e.CorrectionConceptCode) ? e.CorrectionConceptCode.Trim() : null,
            PeriodFrom = semanal ? ServiceInvoice.LunesDe(e.IssueDate) : null,
            PeriodTo = semanal ? e.IssueDate : null,
            PayableAccountId = corregida?.PayableAccountId,
        };

        for (var i = 0; i < e.Lines.Count; i++)
        {
            var l = e.Lines[i];
            var n = i + 1;
            if (l.CostCenterPublicId is { } c && !centros.ContainsKey(c)) return Falla(ErroresDeFacturaDeServicios.CostCenterNotFound);
            if (l.WithholdingConceptPublicId is { } w && !conceptos.ContainsKey(w)) return Falla(ErroresDeFacturaDeServicios.WithholdingConceptNotFound);
            var neto = Centavos(l.NetAmount ?? (l.Quantity * l.UnitPrice) - l.Discount);
            factura.Lines.Add(new ServiceInvoiceLine
            {
                LineNumber = n,
                Description = Recortar(l.Description, ServiceInvoiceLine.LargoDeDescripcion),
                DescriptionKey = Recortar(ServiceInvoiceLine.Clave(l.Description), ServiceInvoiceLine.LargoDeDescripcion),
                Quantity = l.Quantity,
                UnitPrice = l.UnitPrice,
                Discount = Centavos(l.Discount),
                NetAmount = neto,
                AccountId = Cuenta(l.AccountCode, n),
                CostCenterId = l.CostCenterPublicId is { } centro ? centros[centro] : null,
                WithholdingConceptId = l.WithholdingConceptPublicId is { } concepto ? conceptos[concepto] : null,
                ServiceDate = semanal ? l.ServiceDate ?? e.IssueDate : null,
            });
            foreach (var t in l.Taxes)
            {
                var valor = Centavos(t.Amount ?? neto * (t.Rate ?? 0m));
                if (valor == 0m && (t.Rate ?? 0m) == 0m) continue;
                var definicion = impuestos.FirstOrDefault(d => d.DianTaxCode == t.DianTaxCode);
                var tarifa = definicion is null ? null : tarifas.Where(r => r.TaxDefinitionId == definicion.Id && r.Rate == t.Rate).OrderByDescending(r => r.ValidFrom).FirstOrDefault();
                var clase = definicion?.Kind ?? (Conocidos.TryGetValue(t.DianTaxCode, out var conocido) ? conocido.Clase : ImpuestoCore.Other);
                factura.Taxes.Add(new ServiceInvoiceTax
                {
                    LineNumber = n,
                    Kind = clase,
                    TaxDefinitionId = definicion?.Id,
                    TaxRateId = tarifa?.Id,
                    TaxRateCode = tarifa?.Code,
                    DianTaxCode = t.DianTaxCode,
                    Name = Nombre(definicion, t),
                    Base = neto,
                    Rate = t.Rate,
                    Amount = valor,
                    // Sólo el IVA sigue el parámetro: el impuesto al consumo y los demás no se descuentan salvo que la persona diga lo contrario.
                    Treatment = t.Treatment ?? (clase == ImpuestoCore.Iva ? config.Value.TratamientoDelIva : ServiceTaxTreatment.AddedToExpense),
                    AccountId = Cuenta(t.AccountCode, n),
                });
            }
        }

        var retenciones = await db.TaxDefinitions.AsNoTracking().Where(t => t.IsWithholding).ToListAsync(ct);
        foreach (var r in e.Withholdings.Where(r => r.Amount != 0m))
        {
            var definicion = retenciones.FirstOrDefault(d => d.Kind == r.Kind);
            factura.Taxes.Add(new ServiceInvoiceTax
            {
                IsWithholding = true,
                Kind = r.Kind,
                TaxDefinitionId = definicion?.Id,
                TaxRateCode = string.IsNullOrWhiteSpace(r.TaxRateCode) ? null : r.TaxRateCode.Trim(),
                DianTaxCode = definicion?.DianTaxCode,
                Name = Recortar(string.IsNullOrWhiteSpace(r.Name) ? definicion?.Name ?? "Retención" : r.Name, 100),
                Base = Centavos(r.Base),
                Rate = r.Rate,
                Amount = Centavos(r.Amount),
                AccountId = Cuenta(r.AccountCode, 0),
            });
        }
        return falta is null ? Result.Success(new FacturaArmada(factura, proveedor, config.Value, corregida)) : Falla(falta);
    }

    public static bool EsNota(ServiceInvoiceKind clase) => clase is ServiceInvoiceKind.CreditNote or ServiceInvoiceKind.SupportAdjustmentNote;

    /// <summary>La factura y su nota crédito traen el número del proveedor; el documento soporte y su nota de ajuste los numera la empresa.</summary>
    public static bool NumeraElProveedor(ServiceInvoiceKind clase) => clase is ServiceInvoiceKind.Invoice or ServiceInvoiceKind.CreditNote;

    /// <summary>La razón social, o el nombre completo de la persona natural.</summary>
    public static string NombreDe(Person p) => string.IsNullOrWhiteSpace(p.BusinessName) ? NombreDePersona.Completo(p) : p.BusinessName!.Trim();

    private async Task<Branch?> SucursalAsync(Guid? pedida, CancellationToken ct)
    {
        if (pedida is { } id) return await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.PublicId == id, ct);
        var principal = await db.AccountingSetups.AsNoTracking().Select(s => (int?)s.MainBranchId).FirstOrDefaultAsync(ct);
        var propuesta = (await alcance.ObtenerAsync(ct)).SucursalPorDefecto ?? principal;
        return await db.Branches.AsNoTracking().Where(b => propuesta == null || b.Id == propuesta).OrderBy(b => b.Id).FirstOrDefaultAsync(ct);
    }

    private static string Nombre(TaxDefinition? definicion, ServiceInvoiceTaxInput t)
    {
        var nombre = Conocidos.TryGetValue(t.DianTaxCode, out var conocido) ? conocido.Nombre : definicion?.Name ?? $"Impuesto {t.DianTaxCode}";
        return Recortar(t.Rate is { } tarifa ? $"{nombre} {(tarifa * 100m).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} %" : nombre, 100);
    }

    private static decimal Centavos(decimal valor) => decimal.Round(valor, 2, MidpointRounding.AwayFromZero);

    private static string Recortar(string? texto, int largo)
    {
        var limpio = (texto ?? string.Empty).Trim();
        return limpio.Length <= largo ? limpio : limpio[..largo];
    }

    private static Result<FacturaArmada> Falla(Error error) => Result.Failure<FacturaArmada>(error);
}
