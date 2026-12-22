using System.ComponentModel.DataAnnotations;
using IngenIA365ERP.Domain.Common;

namespace IngenIA365ERP.Domain.Entities.Admin;

/// <summary>
/// Preferencia de un usuario, en formato clave/valor. Mapea a
/// [dbo].[ADM_UserSettings], en la base Admin.
///
/// <para>
/// Vive en Admin y no en el schema del tenant porque el ajuste es de la
/// PERSONA, no de la cooperativa: quien necesita texto grande lo necesita en
/// todas las cooperativas donde trabaja, y no tendría sentido que el tema
/// cambiara al alternar entre una y otra.
/// </para>
///
/// <para>
/// Hay ajustes que sí dependen de la cooperativa (la pantalla de inicio o los
/// favoritos apuntan a rutas y registros que sólo existen en un tenant). Para
/// eso está <see cref="TenantPublicId"/>.
/// </para>
/// </summary>
public class UserSetting : AuditableEntity
{
    /// <summary>
    /// Usuario central dueño de la preferencia. Es el <c>Id</c> de
    /// ADM_CentralUsers, que por convención de ASP.NET Identity es un Guid y
    /// hace las veces de identificador público.
    /// </summary>
    public Guid CentralUserId { get; set; }

    /// <summary>
    /// Cooperativa a la que aplica el ajuste. <see cref="Guid.Empty"/> significa
    /// "todas".
    /// </summary>
    /// <remarks>
    /// Deliberadamente NO es nulable. Un índice único sobre una columna nulable
    /// no significa lo mismo en los dos motores: SQL Server considera dos NULL
    /// iguales y deja una sola fila, PostgreSQL los considera distintos y
    /// admitiría duplicados. La misma migración daría entonces dos esquemas con
    /// reglas distintas, y el duplicado sólo aparecería en producción si corre
    /// sobre PostgreSQL. Con un centinela no nulable la restricción se comporta
    /// igual en ambos.
    /// </remarks>
    public Guid TenantPublicId { get; set; } = Guid.Empty;

    /// <summary>Clave del ajuste. Ver <see cref="UserSettingKeys"/>.</summary>
    [MaxLength(100)]
    public string SettingKey { get; set; } = string.Empty;

    /// <summary>
    /// Valor, siempre como texto. Los valores compuestos (la lista de
    /// favoritos) se guardan como JSON.
    /// </summary>
    [MaxLength(4000)]
    public string? SettingValue { get; set; }
}

/// <summary>
/// Claves reconocidas. Están acá y no sueltas en las pantallas para que el
/// servidor pueda rechazar cualquier otra: la tabla es escribible por el propio
/// usuario, y sin lista blanca sería un almacén de datos arbitrarios por
/// usuario.
/// </summary>
public static class UserSettingKeys
{
    // --- Apariencia: aplican a todas las cooperativas ---
    public const string Tema = "ui.tema";
    public const string Densidad = "ui.densidad";
    public const string Escala = "ui.escala";
    public const string Contraste = "ui.contraste";

    /// <summary>Feature 022 (T031, FR-004): «Enter pasa al siguiente campo»: <c>si</c> | <c>no</c>; sin fila = encendido (Q3).</summary>
    public const string EnterAvanza = "ui.enter-avanza";

    // --- Navegación: dependen de la cooperativa ---
    public const string PaginaInicio = "ui.pagina-inicio";
    public const string Favoritos = "ui.favoritos";

    /// <summary>
    /// 2026-11-10 (pedido del dueño): los accesos directos del tablero, JSON de hasta <see cref="AccesosDirectos.Maximo"/>
    /// <c>{ ruta, nombre?, icono?, color? }</c> en el orden en que el usuario los dejó. Ver <see cref="AccesosDirectos"/>.
    /// </summary>
    public const string Accesos = "ui.accesos";

    /// <summary>
    /// 2026-11-17 (pedido del dueño): las tarjetas del tablero de inicio que el usuario eligió, JSON
    /// <c>[{ codigo, soloLoMio }]</c> en su orden; sin fila = el tablero de su rol (o el sugerido).
    /// </summary>
    public const string Tablero = "ui.tablero";

    /// <summary>
    /// 2026-11-13 (pedido del dueño): las columnas que el usuario ve en el estado de cuenta de Cartera, JSON con los códigos de
    /// <see cref="IngenIA365ERP.Domain.Lending.PersonStatement.ColumnasDelEstadoDeCuenta"/> en cualquier orden; sin fila = las de por defecto.
    /// </summary>
    public const string ColumnasEstadoDeCuenta = "cartera.estado-de-cuenta.columnas";

