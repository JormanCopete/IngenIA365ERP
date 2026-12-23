using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Reportes;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// Consultas e informes contables (feature 009 E2, US5): una sola ruta,
/// <c>/api/reports/accounting/{vista}</c>, con la vista en el camino y los filtros en la query
/// string (<see cref="FiltrosDeInformeModelo.ToQuery"/>). En JSON devuelve la tabla que pinta
/// <c>TablaDeReporte</c>; con <c>format=xlsx|pdf|docx</c> devuelve el archivo. Mismo molde que los
/// reportes de nómina (<c>NominaClient.ReporteAsync</c>).
/// </summary>
public sealed partial class ContabilidadClient
{
    private const string BaseInformes = "/api/reports/accounting";

    /// <summary>Vistas que ofrece la API (contracts/api.md §8): la pantalla las nombra por esta clave.</summary>
    public static class Vistas
    {
        public const string LibroAuxiliar = "ledger";
        public const string BalanceDePrueba = "trial-balance";
        /// <summary>2026-11-27: el balance de prueba con cada auxiliar abierto en plano por tercero, documento cruce y centro de costo.</summary>
        public const string BalanceDePruebaDetallado = "trial-balance-detailed";
        /// <summary>2026-11-27: los saldos de una cuenta (o rango) con el mismo detalle; la cuenta es obligatoria.</summary>
        public const string SaldosPorCuenta = "account-balances";
        public const string LibroDiario = "journal";
        public const string LibroMayor = "general-ledger";
        public const string RelacionDeComprobantes = "voucher-list";
        public const string EstadoDeCuentaTercero = "third-party-statement";
        public const string DocumentosPendientes = "pending-documents";
        public const string SaldoDiarioPromedio = "daily-average";
        /// <summary>Feature 037: el auxiliar por usuario y módulo.</summary>
        public const string AuxiliarPorUsuario = "user-module-ledger";
        /// <summary>Feature 039: las facturas de servicios con su estado, la DIAN y los eventos RADIAN que faltan.</summary>
        public const string FacturasDeServicios = "service-invoices";
        public const string SituacionFinanciera = "financial-position";
        public const string Resultados = "income-statement";
        public const string CambiosEnElPatrimonio = "equity-changes";
        public const string FlujoDeEfectivo = "cash-flow";
        public const string EjecucionPresupuestal = "budget-execution";
        /// <summary>Feature 042: los ocho informes del presupuesto, <c>budget/{informe}</c>.</summary>
        public const string Presupuesto = "budget";
        public const string Activos = "assets";
        public const string Retenciones = "withholdings";
        public const string Iva = "vat";
        public const string Ica = "ica";
        public const string Gmf = "gmf";
        /// <summary>Prefijo de la vista de un formulario: <c>tax-form/{código}</c>.</summary>
        public const string Formulario = "tax-form";
    }

    /// <summary>La tabla de una vista con los filtros dados (<paramref name="query"/> sin «?»; puede venir vacía).</summary>
    public Task<InvitationApiResult<TablaReporteDto>> InformeAsync(string vista, string query, CancellationToken ct = default) =>
        EnviarAsync<TablaReporteDto>(HttpMethod.Get, RutaDeInforme(vista, query, null), null, ct);

    /// <summary>La misma vista y los mismos filtros, como archivo (<paramref name="formato"/> xlsx, pdf o docx).</summary>
    public Task<InvitationApiResult<ArchivoDescargado>> DescargarInformeAsync(string vista, string query, string formato, CancellationToken ct = default) =>
        DescargarAsync(RutaDeInforme(vista, query, formato), ct);

    /// <summary>Feature 037: los módulos y los usuarios que registraron comprobantes en el rango, y el tope del rango de la cooperativa.</summary>
    public Task<InvitationApiResult<OpcionesDelAuxiliarDto>> OpcionesDelAuxiliarAsync(DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        var q = new List<string>();
        if (desde is { } d) q.Add($"from={d:yyyy-MM-dd}");
        if (hasta is { } h) q.Add($"to={h:yyyy-MM-dd}");
        var ruta = $"{BaseInformes}/{Vistas.AuxiliarPorUsuario}/options" + (q.Count == 0 ? string.Empty : "?" + string.Join('&', q));
        return EnviarAsync<OpcionesDelAuxiliarDto>(HttpMethod.Get, ruta, null, ct);
    }

    /// <summary>Las sucursales que ve quien consulta (FR-035): para decir por qué un informe sale vacío.</summary>
    public Task<InvitationApiResult<MiAlcanceDeSucursalDto>> MiAlcanceDeSucursalAsync(CancellationToken ct = default) =>
        EnviarAsync<MiAlcanceDeSucursalDto>(HttpMethod.Get, $"{BaseInformes}/branch-scope", null, ct);

    private static string RutaDeInforme(string vista, string query, string? formato)
    {
        var q = query.TrimStart('?');
        if (!string.IsNullOrEmpty(formato)) q = FiltrosDeInformeModelo.Unir(q, $"format={Uri.EscapeDataString(formato)}");
        return string.IsNullOrEmpty(q) ? $"{BaseInformes}/{vista}" : $"{BaseInformes}/{vista}?{q}";
    }
}

/// <summary>
/// El alcance de sucursal de quien consulta (<c>GET /api/reports/accounting/branch-scope</c>). Restringido sin sucursales = tiene
/// oficinas asignadas y ninguna agencia está vinculada a ellas: todo informe sale vacío. (nuevo)
/// </summary>
public sealed record MiAlcanceDeSucursalDto(bool Restringido, IReadOnlyList<string> Sucursales)
{
    public bool SinSucursales => Restringido && Sucursales.Count == 0;

    /// <summary>El aviso para la persona, o nulo si no hay nada que avisar.</summary>
    public string? Aviso => !Restringido ? null
        : SinSucursales
            ? "Sus oficinas asignadas no están vinculadas a ninguna agencia, por eso los informes salen vacíos. Pídale al administrador que vincule la oficina en Maestros › Agencias."
            : $"Ve sólo los movimientos de: {string.Join(", ", Sucursales)}.";
}

/// <summary>Feature 037: una opción de las listas del auxiliar (el valor que viaja y el texto que se lee).</summary>
public sealed record OpcionDelAuxiliarDto(string Valor, string Texto);

/// <summary>Feature 037: las listas del auxiliar por usuario y módulo y el tope del rango (meses) de la cooperativa.</summary>
public sealed record OpcionesDelAuxiliarDto(IReadOnlyList<OpcionDelAuxiliarDto> Modulos, IReadOnlyList<OpcionDelAuxiliarDto> Usuarios, int MesesMaximos);
