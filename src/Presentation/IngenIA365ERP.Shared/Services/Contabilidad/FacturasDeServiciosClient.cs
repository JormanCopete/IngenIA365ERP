using System.Net.Http.Headers;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// Las facturas de servicios y gastos de Contabilidad (feature 039, frente D). La cabecera <c>Authorization</c> la pone el handler de la sesión; toda
/// escritura lleva la clave de su operación, y leer el XML, ver el asiento y las propuestas son consultas. (nuevo)
/// </summary>
public sealed class FacturasDeServiciosClient(HttpClient http, CentralAuthClient auth)
{
    public const string Ruta = "/api/accounting/service-invoices";

    public Task<ResultadoDeInventario<PaginaDeFacturasDeServiciosDto>> ListarAsync(FiltroDeFacturasDeServicios f, CancellationToken ct = default) =>
        Enviar<PaginaDeFacturasDeServiciosDto>(HttpMethod.Get, RutaDeLaLista(f), null, null, ct);

    /// <summary>La ruta de la lista con sus filtros.</summary>
    public static string RutaDeLaLista(FiltroDeFacturasDeServicios f) => EnvioDeVentas.ConQuery(Ruta, EnvioDeVentas.Query(
        ("text", string.IsNullOrWhiteSpace(f.Texto) ? null : f.Texto.Trim()), ("status", string.IsNullOrEmpty(f.Estado) ? null : f.Estado), ("kind", EnvioDeVentas.Texto(f.Clase)),
        ("from", EnvioDeVentas.Texto(f.Desde)), ("to", EnvioDeVentas.Texto(f.Hasta)), ("onlyUnposted", f.SinContabilizar ? "true" : null),
        ("page", EnvioDeVentas.Texto((int?)f.Pagina)), ("pageSize", EnvioDeVentas.Texto((int?)f.Tamano))));

    public Task<ResultadoDeInventario<PreparacionDeFacturasDto>> PreparacionAsync(CancellationToken ct = default) => Enviar<PreparacionDeFacturasDto>(HttpMethod.Get, $"{Ruta}/setup", null, null, ct);

    public Task<ResultadoDeInventario<FacturaDeServiciosDto>> ObtenerAsync(Guid id, CancellationToken ct = default) => Enviar<FacturaDeServiciosDto>(HttpMethod.Get, $"{Ruta}/{id}", null, null, ct);

    /// <summary>Si el proveedor factura o hay que hacerle documento soporte, y su borrador semanal abierto.</summary>
    public Task<ResultadoDeInventario<ProveedorDeFacturaDto>> ProveedorAsync(Guid id, CancellationToken ct = default) =>
        Enviar<ProveedorDeFacturaDto>(HttpMethod.Get, $"{Ruta}/supplier/{id}", null, null, ct);

    public Task<ResultadoDeInventario<FacturaPrellenadaDto>> LeerXmlAsync(string nombre, byte[] contenido, Guid? proveedor, CancellationToken ct = default) =>
        EnviarArchivoAsync<FacturaPrellenadaDto>($"{Ruta}/prefill", nombre, contenido, proveedor, ct);

    public Task<ResultadoDeInventario<AsientoDeFacturaDto>> VerAsientoAsync(FacturaDeServiciosRequest f, CancellationToken ct = default) =>
        Enviar<AsientoDeFacturaDto>(HttpMethod.Post, $"{Ruta}/preview-entry", f, null, ct);

    public Task<ResultadoDeInventario<RetencionesPropuestasDto>> ProponerRetencionesAsync(FacturaDeServiciosRequest f, CancellationToken ct = default) =>
        Enviar<RetencionesPropuestasDto>(HttpMethod.Post, $"{Ruta}/propose-withholdings", f, null, ct);

    public Task<ResultadoDeInventario<IReadOnlyList<LineaSugeridaDto>>> SugerirCuentasAsync(Guid proveedor, IReadOnlyList<string> descripciones, CancellationToken ct = default) =>
        Enviar<IReadOnlyList<LineaSugeridaDto>>(HttpMethod.Post, $"{Ruta}/suggest-accounts", new { supplierPublicId = proveedor, descriptions = descripciones }, null, ct);