    /// <summary>
    /// 2026-11-15 (pedido del dueño): las columnas opcionales de las líneas del libro auxiliar, JSON con los códigos de
    /// <see cref="Accounting.ColumnasDelLibroAuxiliar"/>; sin fila = las de por defecto.
    /// </summary>
    public const string ColumnasLibroAuxiliar = "contabilidad.libro-auxiliar.columnas";

    /// <summary>2026-11-15: si el libro auxiliar abre con «Sólo cuentas de movimiento» (<c>si</c> | <c>no</c>; sin fila = no).</summary>
    public const string LibroAuxiliarSoloMovimiento = "contabilidad.libro-auxiliar.solo-movimiento";

    /// <summary>2026-12-20: si el libro auxiliar abre con «Mostrar movimientos de cada cuenta» (<c>si</c> | <c>no</c>; sin fila = no).</summary>
    public const string LibroAuxiliarMovimientosPorCuenta = "contabilidad.libro-auxiliar.movimientos-por-cuenta";

    /// <summary>
    /// 2026-12-21 (pedido del dueño): el tamaño de letra de las tablas del libro auxiliar (<c>pequena</c> | <c>normal</c> | <c>grande</c> |
    /// <c>muy-grande</c>; sin fila = normal). Sólo la pantalla: los archivos no cambian.
    /// </summary>
    public const string LibroAuxiliarTamanoDeLetra = "contabilidad.libro-auxiliar.tamano-de-letra";

    /// <summary>
    /// 2026-11-16 (pedido del dueño): el tamaño del texto de encabezados y detalle del estado de cuenta de Cartera y del detalle de una
    /// obligación en la caja (<c>pequeno</c> | <c>normal</c> | <c>grande</c>; sin fila = normal). Sólo esas pantallas; la escala global es <see cref="Escala"/>.
    /// </summary>
    public const string TamanoTextoEstadoDeCuenta = "cartera.estado-de-cuenta.tamano-texto";

    /// <summary>2026-11-16: si los valores del estado de cuenta se ven con centavos (<c>si</c> | <c>no</c>; sin fila = no).</summary>
    public const string DecimalesEstadoDeCuenta = "cartera.estado-de-cuenta.decimales";

    /// <summary>
    /// 2026-12-17 (pedido del dueño): las columnas que salen en el PDF y el Word del estado de cuenta, JSON con los códigos de
    /// <see cref="IngenIA365ERP.Domain.Lending.PersonStatement.ColumnasDelEstadoDeCuenta"/>; salen las que caben (<see cref="IngenIA365ERP.Domain.Lending.PersonStatement.HojaDelEstadoDeCuenta"/>).
    /// Sin fila = las de por defecto de la hoja.
    /// </summary>
    public const string ColumnasHojaEstadoDeCuenta = "cartera.estado-de-cuenta.columnas-hoja";

    /// <summary>2026-12-17: cómo va la hoja del PDF y del Word (<c>vertical</c> | <c>horizontal</c>; sin fila = vertical).</summary>
    public const string HojaEstadoDeCuenta = "cartera.estado-de-cuenta.hoja";

    /// <summary>
    /// 2026-11-23 (pedido del dueño): cómo imprime la caja el recibo al confirmarlo (<c>preguntar</c> | <c>tirilla</c> | <c>carta</c>; sin fila =
    /// preguntar, que es como funcionaba: sólo los botones). Con tirilla o carta imprime solo, con el diálogo de impresión, sin descargar el PDF.
    /// </summary>
    public const string ImpresionReciboCaja = "recaudo.caja.impresion";

    /// <summary>
    /// 2026-11-29 (pedido del dueño): cómo muestra el balance de prueba los saldos (<c>debito-credito</c> | <c>naturaleza</c>; sin fila =
    /// débito y crédito separados).
    /// </summary>
    public const string BalanceDePruebaPresentacion = "contabilidad.balance-de-prueba.presentacion";

    /// <summary>
    /// 2026-12-21 (pedido del dueño): cómo lee el usuario los informes contables: la unidad (<c>units</c> | <c>thousands</c> | <c>millions</c>), si van
    /// acumulados del año (<c>si</c> | <c>no</c>) y con qué se comparan (<c>none</c> | <c>previous-year</c> | <c>previous-period</c>). Sin fila: pesos, del
    /// rango y sin comparar; los estados financieros, contra el año anterior.
    /// </summary>
    public const string InformesContablesUnidad = "contabilidad.informes.unidad";

