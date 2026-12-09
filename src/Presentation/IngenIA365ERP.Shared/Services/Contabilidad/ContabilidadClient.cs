using System.Net.Http.Headers;
using System.Net.Http.Json;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// Cliente tipado del módulo contable (feature 009), mismo molde que <see cref="NominaClient"/>:
/// adjunta el token desde <see cref="CentralAuthClient"/> porque durante el prerenderizado en el
/// servidor el almacenamiento seguro está vacío y un <c>HttpClient</c> plano saldría sin
/// autorización. Cada historia añade aquí sus métodos; los DTOs viven en
/// <c>ContabilidadDtos.cs</c> y son el espejo de <c>contracts/api.md</c>.
/// </summary>
public sealed partial class ContabilidadClient(HttpClient http, CentralAuthClient auth) : IFuenteDeSaldosContables
{
    private const string Base = "/api/accounting";

    // ------------------------------------------------------------ configuración y catálogos --

    public Task<InvitationApiResult<ConfiguracionContableDto>> ObtenerConfiguracionAsync(CancellationToken ct = default) =>
        EnviarAsync<ConfiguracionContableDto>(HttpMethod.Get, $"{Base}/setup", null, ct);

    public Task<InvitationApiResult<InicializacionDto>> InicializarAsync(InicializarContabilidadRequest request, CancellationToken ct = default) =>
        EnviarAsync<InicializacionDto>(HttpMethod.Post, $"{Base}/setup/initialize", request, ct);

    public Task<InvitationApiResult<EmptyResponse>> ActualizarConfiguracionAsync(ActualizarConfiguracionRequest request, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Put, $"{Base}/setup", request, ct);

