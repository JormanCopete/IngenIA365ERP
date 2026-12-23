using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Domain.Accounting.ServiceInvoices;

/// <summary>Una línea para el asiento: su valor sin impuestos, la cuenta y el centro. (nuevo)</summary>
public sealed record LineaDeServicio(int Numero, string Descripcion, decimal Base, int? CuentaId, int? CentroId);

/// <summary>Un impuesto de una línea: cuánto, sobre qué base y si suma al gasto o se descuenta en su cuenta. (nuevo)</summary>
public sealed record ImpuestoDeServicio(int Linea, string Nombre, decimal Base, decimal Valor, ServiceTaxTreatment Tratamiento, int? CuentaId);

/// <summary>Una retención que se le practica al proveedor, con la cuenta donde se causa. (nuevo)</summary>
public sealed record RetencionDeServicio(string Nombre, decimal Base, decimal Valor, int? CuentaId);

/// <summary>
/// Todo lo que el asiento necesita, ya resuelto (feature 039, D1). <see cref="Total"/>: el valor de la factura según el proveedor, antes del
/// anticipo y de las retenciones; nulo = el que da la suma. Las cuentas vienen de la configuración de la empresa: aquí no hay ninguna escrita.
/// (nuevo)
/// </summary>
public sealed record FacturaParaAsiento
{
    public required IReadOnlyList<LineaDeServicio> Lineas { get; init; }
    public IReadOnlyList<ImpuestoDeServicio> Impuestos { get; init; } = [];
    public IReadOnlyList<RetencionDeServicio> Retenciones { get; init; } = [];
    public decimal Descuento { get; init; }
    public decimal Cargo { get; init; }
    public decimal Anticipo { get; init; }
    public decimal? Total { get; init; }
    public decimal Tolerancia { get; init; }

    /// <summary>Una nota crédito: el mismo asiento con los lados cambiados.</summary>
    public bool EsNota { get; init; }

    public bool Agrupar { get; init; }

    public int? CuentaPorPagarId { get; init; }
    public int? CuentaDeRedondeoId { get; init; }
    public int? CuentaDeIvaDescontableId { get; init; }
    public int? CuentaDeDescuentoId { get; init; }
    public int? CuentaDeCargoId { get; init; }
    public int? CuentaDeAnticipoId { get; init; }
}

/// <summary>Qué representa una línea del asiento, para decirlo en la vista previa. (nuevo)</summary>
public enum PapelEnElAsiento
{
    Gasto = 1,
    ImpuestoDescontable = 2,
    Descuento = 3,
    Cargo = 4,
    Redondeo = 5,
    Retencion = 6,
    Anticipo = 7,
    CuentaPorPagar = 8,
}

/// <summary>Una línea del asiento: exactamente uno de los dos lados es mayor que cero. (nuevo)</summary>
public sealed record LineaDelAsiento(PapelEnElAsiento Papel, int CuentaId, int? CentroId, decimal Debito, decimal Credito, string Detalle, decimal? Base = null);

/// <summary>Lo que falta o no cuadra, con el campo y la línea de la factura (0 = la cabecera). (nuevo)</summary>
public sealed record FaltaDelAsiento(string Codigo, string Mensaje, int Linea = 0, string? Campo = null);

/// <summary>El asiento y los totales de la factura. Con <see cref="Faltas"/> el asiento no se puede contabilizar, pero se muestra lo que haya. (nuevo)</summary>
public sealed record AsientoCalculado(
    IReadOnlyList<LineaDelAsiento> Lineas,
    IReadOnlyList<FaltaDelAsiento> Faltas,
    decimal Subtotal,
    decimal TotalDeImpuestos,
    decimal Total,
    decimal Redondeo,
    decimal TotalDeRetenciones,
    decimal PorPagar)
{
    public decimal Debitos => Lineas.Sum(l => l.Debito);
    public decimal Creditos => Lineas.Sum(l => l.Credito);
    public bool Cuadra => Debitos == Creditos;
}

/// <summary>
/// El asiento de la factura de servicios (feature 039, D1), puro: débito al gasto de cada línea con los impuestos que son mayor valor del
/// gasto, débito al impuesto descontable con su base, el descuento, los cargos y el anticipo de la cabecera a su cuenta, la diferencia de
/// redondeo a la suya si está dentro de la tolerancia, crédito a cada retención y crédito a la cuenta por pagar por lo que queda. Siempre cuadra
/// al centavo porque la cuenta por pagar sale de los mismos sumandos. En una nota crédito los lados se cambian. (nuevo)
/// </summary>
public static class AsientoDeFacturaDeServicios
{
    public const string SinLineas = "Accounting.ServiceInvoice.NoLines";
    public const string SinCuenta = "Accounting.ServiceInvoice.LineAccountRequired";
    public const string SinCuentaPorPagar = "Accounting.ServiceInvoice.PayableAccountMissing";
    public const string SinCuentaDeRedondeo = "Accounting.ServiceInvoice.RoundingAccountMissing";
    public const string RedondeoExcesivo = "Accounting.ServiceInvoice.RoundingExceedsTolerance";
    public const string SinCuentaDeIva = "Accounting.ServiceInvoice.DeductibleTaxAccountMissing";
    public const string SinCuentaDeRetencion = "Accounting.ServiceInvoice.WithholdingAccountRequired";
    public const string SinCuentaDeAnticipo = "Accounting.ServiceInvoice.PrepaidAccountMissing";
    public const string PorPagarNegativo = "Accounting.ServiceInvoice.AmountDueNegative";

