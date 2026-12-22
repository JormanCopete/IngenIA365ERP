using IngenIA365ERP.Domain.Common.Parametros;
using IngenIA365ERP.Domain.Enums.Parameters;
using static IngenIA365ERP.Domain.Common.Parametros.CatalogoDeParametros;
using static IngenIA365ERP.Domain.Common.Parametros.EntregaDelComercio;

namespace IngenIA365ERP.Domain.Accounting.ServiceInvoices;

/// <summary>
/// Catálogo cerrado de las claves <c>CNT</c> (feature 039, frente D): las cuentas y las reglas de las facturas de servicios, por empresa y con
/// vigencia. Las cuentas nacen vacías —no hay ninguna escrita en el programa— y sin ellas la factura no se confirma. El IVA y el impuesto al
/// consumo nacen como <b>mayor valor del gasto</b>: es lo prudente en una cooperativa, que casi siempre no puede descontarlos o los prorratea;
/// descontarlos de más se corrige con la DIAN, dejarlos en el gasto no. (nuevo)
/// </summary>
public static class ParametrosDeFacturasDeServicios
{
    public const string Modulo = "CNT";

    public const string Permiso = "Accounting.ServiceInvoices.Configure";

    public const string CuentaPorPagar = "FacturasDeServicios.CuentaPorPagar";
    public const string CuentaDeRedondeo = "FacturasDeServicios.CuentaDeRedondeo";
    public const string CuentaDeIvaDescontable = "FacturasDeServicios.CuentaDeIvaDescontable";
    public const string CuentaDeAnticipos = "FacturasDeServicios.CuentaDeAnticipos";
    public const string CuentaDeDescuentos = "FacturasDeServicios.CuentaDeDescuentos";
    public const string CuentaDeCargos = "FacturasDeServicios.CuentaDeCargos";
    public const string TratamientoDelIva = "FacturasDeServicios.TratamientoDelIva";
    public const string ToleranciaDeRedondeo = "FacturasDeServicios.ToleranciaDeRedondeo";
    public const string CausarAlConfirmar = "FacturasDeServicios.CausarAlConfirmar";
    public const string TipoDeComprobante = "FacturasDeServicios.TipoDeComprobante";
    public const string TipoDeDocumentoCruce = "FacturasDeServicios.TipoDeDocumentoCruce";
    public const string ConceptoDeRetencion = "FacturasDeServicios.ConceptoDeRetencion";

    public const string PrefijoDelDocumentoSoporte = "FacturasDeServicios.PrefijoDelDocumentoSoporte";
    public const string PrefijoDeLaNotaDeAjuste = "FacturasDeServicios.PrefijoDeLaNotaDeAjuste";

    public const string DiasAlertaEventosRadian = "FacturasDeServicios.DiasAlertaEventosRadian";

    public const string MayorValorDelGasto = "MayorValorDelGasto";
    public const string Descontable = "Descontable";

    /// <summary>Las claves cuyo valor es el código de una cuenta de movimiento del plan.</summary>
    public static readonly IReadOnlyList<string> Cuentas =
        [CuentaPorPagar, CuentaDeRedondeo, CuentaDeIvaDescontable, CuentaDeAnticipos, CuentaDeDescuentos, CuentaDeCargos];

    public static IReadOnlyList<DefinicionDeParametro> Definiciones { get; } =
    [
        Cuenta(CuentaPorPagar, "Cuenta por pagar de las facturas de servicios: el crédito que Tesorería paga. Sin ella no se confirman."),
        Cuenta(CuentaDeRedondeo, "Cuenta de las diferencias de redondeo entre el valor de la factura y la suma de sus líneas."),
        Cuenta(CuentaDeIvaDescontable, "Cuenta del IVA descontable, para las líneas que lo descuentan."),
        Cuenta(CuentaDeAnticipos, "Cuenta de los anticipos a proveedores: recibe el crédito del anticipo que la factura descuenta."),
        Cuenta(CuentaDeDescuentos, "Cuenta de los descuentos de cabecera. Vacía: bajan el gasto de la línea de más valor."),
        Cuenta(CuentaDeCargos, "Cuenta de los cargos de cabecera. Vacía: suben el gasto de la línea de más valor."),
        Eleccion(Modulo, TratamientoDelIva,
            "Cómo se llevan el IVA y el impuesto al consumo si la línea no dice otra cosa: mayor valor del gasto (lo prudente) o descontable (sólo el IVA).",
            [MayorValorDelGasto, Descontable], MayorValorDelGasto, I1) with { PermisoAdicional = Permiso },
        NumeroDecimal(Modulo, ToleranciaDeRedondeo,
            "Hasta cuántos pesos de diferencia entre el valor de la factura y sus líneas se llevan a la cuenta de redondeo; más que eso no deja confirmar.",
            "1", I1) with { PermisoAdicional = Permiso },
        SiNo(Modulo, CausarAlConfirmar,
            "Confirmar la factura contabiliza su comprobante. Apagado, queda en borrador para que otra persona lo contabilice, y Tesorería la ve desde entonces.",
            true, I1) with { PermisoAdicional = Permiso },
        Texto(TipoDeComprobante, "Tipo de comprobante de uso manual con que se causan las facturas de servicios.", "CG"),
        Texto(TipoDeDocumentoCruce, "Tipo de documento cruce de la cuenta por pagar.", "FC"),
        Texto(ConceptoDeRetencion, "Concepto con que se propone la retención en la fuente si la línea no dice otro (código del catálogo). Vacío: no se propone.", string.Empty),
        Texto(PrefijoDelDocumentoSoporte, "Prefijo de la resolución DIAN con que Contabilidad numera sus documentos soporte (puede ser la misma de Compras). Vacío: la única que esté vigente.",
            string.Empty) with { Patron = "^[A-Za-z0-9]{1,4}$" },
        Texto(PrefijoDeLaNotaDeAjuste, "Prefijo propio de las notas de ajuste al documento soporte de Contabilidad: no puede ser el de una resolución ni el de las notas de otro módulo.",
            "NAS") with { Patron = "^[A-Za-z0-9]{1,6}$" },
        Entero(Modulo, DiasAlertaEventosRadian, "Días desde la emisión de una factura electrónica a crédito para avisar que le faltan los eventos RADIAN 030 y 032.", "3", I1) with { PermisoAdicional = Permiso },
    ];

    private static DefinicionDeParametro Cuenta(string clave, string descripcion) => Texto(clave, descripcion, string.Empty) with { Patron = "^[0-9]{1,20}$" };

    private static DefinicionDeParametro Texto(string clave, string descripcion, string defecto) => new()
    {
        Modulo = Modulo, Clave = clave, Descripcion = descripcion, Tipo = TipoDeParametro.Text, DefectoSeguro = defecto, AdmiteVacio = defecto.Length == 0,
        DisponibleDesde = I1, AmbitosAdmitidos = [ParameterScopeKind.None], PermisoAdicional = Permiso,
    };
}