    public Task<InvitationApiResult<IReadOnlyList<CatalogoContableDto>>> ListarCatalogosAsync(CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<CatalogoContableDto>>(HttpMethod.Get, $"{Base}/setup/catalogs", null, ct);

    public Task<InvitationApiResult<IReadOnlyList<EntradaDeCatalogoDto>>> ListarEntradasDeCatalogoAsync(string code, byte? level = null, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<EntradaDeCatalogoDto>>(HttpMethod.Get,
            $"{Base}/setup/catalogs/{Uri.EscapeDataString(code)}/entries{(level is { } l ? $"?level={l}" : string.Empty)}", null, ct);

    public Task<ResultadoContable<ImportacionDeCatalogoDto>> ImportarCatalogoAsync(string nombre, string archivo, byte[] contenido, CancellationToken ct = default) =>
        SubirAsync<ImportacionDeCatalogoDto>($"{Base}/setup/catalogs/import", archivo, contenido, new Dictionary<string, string> { ["name"] = nombre }, ct);

    public Task<InvitationApiResult<EmptyResponse>> ValidarCatalogoAsync(string code, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Post, $"{Base}/setup/catalogs/{Uri.EscapeDataString(code)}/validate", null, ct);

    public Task<InvitationApiResult<EmptyResponse>> RetirarCatalogoAsync(string code, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Delete, $"{Base}/setup/catalogs/{Uri.EscapeDataString(code)}", null, ct);

    public Task<InvitationApiResult<IReadOnlyList<CuentaNuevaDeCatalogoDto>>> CuentasNuevasDelCatalogoAsync(CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<CuentaNuevaDeCatalogoDto>>(HttpMethod.Get, $"{Base}/setup/catalogs/updates", null, ct);

    public Task<InvitationApiResult<InicializacionDto>> AdoptarCuentasNuevasAsync(IReadOnlyList<string> codes, CancellationToken ct = default) =>
        EnviarAsync<InicializacionDto>(HttpMethod.Post, $"{Base}/setup/catalogs/updates/adopt", new { Codes = codes }, ct);

    // -------------------------------------------------------------------------- plan de cuentas --

    public Task<InvitationApiResult<IReadOnlyList<CuentaNodoDto>>> ArbolDeCuentasAsync(Guid? parent = null, bool onlyActive = false, bool todo = false, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<CuentaNodoDto>>(HttpMethod.Get,
            $"{Base}/accounts/tree?onlyActive={(onlyActive ? "true" : "false")}&all={(todo ? "true" : "false")}{(parent is { } p ? $"&parent={p}" : string.Empty)}", null, ct);

    public Task<InvitationApiResult<IReadOnlyList<CuentaBuscadaDto>>> BuscarCuentasAsync(string q, string? module = null, bool onlyMovement = true, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<CuentaBuscadaDto>>(HttpMethod.Get,
            $"{Base}/accounts/search?q={Uri.EscapeDataString(q)}&onlyMovement={(onlyMovement ? "true" : "false")}{(string.IsNullOrWhiteSpace(module) ? string.Empty : $"&module={Uri.EscapeDataString(module)}")}", null, ct);

    public Task<InvitationApiResult<CuentaDto>> ObtenerCuentaAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<CuentaDto>(HttpMethod.Get, $"{Base}/accounts/{id}", null, ct);

    public Task<InvitationApiResult<IReadOnlyList<EventoDeCuentaDto>>> HistorialDeCuentaAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<EventoDeCuentaDto>>(HttpMethod.Get, $"{Base}/accounts/{id}/history", null, ct);

    public Task<InvitationApiResult<ArchivoDescargado>> PlantillaDeCuentasAsync(CancellationToken ct = default) =>
        DescargarAsync($"{Base}/accounts/template.xlsx", ct);

    public Task<ResultadoContable<ImportacionDeCuentasDto>> ImportarCuentasAsync(string archivo, byte[] contenido, CancellationToken ct = default) =>
        SubirAsync<ImportacionDeCuentasDto>($"{Base}/accounts/import", archivo, contenido, null, ct);

    public Task<InvitationApiResult<CreadoDto>> CrearCuentaAsync(CuentaRequest request, CancellationToken ct = default) =>
        EnviarAsync<CreadoDto>(HttpMethod.Post, $"{Base}/accounts", request, ct);

    public Task<InvitationApiResult<EmptyResponse>> ActualizarCuentaAsync(Guid id, CuentaRequest request, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Put, $"{Base}/accounts/{id}", request, ct);

    public Task<InvitationApiResult<EmptyResponse>> InactivarCuentaAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Post, $"{Base}/accounts/{id}/deactivate", null, ct);

    public Task<InvitationApiResult<EmptyResponse>> ActivarCuentaAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Post, $"{Base}/accounts/{id}/activate", null, ct);

    public Task<InvitationApiResult<EmptyResponse>> EliminarCuentaAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Delete, $"{Base}/accounts/{id}", null, ct);

    public Task<InvitationApiResult<IReadOnlyList<ParametrizacionInvalidaDto>>> ParametrizacionesInvalidasAsync(CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<ParametrizacionInvalidaDto>>(HttpMethod.Get, $"{Base}/accounts/invalid-parameterizations", null, ct);

    // ------------------------------------------------------- tipos de comprobante y de cruce --

    public Task<InvitationApiResult<IReadOnlyList<TipoComprobanteDto>>> ListarTiposDeComprobanteAsync(bool incluirInactivos = false, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<TipoComprobanteDto>>(HttpMethod.Get, $"{Base}/voucher-types?includeInactive={(incluirInactivos ? "true" : "false")}", null, ct);

    public Task<InvitationApiResult<CreadoDto>> CrearTipoDeComprobanteAsync(TipoComprobanteRequest request, CancellationToken ct = default) =>
        EnviarAsync<CreadoDto>(HttpMethod.Post, $"{Base}/voucher-types", request, ct);

    public Task<InvitationApiResult<EmptyResponse>> ActualizarTipoDeComprobanteAsync(Guid id, TipoComprobanteRequest request, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Put, $"{Base}/voucher-types/{id}", request, ct);

    public Task<InvitationApiResult<EmptyResponse>> InactivarTipoDeComprobanteAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Post, $"{Base}/voucher-types/{id}/deactivate", null, ct);

    public Task<InvitationApiResult<EmptyResponse>> ActivarTipoDeComprobanteAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Post, $"{Base}/voucher-types/{id}/activate", null, ct);

    public Task<InvitationApiResult<IReadOnlyList<TipoCruceDto>>> ListarTiposDeCruceAsync(bool incluirInactivos = false, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<TipoCruceDto>>(HttpMethod.Get, $"{Base}/cross-document-types?includeInactive={(incluirInactivos ? "true" : "false")}", null, ct);

    public Task<InvitationApiResult<CreadoDto>> CrearTipoDeCruceAsync(TipoCruceRequest request, CancellationToken ct = default) =>
        EnviarAsync<CreadoDto>(HttpMethod.Post, $"{Base}/cross-document-types", request, ct);

    public Task<InvitationApiResult<EmptyResponse>> ActualizarTipoDeCruceAsync(Guid id, TipoCruceRequest request, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Put, $"{Base}/cross-document-types/{id}", request, ct);

    // ----------------------------------------------------------------------------- períodos --

    public Task<InvitationApiResult<EjercicioDto>> ObtenerEjercicioAsync(int year, CancellationToken ct = default) =>
        EnviarAsync<EjercicioDto>(HttpMethod.Get, $"{Base}/periods?year={year}", null, ct);

    public Task<InvitationApiResult<IReadOnlyList<int>>> ListarEjerciciosAsync(CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<int>>(HttpMethod.Get, $"{Base}/periods/years", null, ct);

    public Task<InvitationApiResult<EjercicioDto>> AbrirEjercicioAsync(int year, CancellationToken ct = default) =>
        EnviarAsync<EjercicioDto>(HttpMethod.Post, $"{Base}/periods/years", new AbrirEjercicioRequest(year), ct);

    public Task<InvitationApiResult<EmptyResponse>> CerrarPeriodoAsync(int year, int month, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Post, $"{Base}/periods/{year}/{month}/close", null, ct);

    /// <summary>
    /// Feature 012, US7 (T536; contracts/contabilidad.md §8): cerrar conservando el <c>data</c> del error. Con operaciones de
    /// Inventario del mes que Contabilidad aún no recibe responde <see cref="CodigoInventarioPendiente"/> con
    /// <c>{ pending, inBatch, rejected, oldestOperationDate, types[] }</c>; <paramref name="reconocerPendientesDeInventario"/> cierra
    /// de todos modos (queda auditado).
    /// </summary>
    public Task<ResultadoContable<EmptyResponse>> CerrarPeriodoAsync(int year, int month, bool reconocerPendientesDeInventario, CancellationToken ct = default) =>
        EnviarConDatosAsync<EmptyResponse>(HttpMethod.Post, $"{Base}/periods/{year}/{month}/close",
            new CerrarPeriodoContableRequest(reconocerPendientesDeInventario), ct);

    public const string CodigoInventarioPendiente = "Accounting.Period.InventoryPending";

    /// <summary>
    /// Feature 013, US7 (T0652; contracts/api.md §24): cerrar reconociendo lo que corresponda de Inventario y de Cartera. Sin reconocer,
    /// Cartera puede responder <c>Accounting.Period.LendingPending</c> (hechos sin procesar) o <c>Accounting.Period.LendingLoadWillExpire</c>
    /// (una carga sin activar); <c>Accounting.Period.LendingNotClosed</c> no se reconoce.
    /// </summary>
    public Task<ResultadoContable<EmptyResponse>> CerrarPeriodoAsync(int year, int month, bool reconocerPendientesDeInventario,
        bool reconocerPendientesDeCartera, bool reconocerCargaDeCartera, CancellationToken ct = default) =>
        CerrarPeriodoAsync(year, month, reconocerPendientesDeInventario, reconocerPendientesDeCartera, reconocerCargaDeCartera, false, ct);

    /// <summary>
    /// Feature 015, T1 (T0422; FR-132): con el reconocimiento de los avisos operativos de Recaudo y Tesorería —conciliaciones del mes abiertas
    /// (<see cref="CodigoConciliacionesAbiertas"/>) y sesiones de caja sin cerrar (<see cref="CodigoSesionesSinCerrar"/>)—, que bloquean si la cooperativa lo configura.
    /// </summary>
    public Task<ResultadoContable<EmptyResponse>> CerrarPeriodoAsync(int year, int month, bool reconocerPendientesDeInventario,
        bool reconocerPendientesDeCartera, bool reconocerCargaDeCartera, bool reconocerPendientesOperativos, CancellationToken ct = default) =>
        EnviarConDatosAsync<EmptyResponse>(HttpMethod.Post, $"{Base}/periods/{year}/{month}/close",
            new CerrarPeriodoContableRequest(reconocerPendientesDeInventario, reconocerPendientesDeCartera, reconocerCargaDeCartera, reconocerPendientesOperativos), ct);

    public const string CodigoConciliacionesAbiertas = "Accounting.Period.ReconciliationsOpen";
    public const string CodigoSesionesSinCerrar = "Accounting.Period.CashSessionsOpen";

    public Task<InvitationApiResult<EmptyResponse>> ReabrirPeriodoAsync(int year, int month, string motivo, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Post, $"{Base}/periods/{year}/{month}/reopen", new MotivoRequest(motivo), ct);

    public Task<InvitationApiResult<CierreDeEjercicioDto>> CerrarEjercicioAsync(int year, CancellationToken ct = default) =>
        EnviarAsync<CierreDeEjercicioDto>(HttpMethod.Post, $"{Base}/periods/years/{year}/close", null, ct);

    public Task<InvitationApiResult<CierreDeEjercicioDto>> ReabrirEjercicioAsync(int year, string motivo, CancellationToken ct = default) =>
        EnviarAsync<CierreDeEjercicioDto>(HttpMethod.Post, $"{Base}/periods/years/{year}/reopen", new MotivoRequest(motivo), ct);

    // -------------------------------------------------------------------------- comprobantes --

    public Task<InvitationApiResult<PaginaDto<ComprobanteResumenDto>>> ListarComprobantesAsync(FiltroDeComprobantes filtro, CancellationToken ct = default) =>
        EnviarAsync<PaginaDto<ComprobanteResumenDto>>(HttpMethod.Get, $"{Base}/documents?{ConsultaDeLaLista(filtro)}", null, ct);

    /// <summary>2026-12-02: la lista filtrada, en el orden de la pantalla, a Excel.</summary>
    public Task<InvitationApiResult<ArchivoDescargado>> ExportarListaDeComprobantesAsync(FiltroDeComprobantes filtro, CancellationToken ct = default) =>
        DescargarAsync($"{Base}/documents/list-export?{ConsultaDeLaLista(filtro)}", ct);

    private static string ConsultaDeLaLista(FiltroDeComprobantes f)
    {
        var q = new List<string> { $"page={f.Page}", $"pageSize={f.PageSize}" };
        void Texto(string clave, string? valor) { if (!string.IsNullOrWhiteSpace(valor)) q.Add($"{clave}={Uri.EscapeDataString(valor.Trim())}"); }
        if (f.From is { } desde) q.Add($"from={desde:yyyy-MM-dd}");
        if (f.To is { } hasta) q.Add($"to={hasta:yyyy-MM-dd}");
        Texto("voucherType", f.VoucherType);
        Texto("status", f.Status);
        Texto("origin", f.Origin);
        Texto("kind", f.Kind);
        if (f.Number is { } numero) q.Add($"number={numero}");
        if (f.NumberTo is { } numeroHasta) q.Add($"numberTo={numeroHasta}");
        if (f.Person is { } persona) q.Add($"person={persona}");
        if (f.Branch is { } sucursal) q.Add($"branch={sucursal}");
        Texto("account", f.Account);
        Texto("text", f.Text);
        Texto("user", f.User);
        Texto("crossDocument", f.CrossDocument);
        if (f.AmountFrom is { } minimo) q.Add($"amountFrom={minimo.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        if (f.AmountTo is { } maximo) q.Add($"amountTo={maximo.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        if (!string.IsNullOrWhiteSpace(f.SortBy)) { q.Add($"sortBy={Uri.EscapeDataString(f.SortBy)}"); q.Add($"sortDesc={(f.SortDescending ? "true" : "false")}"); }
        return string.Join('&', q);
    }

    /// <summary>2026-12-02: la ruta de los saldos para digitar del comprobante (<c>Accounting.Vouchers.Create</c>).</summary>
    public const string RutaDeSaldos = Base + "/documents/entry-balances";

    /// <summary>
    /// 2026-12-09 (feature 035, entrega E): los mismos saldos, terceros y documentos cruce leídos de otra ruta que manda las mismas consultas —las notas de
    /// ajuste de cartera los sirven con su permiso en <c>/api/lending/adjustments/accounting/entry-balances</c>—, para que las ventanas del comprobante sirvan
    /// igual en otro módulo. (nuevo)
    /// </summary>
    public IFuenteDeSaldosContables FuenteEn(string rutaDeSaldos) => new FuenteEnRuta(this, rutaDeSaldos);

    /// <summary>2026-12-02: los saldos de la línea que se digita, a la fecha del comprobante (informativos).</summary>
    public Task<InvitationApiResult<SaldosDeLaLineaDto>> SaldosDeLaLineaAsync(Guid cuenta, DateOnly fecha, Guid? persona, string? tipoCruce, string? numeroCruce,
        Guid? centro, CancellationToken ct = default) =>
        SaldosEnAsync(RutaDeSaldos, cuenta, fecha, persona, tipoCruce, numeroCruce, centro, ct);

    public Task<InvitationApiResult<PaginaDto<TerceroConSaldoDto>>> TercerosConSaldoAsync(Guid cuenta, DateOnly fecha, string? buscar, int pagina, int tamano = 10,
        CancellationToken ct = default) =>
        TercerosEnAsync(RutaDeSaldos, cuenta, fecha, buscar, pagina, tamano, ct);

    public Task<InvitationApiResult<IReadOnlyList<DocumentoCruceConSaldoDto>>> DocumentosCruceConSaldoAsync(Guid cuenta, Guid persona, DateOnly fecha, bool soloAbiertos,
        int cuantos = 10, CancellationToken ct = default) =>
        CrucesEnAsync(RutaDeSaldos, cuenta, persona, fecha, soloAbiertos, cuantos, ct);

    private Task<InvitationApiResult<SaldosDeLaLineaDto>> SaldosEnAsync(string ruta, Guid cuenta, DateOnly fecha, Guid? persona, string? tipoCruce,
        string? numeroCruce, Guid? centro, CancellationToken ct)
    {
        var url = $"{ruta}?account={cuenta}&date={fecha:yyyy-MM-dd}";
        if (persona is { } p) url += $"&person={p}";
        if (!string.IsNullOrWhiteSpace(tipoCruce) && !string.IsNullOrWhiteSpace(numeroCruce))
            url += $"&crossType={Uri.EscapeDataString(tipoCruce)}&crossNumber={Uri.EscapeDataString(numeroCruce)}";
        if (centro is { } c) url += $"&costCenter={c}";
        return EnviarAsync<SaldosDeLaLineaDto>(HttpMethod.Get, url, null, ct);
    }

    private Task<InvitationApiResult<PaginaDto<TerceroConSaldoDto>>> TercerosEnAsync(string ruta, Guid cuenta, DateOnly fecha, string? buscar, int pagina, int tamano,
        CancellationToken ct) =>
        EnviarAsync<PaginaDto<TerceroConSaldoDto>>(HttpMethod.Get,
            $"{ruta}/third-parties?account={cuenta}&date={fecha:yyyy-MM-dd}&page={pagina}&pageSize={tamano}"
            + (string.IsNullOrWhiteSpace(buscar) ? "" : $"&search={Uri.EscapeDataString(buscar.Trim())}"), null, ct);

    private Task<InvitationApiResult<IReadOnlyList<DocumentoCruceConSaldoDto>>> CrucesEnAsync(string ruta, Guid cuenta, Guid persona, DateOnly fecha, bool soloAbiertos,
        int cuantos, CancellationToken ct) =>
        EnviarAsync<IReadOnlyList<DocumentoCruceConSaldoDto>>(HttpMethod.Get,
            $"{ruta}/cross-documents?account={cuenta}&person={persona}&date={fecha:yyyy-MM-dd}&onlyOpen={(soloAbiertos ? "true" : "false")}&take={cuantos}",
            null, ct);

    /// <summary>Los saldos, terceros y cruces de otra ruta con el mismo contrato.</summary>
    private sealed class FuenteEnRuta(ContabilidadClient cliente, string ruta) : IFuenteDeSaldosContables
    {
        public Task<InvitationApiResult<SaldosDeLaLineaDto>> SaldosDeLaLineaAsync(Guid cuenta, DateOnly fecha, Guid? persona, string? tipoCruce, string? numeroCruce,
            Guid? centro, CancellationToken ct = default) =>
            cliente.SaldosEnAsync(ruta, cuenta, fecha, persona, tipoCruce, numeroCruce, centro, ct);

        public Task<InvitationApiResult<PaginaDto<TerceroConSaldoDto>>> TercerosConSaldoAsync(Guid cuenta, DateOnly fecha, string? buscar, int pagina, int tamano = 10,
            CancellationToken ct = default) =>
            cliente.TercerosEnAsync(ruta, cuenta, fecha, buscar, pagina, tamano, ct);

        public Task<InvitationApiResult<IReadOnlyList<DocumentoCruceConSaldoDto>>> DocumentosCruceConSaldoAsync(Guid cuenta, Guid persona, DateOnly fecha,
            bool soloAbiertos, int cuantos = 10, CancellationToken ct = default) =>
            cliente.CrucesEnAsync(ruta, cuenta, persona, fecha, soloAbiertos, cuantos, ct);
    }

    public Task<InvitationApiResult<ComprobanteDto>> ObtenerComprobanteAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<ComprobanteDto>(HttpMethod.Get, $"{Base}/documents/{id}", null, ct);

    public Task<InvitationApiResult<ComprobanteDto>> ComprobanteDeOrigenAsync(string module, Guid sourcePublicId, CancellationToken ct = default) =>
        EnviarAsync<ComprobanteDto>(HttpMethod.Get, $"{Base}/documents/by-source?module={Uri.EscapeDataString(module)}&sourcePublicId={sourcePublicId}", null, ct);

    public Task<InvitationApiResult<IReadOnlyList<ComprobanteResumenDto>>> MisBorradoresAsync(CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<ComprobanteResumenDto>>(HttpMethod.Get, $"{Base}/documents/my-drafts", null, ct);

    public Task<InvitationApiResult<BorradorGuardadoDto>> GuardarBorradorAsync(BorradorRequest request, CancellationToken ct = default) =>
        EnviarAsync<BorradorGuardadoDto>(HttpMethod.Post, $"{Base}/documents/drafts", request, ct);

    public Task<InvitationApiResult<BorradorGuardadoDto>> ActualizarBorradorAsync(Guid id, BorradorRequest request, CancellationToken ct = default) =>
        EnviarAsync<BorradorGuardadoDto>(HttpMethod.Put, $"{Base}/documents/drafts/{id}", request, ct);

    /// <summary>
    /// Feature 011 (R10): con soportes y sin <paramref name="borrarSoportes"/> responde
    /// <see cref="CodigoTieneSoportes"/> con <c>data.count</c>; la pantalla confirma y reintenta con la marca.
    /// </summary>
    public Task<ResultadoContable<EmptyResponse>> DescartarBorradorAsync(Guid id, bool borrarSoportes = false, CancellationToken ct = default) =>
        EnviarConDatosAsync<EmptyResponse>(HttpMethod.Delete,
            $"{Base}/documents/drafts/{id}{(borrarSoportes ? "?deleteAttachments=true" : string.Empty)}", null, ct);

    public const string CodigoTieneSoportes = "Accounting.Document.HasAttachments";

    /// <summary>2026-11-16: el modo de F2 y la sucursal propuesta para la ventana de comprobantes.</summary>
    public Task<InvitationApiResult<AjustesDeDigitacionDto>> AjustesDeDigitacionAsync(CancellationToken ct = default) =>
        EnviarAsync<AjustesDeDigitacionDto>(HttpMethod.Get, $"{Base}/documents/entry-settings", null, ct);

    public Task<InvitationApiResult<ValidacionDto>> ValidarAsync(BorradorRequest request, CancellationToken ct = default) =>
        EnviarAsync<ValidacionDto>(HttpMethod.Post, $"{Base}/documents/validate", request, ct);

    public Task<ResultadoContable<ContabilizadoDto>> ContabilizarAsync(Guid id, CancellationToken ct = default) =>
        EnviarConDatosAsync<ContabilizadoDto>(HttpMethod.Post, $"{Base}/documents/{id}/post", null, ct);

    public Task<ResultadoContable<ReversadoDto>> ReversarAsync(Guid id, ReversionRequest request, CancellationToken ct = default) =>
        EnviarConDatosAsync<ReversadoDto>(HttpMethod.Post, $"{Base}/documents/{id}/reverse", request, ct);

    public Task<InvitationApiResult<ArchivoDescargado>> ImprimirComprobanteAsync(Guid id, CancellationToken ct = default) =>
        DescargarAsync($"{Base}/documents/{id}/print", ct);

    /// <summary>2026-11-16: el comprobante en Excel, con filtro en los encabezados.</summary>
    public Task<InvitationApiResult<ArchivoDescargado>> ExportarComprobanteAsync(Guid id, CancellationToken ct = default) =>
        DescargarAsync($"{Base}/documents/{id}/export", ct);

    // ------------------------------------------------------------------------------- apertura --

    public Task<InvitationApiResult<EstadoDeAperturaDto>> EstadoDeAperturaAsync(CancellationToken ct = default) =>
        EnviarAsync<EstadoDeAperturaDto>(HttpMethod.Get, $"{Base}/opening", null, ct);

    public Task<InvitationApiResult<ArchivoDescargado>> PlantillaDeAperturaAsync(CancellationToken ct = default) =>
        DescargarAsync($"{Base}/opening/template.xlsx", ct);

    public Task<ResultadoContable<AperturaImportadaDto>> ImportarAperturaAsync(string archivo, byte[] contenido, DateOnly? fecha = null, CancellationToken ct = default) =>
        SubirAsync<AperturaImportadaDto>($"{Base}/opening/import", archivo, contenido,
            fecha is { } f ? new Dictionary<string, string> { ["date"] = f.ToString("yyyy-MM-dd") } : null, ct);

    // -------------------------------------------------------------------------------- común --

    /// <summary>Como <c>EnviarAsync</c>, pero conserva <c>data</c> (errores por línea de un comprobante).</summary>
    private async Task<ResultadoContable<T>> EnviarConDatosAsync<T>(HttpMethod metodo, string url, object? cuerpo, CancellationToken ct)
    {
        var token = auth.CurrentAccessToken;
        if (token is null) return ResultadoContable<T>.SinToken();
        try
        {
            using var req = new HttpRequestMessage(metodo, url);
            if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
            var resp = await http.SendAsync(req, ct);
            return await ResultadoContable<T>.DesdeAsync(resp, ct);
        }
        catch (HttpRequestException ex)
        {
            return ResultadoContable<T>.ErrorDeRed(ex.Message);
        }
        catch (System.Text.Json.JsonException ex)
        {
            return new ResultadoContable<T>(false, default, "Generic.RespuestaInesperada", $"El servidor respondió con un formato inesperado: {ex.Message}", 0, null);
        }
    }



    private async Task<InvitationApiResult<T>> EnviarAsync<T>(HttpMethod metodo, string url, object? cuerpo, CancellationToken ct)
    {
        var token = auth.CurrentAccessToken;
        if (token is null)
            return InvitationApiResult<T>.Failure("Identity.NoAccessToken", "Falta el token. Vuelve a iniciar sesión.", 401);

        try
        {
            using var req = new HttpRequestMessage(metodo, url);
            if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
            var resp = await http.SendAsync(req, ct);
            return await CentralAuthApi.ParseAsync<T>(resp, ct);
        }
        catch (HttpRequestException ex)
        {
            return InvitationApiResult<T>.NetworkError(ex.Message);
        }
        catch (System.Text.Json.JsonException ex)
        {
            return InvitationApiResult<T>.Failure("Generic.RespuestaInesperada",
                $"El servidor respondió con un formato inesperado: {ex.Message}", 0);
        }
    }

    /// <summary>Un archivo (multipart) más campos de texto; el servidor responde JSON.</summary>
    private async Task<ResultadoContable<T>> SubirAsync<T>(string url, string archivo, byte[] contenido, IReadOnlyDictionary<string, string>? campos, CancellationToken ct)
    {
        var token = auth.CurrentAccessToken;
        if (token is null)
            return ResultadoContable<T>.SinToken();

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            var multipart = new MultipartFormDataContent();
            var bytes = new ByteArrayContent(contenido);
            bytes.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            multipart.Add(bytes, "archivo", archivo);
            if (campos is not null)
                foreach (var (clave, valor) in campos) multipart.Add(new StringContent(valor), clave);
            req.Content = multipart;
            var resp = await http.SendAsync(req, ct);
            return await ResultadoContable<T>.DesdeAsync(resp, ct);
        }
        catch (HttpRequestException ex)
        {
            return ResultadoContable<T>.ErrorDeRed(ex.Message);
        }
        catch (System.Text.Json.JsonException ex)
        {
            return new ResultadoContable<T>(false, default, "Generic.RespuestaInesperada", $"El servidor respondió con un formato inesperado: {ex.Message}", 0, null);
        }
    }

    private Task<InvitationApiResult<ArchivoDescargado>> DescargarAsync(string url, CancellationToken ct) => DescargarAsync(HttpMethod.Get, url, ct);

    /// <summary>Un archivo de la API; con <see cref="HttpMethod.Post"/> para lo que además deja constancia (el XML de exógena se marca exportado).</summary>
    private async Task<InvitationApiResult<ArchivoDescargado>> DescargarAsync(HttpMethod metodo, string url, CancellationToken ct)
    {
        var token = auth.CurrentAccessToken;
        if (token is null)
            return InvitationApiResult<ArchivoDescargado>.Failure("Identity.NoAccessToken", "Falta el token. Vuelve a iniciar sesión.", 401);
        try
        {
            using var req = new HttpRequestMessage(metodo, url);
            var resp = await http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                return await CentralAuthApi.ParseAsync<ArchivoDescargado>(resp, ct);
            var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
            var nombre = resp.Content.Headers.ContentDisposition?.FileNameStar
                         ?? resp.Content.Headers.ContentDisposition?.FileName?.Trim('"')
                         ?? "archivo";
            return InvitationApiResult<ArchivoDescargado>.Success(
                new ArchivoDescargado(nombre, resp.Content.Headers.ContentType?.MediaType ?? "application/octet-stream", bytes));
        }
        catch (HttpRequestException ex)
        {
            return InvitationApiResult<ArchivoDescargado>.NetworkError(ex.Message);
        }
    }
}