    /// <inheritdoc cref="InformesContablesUnidad"/>
    public const string InformesContablesAcumulado = "contabilidad.informes.acumulado";

    /// <inheritdoc cref="InformesContablesUnidad"/>
    public const string InformesContablesComparar = "contabilidad.informes.comparar";

    /// <inheritdoc cref="InformesContablesUnidad"/>
    public const string EstadosFinancierosComparar = "contabilidad.estados-financieros.comparar";

    /// <summary>
    /// 2026-12-02 (pedido del dueño): las columnas opcionales de la lista de comprobantes, JSON con los códigos de
    /// <see cref="Accounting.ColumnasDeComprobantes"/>; sin fila = las de por defecto.
    /// </summary>
    public const string ColumnasComprobantes = "contabilidad.comprobantes.columnas";

    /// <summary>
    /// 2026-12-21 (pedido del dueño): las columnas a la vista al digitar un comprobante, JSON con los códigos de
    /// <see cref="Accounting.VistaDeDigitacion"/>; sin fila = automático (se ocultan las de una sola opción y la base que ninguna cuenta exige).
    /// </summary>
    public const string ComprobanteColumnas = "contabilidad.comprobante.columnas";

    /// <summary>2026-12-21: el detalle de la línea al digitar (<c>boton</c> | <c>linea</c> | <c>oculto</c>; sin fila = botón).</summary>
    public const string ComprobanteDetalle = "contabilidad.comprobante.detalle";

    /// <summary>2026-12-21: cinco tamaños (<see cref="Accounting.VistaDeDigitacion.Tamanos"/>) del ancho de los campos; sin fila = normal.</summary>
    public const string ComprobanteAnchoDeCampos = "contabilidad.comprobante.ancho-de-campos";

    /// <inheritdoc cref="ComprobanteAnchoDeCampos"/>
    public const string ComprobanteTamanoDeLetra = "contabilidad.comprobante.tamano-de-letra";

    /// <inheritdoc cref="ComprobanteAnchoDeCampos"/>
    public const string ComprobanteTamanoDeBotones = "contabilidad.comprobante.tamano-de-botones";

    /// <summary>
    /// Feature 036 (T400): las ventanas del piloto que este usuario ve con la versión nueva de la interfaz en esta cooperativa, JSON con los
    /// códigos de <see cref="Platform.VentanasNuevas"/>; sin fila = ninguna (se suman a las que encienda la cooperativa).
    /// </summary>
    public const string VentanasNuevas = "ui.ventanas-nuevas";

    /// <summary>
    /// Feature 037 (2026-12-19): las vistas guardadas del «Auxiliar por usuario y módulo», JSON <c>[{nombre, consulta}]</c> con hasta
    /// <see cref="Accounting.AuxiliarPorUsuario.MaximoDeVistas"/> vistas; la consulta sólo con las claves de
    /// <see cref="Accounting.AuxiliarPorUsuario.ClavesDeVista"/> (sin fechas). Sin fila = ninguna.
    /// </summary>
    public const string VistasAuxiliarPorUsuario = "contabilidad.auxiliar-usuario-modulo.vistas";

    /// <summary>Claves cuyo valor NO depende de la cooperativa.</summary>
    public static readonly IReadOnlySet<string> Globales =
        new HashSet<string>(StringComparer.Ordinal) { Tema, Densidad, Escala, Contraste, EnterAvanza };

    /// <summary>Claves cuyo valor sí depende de la cooperativa.</summary>
    public static readonly IReadOnlySet<string> PorTenant =
        new HashSet<string>(StringComparer.Ordinal)
        {
            PaginaInicio, Favoritos, Accesos, Tablero, ColumnasEstadoDeCuenta, ColumnasLibroAuxiliar, LibroAuxiliarSoloMovimiento, LibroAuxiliarMovimientosPorCuenta, LibroAuxiliarTamanoDeLetra,
            TamanoTextoEstadoDeCuenta, DecimalesEstadoDeCuenta, ColumnasHojaEstadoDeCuenta, HojaEstadoDeCuenta, ImpresionReciboCaja, BalanceDePruebaPresentacion, ColumnasComprobantes,
            VentanasNuevas, VistasAuxiliarPorUsuario,
            InformesContablesUnidad, InformesContablesAcumulado, InformesContablesComparar, EstadosFinancierosComparar,
            ComprobanteColumnas, ComprobanteDetalle, ComprobanteAnchoDeCampos, ComprobanteTamanoDeLetra, ComprobanteTamanoDeBotones,
        };

    public static bool EsValida(string clave) =>
        Globales.Contains(clave) || PorTenant.Contains(clave);