    private const int LargoDelDetalle = 200;

    public static AsientoCalculado Calcular(FacturaParaAsiento f)
    {
        var faltas = new List<FaltaDelAsiento>();
        var lineas = new List<LineaDelAsiento>();

        var subtotal = f.Lineas.Sum(l => l.Base);
        var impuestos = f.Impuestos.Sum(i => i.Valor);
        var retenciones = f.Retenciones.Sum(r => r.Valor);
        var calculado = subtotal + impuestos - f.Descuento + f.Cargo;
        var total = f.Total ?? calculado;
        var redondeo = total - calculado;
        var porPagar = total - retenciones - f.Anticipo;

        if (f.Lineas.All(l => l.Base == 0m)) faltas.Add(new(SinLineas, "Agregue al menos una línea con valor.", 0, "Lines"));

        // La cuenta de la línea de más valor recibe el descuento y los cargos de cabecera si la empresa no configuró otra.
        var principal = f.Lineas.Where(l => l.CuentaId is not null).OrderByDescending(l => Math.Abs(l.Base)).ThenBy(l => l.Numero).FirstOrDefault();

        // ------------------------------------------------------------------------------------- gasto --
        var gastos = new List<LineaDelAsiento>();
        foreach (var l in f.Lineas.OrderBy(l => l.Numero))
        {
            var valor = l.Base + f.Impuestos.Where(i => i.Linea == l.Numero && i.Tratamiento == ServiceTaxTreatment.AddedToExpense).Sum(i => i.Valor);
            if (l.CuentaId is not { } cuenta)
            {
                if (valor != 0m) faltas.Add(new(SinCuenta, $"La línea {l.Numero} no tiene cuenta contable.", l.Numero, "Account"));
                continue;
            }
            Agregar(gastos, PapelEnElAsiento.Gasto, cuenta, l.CentroId, valor, l.Descripcion);
        }
        lineas.AddRange(f.Agrupar ? Agrupadas(gastos) : gastos);

        // ------------------------------------------------------------------------- impuesto descontable --
        foreach (var grupo in f.Impuestos.Where(i => i.Tratamiento == ServiceTaxTreatment.Deductible && i.Valor != 0m)
                     .GroupBy(i => (Cuenta: i.CuentaId ?? f.CuentaDeIvaDescontableId, i.Nombre)))
        {
            if (grupo.Key.Cuenta is not { } cuenta)
            {
                faltas.Add(new(SinCuentaDeIva, $"Falta la cuenta de {grupo.Key.Nombre} descontable: configúrela o llévelo como mayor valor del gasto.",
                    grupo.First().Linea, "Taxes"));
                continue;
            }
            Agregar(lineas, PapelEnElAsiento.ImpuestoDescontable, cuenta, null, grupo.Sum(i => i.Valor), grupo.Key.Nombre, grupo.Sum(i => i.Base));
        }

        // ------------------------------------------------------------------- cabecera: cargos y descuento --
        if (f.Cargo != 0m && (f.CuentaDeCargoId ?? principal?.CuentaId) is { } deCargo)
            Agregar(lineas, PapelEnElAsiento.Cargo, deCargo, f.CuentaDeCargoId is null ? principal?.CentroId : null, f.Cargo, "Cargos de la factura");
        if (f.Descuento != 0m && (f.CuentaDeDescuentoId ?? principal?.CuentaId) is { } deDescuento)
            Agregar(lineas, PapelEnElAsiento.Descuento, deDescuento, f.CuentaDeDescuentoId is null ? principal?.CentroId : null, -f.Descuento, "Descuento de la factura");

        // --------------------------------------------------------------------------------- redondeo --
        if (redondeo != 0m)
        {
            if (Math.Abs(redondeo) > f.Tolerancia)
                faltas.Add(new(RedondeoExcesivo,
                    $"El valor de la factura ({total:N2}) difiere en {redondeo:N2} de lo que dan sus líneas ({calculado:N2}) y la tolerancia es {f.Tolerancia:N2}: revise las líneas, los impuestos o el total.",
                    0, "Total"));
            if (f.CuentaDeRedondeoId is { } deRedondeo) Agregar(lineas, PapelEnElAsiento.Redondeo, deRedondeo, null, redondeo, "Diferencia de redondeo");
            else faltas.Add(new(SinCuentaDeRedondeo, $"Falta la cuenta de las diferencias de redondeo ({redondeo:N2}): configúrela.", 0, "Rounding"));
        }

        // ------------------------------------------------------------------------------- retenciones --
        for (var i = 0; i < f.Retenciones.Count; i++)
        {
            var r = f.Retenciones[i];
            if (r.Valor == 0m) continue;
            if (r.CuentaId is not { } cuenta)
            {
                faltas.Add(new(SinCuentaDeRetencion, $"Elija la cuenta donde se causa «{r.Nombre}».", 0, $"Withholdings[{i}].Account"));
                continue;
            }
            Agregar(lineas, PapelEnElAsiento.Retencion, cuenta, null, -r.Valor, r.Nombre, r.Base);
        }

        // ---------------------------------------------------------------------------------- anticipo --
        if (f.Anticipo != 0m)
        {
            if (f.CuentaDeAnticipoId is { } deAnticipo) Agregar(lineas, PapelEnElAsiento.Anticipo, deAnticipo, null, -f.Anticipo, "Anticipo aplicado a la factura");
            else faltas.Add(new(SinCuentaDeAnticipo, $"La factura descuenta un anticipo de {f.Anticipo:N2}: elija la cuenta donde está registrado.", 0, "PrepaidAccount"));
        }

        // -------------------------------------------------------------------------- cuenta por pagar --
        if (porPagar < 0m)
            faltas.Add(new(PorPagarNegativo, "Las retenciones y el anticipo pasan el valor de la factura.", 0, "Withholdings"));
        if (porPagar > 0m)
        {
            if (f.CuentaPorPagarId is { } deProveedor) Agregar(lineas, PapelEnElAsiento.CuentaPorPagar, deProveedor, null, -porPagar, "Por pagar al proveedor");
            else faltas.Add(new(SinCuentaPorPagar, "Falta la cuenta por pagar de las facturas de servicios: configúrela.", 0, "Payable"));
        }

        if (f.EsNota) lineas = lineas.Select(l => l with { Debito = l.Credito, Credito = l.Debito }).ToList();
        return new AsientoCalculado(lineas, faltas, subtotal, impuestos, total, redondeo, retenciones, porPagar);
    }