    /// <summary>Guarda el borrador: sin <paramref name="id"/> lo crea.</summary>
    public Task<ResultadoDeInventario<FacturaGuardadaDto>> GuardarAsync(Guid? id, FacturaDeServiciosRequest f, ClaveDeOperacion clave, CancellationToken ct = default) =>
        id is { } existente
            ? Enviar<FacturaGuardadaDto>(HttpMethod.Put, $"{Ruta}/{existente}", f, clave, ct)
            : Enviar<FacturaGuardadaDto>(HttpMethod.Post, Ruta, f, clave, ct);

    /// <summary>El XML o el ZIP ya leído: el servidor deja el XML y el PDF como soportes del borrador. Devuelve cuántos dejó; repetirlo no los duplica.</summary>
    public Task<ResultadoDeInventario<int>> AdjuntarOrigenAsync(Guid id, string nombre, byte[] contenido, CancellationToken ct = default) =>
        EnviarArchivoAsync<int>($"{Ruta}/{id}/source-file", nombre, contenido, null, ct);

    public Task<ResultadoDeInventario<EmptyResponse>> DescartarAsync(Guid id, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<EmptyResponse>(HttpMethod.Post, $"{Ruta}/{id}/discard", null, clave, ct);

    public Task<ResultadoDeInventario<FacturaConfirmadaDto>> ConfirmarAsync(Guid id, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<FacturaConfirmadaDto>(HttpMethod.Post, $"{Ruta}/{id}/confirm", null, clave, ct);

    public Task<ResultadoDeInventario<FacturaConfirmadaDto>> AnularAsync(Guid id, string motivo, DateOnly? fecha, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<FacturaConfirmadaDto>(HttpMethod.Post, $"{Ruta}/{id}/void", new { reason = motivo, date = fecha }, clave, ct);

    /// <summary>Anota (o corrige) que un evento RADIAN se emitió por fuera del ERP (D3).</summary>
    public Task<ResultadoDeInventario<EmptyResponse>> RegistrarEventoAsync(Guid id, EventoPorFueraRequest e, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<EmptyResponse>(HttpMethod.Post, $"{Ruta}/{id}/radian-events", e, clave, ct);

    /// <summary>Emite los eventos pendientes por el canal (202: los lleva el procesador).</summary>
    public Task<ResultadoDeInventario<EventosEnviadosDto>> EmitirEventosAsync(Guid id, IReadOnlyList<int> eventos, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<EventosEnviadosDto>(HttpMethod.Post, $"{Ruta}/{id}/radian-events/emit", new { eventCodes = eventos }, clave, ct);

    /// <summary>La cuenta, el centro y el concepto con que se proponen las líneas de un proveedor (D3).</summary>
    public Task<ResultadoDeInventario<EmptyResponse>> GuardarValoresAsync(Guid proveedor, ValoresDelProveedorRequest v, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<EmptyResponse>(HttpMethod.Put, $"{Ruta}/supplier/{proveedor}/defaults", v, clave, ct);

    private Task<ResultadoDeInventario<T>> Enviar<T>(HttpMethod metodo, string url, object? cuerpo, ClaveDeOperacion? clave, CancellationToken ct) =>
        EnvioDeVentas.EnviarAsync<T>(http, auth, metodo, url, cuerpo, clave, ct);

    private async Task<ResultadoDeInventario<T>> EnviarArchivoAsync<T>(string url, string nombre, byte[] contenido, Guid? proveedor, CancellationToken ct)
    {
        if (auth.CurrentAccessToken is null) return ResultadoDeInventario<T>.SinToken();
        try
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Post, url);
            var formulario = new MultipartFormDataContent();
            var bytes = new ByteArrayContent(contenido);
            bytes.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            formulario.Add(bytes, "file", nombre);
            if (proveedor is { } p) formulario.Add(new StringContent(p.ToString()), "supplierPublicId");
            peticion.Content = formulario;
            using var respuesta = await http.SendAsync(peticion, ct);
            return await ResultadoDeInventario<T>.DesdeAsync(respuesta, ct);
        }
        catch (HttpRequestException ex)
        {
            return ResultadoDeInventario<T>.ErrorDeRed(ex.Message);
        }
        catch (System.Text.Json.JsonException ex)
        {
            return ResultadoDeInventario<T>.FormatoInesperado(ex.Message);
        }
    }
}
