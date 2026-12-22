using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>El asiento de una factura: los totales, el pedido para el contrato contable y todo lo que falta para confirmar. (nuevo)</summary>
public sealed record AsientoDeLaFactura(AsientoCalculado Calculo, PostingRequest Pedido, int? CuentaPorPagarId, ServiceInvoiceEntryDto Vista)
{
    public bool Listo => Vista.CanConfirm;
}

/// <summary>
/// Arma y revisa el asiento de una factura de servicios (feature 039, D1): el cálculo puro (<see cref="AsientoDeFacturaDeServicios"/>), las líneas
/// como las entiende el contrato —el proveedor como tercero, el número de la factura como documento cruce de la cuenta por pagar, el centro sólo
/// donde la cuenta lo maneja y la base donde la cuenta la exige— y las comprobaciones de <see cref="AccountingPoster.ValidarAsync"/>. La vista
/// previa y la confirmación pasan por aquí: lo que se muestra es lo que se contabiliza. No escribe nada. (nuevo)
/// </summary>
public sealed class ArmadorDelAsiento(IApplicationDbContext db, AccountingPoster poster)
{
    public async Task<AsientoDeLaFactura> ArmarAsync(ServiceInvoice f, string proveedor, ConfiguracionVigente config, ServiceInvoice? corregida, CancellationToken ct)
    {
        var porPagar = corregida?.PayableAccountId ?? config.PorPagar?.Id;
        var calculo = AsientoDeFacturaDeServicios.Calcular(new FacturaParaAsiento
        {
            Lineas = f.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).Select(l => new LineaDeServicio(l.LineNumber, l.Description, l.NetAmount, l.AccountId, l.CostCenterId)).ToList(),
            Impuestos = f.Taxes.Where(t => !t.IsDeleted && !t.IsWithholding)
                .Select(t => new ImpuestoDeServicio(t.LineNumber ?? 0, t.Name, t.Base, t.Amount, t.Treatment ?? ServiceTaxTreatment.AddedToExpense, t.AccountId)).ToList(),
            Retenciones = f.Taxes.Where(t => !t.IsDeleted && t.IsWithholding).Select(t => new RetencionDeServicio(t.Name, t.Base, t.Amount, t.AccountId)).ToList(),
            Descuento = f.HeaderDiscount,
            Cargo = f.HeaderCharge,
            Anticipo = f.Prepaid,
            Total = f.DeclaredTotal,
            Tolerancia = config.Tolerancia,
            EsNota = f.EsNota,
            Agrupar = f.GroupEntryLines,
            CuentaPorPagarId = porPagar,
            CuentaDeRedondeoId = config.Redondeo?.Id,
            CuentaDeIvaDescontableId = config.IvaDescontable?.Id,
            CuentaDeDescuentoId = f.DiscountAccountId ?? config.Descuentos?.Id,
            CuentaDeCargoId = f.ChargeAccountId ?? config.Cargos?.Id,
            CuentaDeAnticipoId = f.PrepaidAccountId ?? config.Anticipos?.Id,
        });

        var ids = calculo.Lineas.Select(l => l.CuentaId).Distinct().ToList();
        var cuentas = await db.ChartOfAccounts.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var centros = await CentrosAsync(calculo, ct);

        // El documento soporte se numera al confirmar: hasta entonces el asiento se comprueba con un cruce provisional.
        var cruce = corregida?.NumeroVisible ?? (f.EsSoporte && f.Number is null ? "(por asignar)" : f.NumeroVisible);
        var lineas = calculo.Lineas.Select(l => Linea(l, cuentas.GetValueOrDefault(l.CuentaId), f, config, cruce)).ToList();
        var pedido = new PostingRequest(config.TipoDeComprobante, f.PostingDate, Descripcion(f, proveedor, corregida),
            new AccountingOrigin(ModuloContable.Contabilidad, ServiceInvoice.TipoDeOrigen, f.PublicId), lineas);