    /// <summary>
    /// Los impuestos que el proveedor suma por línea pueden dar uno o dos centavos distinto del total que imprime (cada línea redondea). Manda el
    /// total: la diferencia, si no pasa la tolerancia, va a la línea de mayor impuesto. Devuelve los valores por línea ya ajustados. (nuevo)
    /// </summary>
    public static IReadOnlyList<decimal> AjustarAlTotal(IReadOnlyList<decimal> valores, decimal totalDelImpuesto, decimal tolerancia)
    {
        var diferencia = totalDelImpuesto - valores.Sum();
        if (diferencia == 0m || valores.Count == 0 || Math.Abs(diferencia) > tolerancia) return valores;
        var ajustados = valores.ToArray();
        var mayor = 0;
        for (var i = 1; i < ajustados.Length; i++)
            if (ajustados[i] > ajustados[mayor]) mayor = i;
        if (ajustados[mayor] + diferencia < 0m) return valores;
        ajustados[mayor] += diferencia;
        return ajustados;
    }

    /// <summary>Un valor positivo va al débito y uno negativo al crédito; cero no se escribe.</summary>
    private static void Agregar(List<LineaDelAsiento> lineas, PapelEnElAsiento papel, int cuenta, int? centro, decimal valor, string detalle, decimal? baseGravable = null)
    {
        if (valor == 0m) return;
        lineas.Add(new LineaDelAsiento(papel, cuenta, centro, valor > 0m ? valor : 0m, valor < 0m ? -valor : 0m, Recortar(detalle), baseGravable));
    }

    private static IEnumerable<LineaDelAsiento> Agrupadas(IEnumerable<LineaDelAsiento> gastos)
    {
        foreach (var grupo in gastos.GroupBy(g => (g.CuentaId, g.CentroId)))
        {
            var neto = grupo.Sum(g => g.Debito - g.Credito);
            if (neto == 0m) continue;
            var varias = grupo.Count() > 1;
            yield return new LineaDelAsiento(PapelEnElAsiento.Gasto, grupo.Key.CuentaId, grupo.Key.CentroId, neto > 0m ? neto : 0m, neto < 0m ? -neto : 0m,
                Recortar(varias ? $"{grupo.First().Detalle} y {grupo.Count() - 1} más" : grupo.First().Detalle));
        }
    }

    private static string Recortar(string texto) => texto.Length <= LargoDelDetalle ? texto : texto[..LargoDelDetalle];
}
