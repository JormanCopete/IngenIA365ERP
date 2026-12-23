using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Imports;

namespace IngenIA365ERP.Application.Accounting.Budgets;

/// <summary>
/// La plantilla para cargar el presupuesto desde un archivo (feature 042): una fila por cuenta, sucursal y centro, con sus doce meses o con un total
/// que se reparte por igual o según la historia. El año y el modo no van en el archivo: se eligen en la ventana.
/// </summary>
public static class PlantillaDePresupuesto
{
    public const string Clave = "accounting.budget";
    public const string Nombre = "Presupuesto";
    public const string RutaBase = "/api/accounting/budgets/plano";
    public const string PermisoDeVer = "Accounting.Budget.View";
    public const string PermisoDeCargar = "Accounting.Budget.Import";

    public static class C
    {
        public const string Cuenta = "cuenta";
        public const string Sucursal = "sucursal";
        public const string CentroCosto = "centroCosto";
        public const string Total = "total";
        public const string Distribucion = "distribucion";
    }

    public static readonly IReadOnlyList<string> Meses =
        ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    public static DefinicionDePlantilla Definicion { get; } = new(Clave, Nombre, ModuloDeAuditoria.Accounting,
    [
        new HojaDePlantilla("Datos",
        [
            new(C.Cuenta, TipoDeValor.CuentaContable, Obligatoria: true, Largo: 20,
                Reglas: "código completo de una cuenta de movimiento activa", Ejemplo: "5110XXXX (el código completo de la auxiliar)"),
            new(C.Sucursal, TipoDeValor.Sucursal, Largo: 120, Reglas: "código, sigla o nombre; vacía = toda la empresa", Ejemplo: ""),
            new(C.CentroCosto, TipoDeValor.CentroDeCosto, Largo: 120, Reglas: "código o nombre; vacío = todos los centros", Ejemplo: ""),
            .. Meses.Select((m, i) => new ColumnaDePlantilla(m, TipoDeValor.Monto,
                Reglas: "pesos enteros, sin separador de miles y sin negativos; un mes vacío vale cero", Ejemplo: i == 0 ? "150000.00" : "")),
            new(C.Total, TipoDeValor.Monto, Reglas: "el total del año, si no se tienen los meses: se reparte en los doce meses. En una misma fila van los meses o el total, no ambos", Ejemplo: ""),
            new(C.Distribucion, TipoDeValor.Texto, Largo: 10,
                Reglas: "cómo se reparte el total: igual (si va vacía) o historica, con la proporción de cada mes en los años anteriores", Ejemplo: ""),
        ]),
    ]);

    /// <summary>Los pasos: los muestra la ventana y los imprime la guía en PDF.</summary>
    public static IReadOnlyList<string> Pasos { get; } =
    [
        "Descargue la plantilla: vacía, con las cuentas del plan o con el presupuesto que ya existe para corregirlo.",
        "Llene una fila por cuenta en la hoja «Datos»: los doce meses, o sólo el total del año.",
        "Elija si el archivo actualiza sólo las cuentas que trae o si reemplaza todo el presupuesto.",
        "Suba el archivo y pulse «Revisar»: no guarda nada, dice qué cambia y qué está mal, con la fila y la columna.",
        "Corrija el archivo y revíselo hasta que no tenga errores.",
        "Pulse «Cargar». Si el presupuesto ya está aprobado, pide el motivo y crea una versión nueva.",
    ];

    public static GuiaDePlantillaDto Guia { get; } = GuiaDePlantilla.Armar(Definicion, Pasos);
}

/// <summary>
/// Una fila de la revisión. <c>Status</c>: <c>New</c>, <c>Changed</c>, <c>Unchanged</c>, <c>Retired</c> (deja de tener presupuesto; <c>Row</c> nulo si
/// no viene en el archivo) o <c>Error</c>.
/// </summary>
public sealed record LineaDePresupuestoRevisadaDto(
    int? Row, string Account, string? AccountName, string? Branch, string? CostCenter, decimal? Before, decimal? After, string Status);
