using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Imports;

namespace IngenIA365ERP.Application.Accounting.Documents;

/// <summary>
/// La plantilla para cargar un comprobante manual desde un archivo (feature 038): una fila por línea. El tipo, la fecha y la descripción no van en el
/// archivo, se eligen en la ventana. Las columnas se llaman como en la plantilla de la apertura.
/// </summary>
public static class PlantillaDeComprobante
{
    public const string Clave = "accounting.vouchers";
    public const string Nombre = "Comprobante contable";
    public const string RutaBase = "/api/accounting/documents/plano";
    public const string PermisoDeCrear = "Accounting.Vouchers.Create";
    public const string PermisoDeCargar = "Accounting.Vouchers.Import";

    /// <summary>Más líneas que éstas no se revisan ni se editan bien en un solo comprobante: se parte en varios.</summary>
    public const int MaximoDeLineas = 5000;

    public static class C
    {
        public const string Cuenta = "cuenta";
        public const string Debito = "debito";
        public const string Credito = "credito";
        public const string Detalle = "detalle";
        public const string Tercero = "tercero";
        public const string TipoDocumento = "tipoDocumento";
        public const string NumeroDocumento = "numeroDocumento";
        public const string CentroCosto = "centroCosto";
        public const string Sucursal = "sucursal";
        public const string BaseImpuesto = "baseImpuesto";
        public const string TipoTercero = "tipoTercero";
    }

    public static DefinicionDePlantilla Definicion { get; } = new(Clave, Nombre, ModuloDeAuditoria.Accounting,
    [
        new HojaDePlantilla("Datos",
        [
            new(C.Cuenta, TipoDeValor.CuentaContable, Obligatoria: true, Largo: 20,
                Reglas: "código completo de una cuenta de movimiento, activa y habilitada para Contabilidad", Ejemplo: "1105XXXX (el código completo de la auxiliar)"),
            new(C.Debito, TipoDeValor.Monto, Reglas: "mayor que cero, hasta dos decimales y sin separador de miles; cada fila lleva débito o crédito, nunca ambos", Ejemplo: "150000.50"),
            new(C.Credito, TipoDeValor.Monto, Reglas: "igual que el débito; el total de créditos iguala al de débitos", Ejemplo: ""),
            new(C.Detalle, TipoDeValor.Texto, Largo: 200, Reglas: "texto libre de la línea", Ejemplo: "Pago de papelería"),
            new(C.Tercero, TipoDeValor.Persona, Largo: 20,
                Reglas: "documento de la persona, sin puntos ni dígito de verificación, si la cuenta lo exige; debe existir en Personas", Ejemplo: "1010101010 (sólo el número)"),
            new(C.TipoDocumento, TipoDeValor.Codigo, Largo: 10, Reglas: "código del tipo de documento cruce (FV, CC…), si la cuenta lo exige", Ejemplo: ""),
            new(C.NumeroDocumento, TipoDeValor.Texto, Largo: 30, Reglas: "número del documento cruce, si la cuenta lo exige", Ejemplo: ""),
            new(C.CentroCosto, TipoDeValor.CentroDeCosto, Largo: 120, Reglas: "código o nombre del centro de costo, sólo en cuentas que lo manejan", Ejemplo: ""),
            new(C.Sucursal, TipoDeValor.Sucursal, Largo: 120, Reglas: "código, sigla o nombre; vacía = la sucursal de quien carga, salvo que la cuenta exija elegirla", Ejemplo: ""),
            new(C.BaseImpuesto, TipoDeValor.Monto, Reglas: "la base gravable, sólo en cuentas de impuesto", Ejemplo: ""),
            new(C.TipoTercero, TipoDeValor.Texto, Largo: 10,
                Reglas: "opcional: el tipo de documento del tercero (CC, CE, NIT…); llénela sólo si la revisión dice que hay varias personas con ese número", Ejemplo: ""),
        ]),
    ]);

    /// <summary>Los pasos: los muestra la ventana y los imprime la guía en PDF.</summary>
    public static IReadOnlyList<string> Pasos { get; } =
    [
        "En la ventana elija el tipo de comprobante, la fecha y escriba la descripción. No van en el archivo.",
        "Descargue la plantilla y llene una fila por línea en la hoja «Datos». Un archivo es un solo comprobante.",
        "Suba el archivo y pulse «Revisar»: no guarda nada y dice, línea por línea, qué está mal y en qué columna.",
        "Corrija el archivo, vuelva a elegirlo y revíselo hasta que no tenga errores.",
        "Pulse «Cargar como borrador»: el comprobante queda en borrador y se abre para que lo verifique.",
        "Contabilizarlo es un paso aparte, en el comprobante, de quien tenga ese permiso.",
    ];

    public static GuiaDePlantillaDto Guia { get; } = GuiaDePlantilla.Armar(Definicion, Pasos);
}

/// <summary>Una línea del archivo como la muestra la revisión. <c>Status</c>: <c>Ok</c>, <c>Warning</c> o <c>Error</c>; los mensajes van en la respuesta común.</summary>
public sealed record LineaRevisadaDto(
    int Row, string Account, string? AccountName, string? ThirdParty, decimal? Debit, decimal? Credit, string? Detail, string Status);