        var faltas = calculo.Faltas.Select(x => new ServiceInvoiceIssueDto(x.Linea, x.Campo, x.Codigo, x.Mensaje, true)).ToList();
        // El contrato sólo se pregunta con el asiento completo: antes repetiría en otras palabras lo que ya falta.
        if (faltas.Count == 0)
        {
            var validacion = await poster.ValidarAsync(pedido, ct);
            foreach (var x in validacion.Errores.Concat(validacion.Avisos))
                faltas.Add(new ServiceInvoiceIssueDto(0, x.EsDeEncabezado ? x.Field : "Entry", x.Code,
                    x.EsDeEncabezado ? x.Message : $"Asiento, línea {x.LineNumber} ({pedido.Lines[x.LineNumber - 1].Detail}): {x.Message}", x.Bloquea));
        }

        var vista = new ServiceInvoiceEntryDto(calculo.Subtotal, calculo.TotalDeImpuestos, calculo.Total, calculo.Redondeo, calculo.TotalDeRetenciones, calculo.PorPagar,
            calculo.Debitos, calculo.Creditos, config.CausarAlConfirmar,
            calculo.Lineas.Zip(lineas, (l, p) => new ServiceInvoiceEntryLineDto(l.Papel.ToString(), cuentas.GetValueOrDefault(l.CuentaId)?.Code ?? string.Empty,
                cuentas.GetValueOrDefault(l.CuentaId)?.Name ?? string.Empty, p.CostCenterId is { } c ? centros.GetValueOrDefault(c) : null, l.Debito, l.Credito, l.Detalle, p.TaxBase)).ToList(),
            faltas);
        return new AsientoDeLaFactura(calculo, pedido, porPagar, vista);
    }

    /// <summary>Copia en la factura los totales del asiento.</summary>
    public static void AplicarTotales(ServiceInvoice f, AsientoCalculado a)
    {
        f.Subtotal = a.Subtotal;
        f.TaxTotal = a.TotalDeImpuestos;
        f.Total = a.Total;
        f.RoundingDifference = a.Redondeo;
        f.WithholdingTotal = a.TotalDeRetenciones;
        f.AmountDue = a.PorPagar;
    }

    private static PostingLine Linea(LineaDelAsiento l, ChartOfAccount? cuenta, ServiceInvoice f, ConfiguracionVigente config, string cruce)
    {
        var llevaCruce = l.Papel == PapelEnElAsiento.CuentaPorPagar || cuenta?.RequiresCrossDocument == true;
        return new PostingLine
        {
            AccountId = l.CuentaId,
            AccountCode = cuenta?.Code,
            Debit = l.Debito,
            Credit = l.Credito,
            Detail = l.Detalle,
            PersonId = f.SupplierPersonId,
            BranchId = f.BranchId,
            CostCenterId = cuenta?.RequiresCostCenter == true ? l.CentroId : null,
            CrossDocumentType = llevaCruce ? config.TipoDeCruce : null,
            CrossDocumentNumber = llevaCruce ? cruce : null,
            TaxBase = l.Base is { } b && cuenta?.RequiresTaxBase == true ? Math.Abs(b) : null,
        };
    }

    private static string Descripcion(ServiceInvoice f, string proveedor, ServiceInvoice? corregida)
    {
        var que = f.Kind switch
        {
            ServiceInvoiceKind.CreditNote => $"Nota crédito {f.NumeroVisible} de la factura {corregida?.NumeroVisible}",
            ServiceInvoiceKind.SupportDocument => $"Documento soporte {f.NumeroVisible}",
            ServiceInvoiceKind.SupportAdjustmentNote => $"Nota de ajuste {f.NumeroVisible} del documento soporte {corregida?.NumeroVisible}",
            _ => $"Factura {f.NumeroVisible}",
        };
        var texto = $"{que.Trim()} · {proveedor} · {f.Description}";
        return texto.Length <= AccountingPoster.LargoDeDescripcion ? texto : texto[..AccountingPoster.LargoDeDescripcion];
    }

    private async Task<Dictionary<int, string>> CentrosAsync(AsientoCalculado calculo, CancellationToken ct)
    {
        var ids = calculo.Lineas.Where(l => l.CentroId is not null).Select(l => l.CentroId!.Value).Distinct().ToList();
        return ids.Count == 0 ? [] : await db.CostCenters.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }
}