    /// <summary>
    /// Valores admitidos por clave. Sirven de lista blanca en el validador:
    /// estos valores terminan como atributos del elemento raíz del HTML, así
    /// que aceptar texto libre sería inyectarlo en el documento.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> ValoresAdmitidos =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            [Tema] = new HashSet<string>(StringComparer.Ordinal) { "claro", "oscuro" },
            [Densidad] = new HashSet<string>(StringComparer.Ordinal) { "comoda", "compacta" },
            [Escala] = new HashSet<string>(StringComparer.Ordinal) { "normal", "grande", "muy-grande" },
            [Contraste] = new HashSet<string>(StringComparer.Ordinal) { "normal", "alto" },
            [EnterAvanza] = new HashSet<string>(StringComparer.Ordinal) { "si", "no" },
            [LibroAuxiliarSoloMovimiento] = new HashSet<string>(StringComparer.Ordinal) { "si", "no" },
            [LibroAuxiliarMovimientosPorCuenta] = new HashSet<string>(StringComparer.Ordinal) { "si", "no" },
            [LibroAuxiliarTamanoDeLetra] = new HashSet<string>(StringComparer.Ordinal) { "pequena", "normal", "grande", "muy-grande" },
            [TamanoTextoEstadoDeCuenta] = new HashSet<string>(StringComparer.Ordinal) { "pequeno", "normal", "grande" },
            [DecimalesEstadoDeCuenta] = new HashSet<string>(StringComparer.Ordinal) { "si", "no" },
            [HojaEstadoDeCuenta] = new HashSet<string>(StringComparer.Ordinal)
                { IngenIA365ERP.Domain.Lending.PersonStatement.HojaDelEstadoDeCuenta.Vertical, IngenIA365ERP.Domain.Lending.PersonStatement.HojaDelEstadoDeCuenta.Horizontal },
            [ImpresionReciboCaja] = new HashSet<string>(StringComparer.Ordinal) { "preguntar", "tirilla", "carta" },
            [BalanceDePruebaPresentacion] = new HashSet<string>(StringComparer.Ordinal) { "debito-credito", "naturaleza" },
            [InformesContablesUnidad] = new HashSet<string>(StringComparer.Ordinal) { "units", "thousands", "millions" },
            [InformesContablesAcumulado] = new HashSet<string>(StringComparer.Ordinal) { "si", "no" },
            [InformesContablesComparar] = new HashSet<string>(StringComparer.Ordinal) { "none", "previous-year", "previous-period" },
            [EstadosFinancierosComparar] = new HashSet<string>(StringComparer.Ordinal) { "none", "previous-year", "previous-period" },
            [ComprobanteDetalle] = IngenIA365ERP.Domain.Accounting.VistaDeDigitacion.ModosDeDetalle,
            [ComprobanteAnchoDeCampos] = IngenIA365ERP.Domain.Accounting.VistaDeDigitacion.Tamanos,
            [ComprobanteTamanoDeLetra] = IngenIA365ERP.Domain.Accounting.VistaDeDigitacion.Tamanos,
            [ComprobanteTamanoDeBotones] = IngenIA365ERP.Domain.Accounting.VistaDeDigitacion.Tamanos,
        };
}

/// <summary>
/// Reglas de los accesos directos del tablero (<see cref="UserSettingKeys.Accesos"/>). El ícono y el color son de una lista
/// cerrada: terminan como clases en el HTML, y texto libre ahí sería inyectarlo. La pantalla (Shared) repite estas listas.
/// </summary>
public static class AccesosDirectos
{
    public const int Maximo = 10;

    public const int MaximoNombre = 40;

    public static readonly IReadOnlySet<string> Iconos = new HashSet<string>(StringComparer.Ordinal)
    {
        "e-home", "e-people", "e-user", "e-money", "e-bank", "e-chart", "e-grid-view", "e-list-unordered", "e-description",
        "e-file-document", "e-table", "e-calculator", "e-calendar", "e-clock", "e-cart", "e-print", "e-search", "e-settings",
        "e-lock", "e-history", "e-send", "e-export-excel", "e-export-pdf", "e-upload", "e-download", "e-timeline-today",
        "e-warning", "e-circle-info",
    };

    /// <summary>Colores por nombre: cada uno es un token del sistema de diseño (tokens.css), nunca un color literal.</summary>
    public static readonly IReadOnlySet<string> Colores = new HashSet<string>(StringComparer.Ordinal)
    {
        "acento", "exito", "info", "alerta", "peligro", "realce",
    };
}
