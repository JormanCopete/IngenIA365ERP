using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Adjuntos;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Components.Ventas;

/// <summary>Lo que la factura le pregunta a su resultado: imprimir con Ctrl+P y Ctrl+Alt+T. Lo cumplen la versión de hoy y la del kit.</summary>
public interface IResultadoDeFactura
{
    bool CartaDisponible { get; }
    bool TirillaDisponible { get; }
    string PorQueNoTirilla { get; }
    Task ImprimirTirillaAsync();
    Task ImprimirCartaAsync();
}

/// <summary>En qué va la carta de la factura: lista, esperando a la DIAN, o la espera se cumplió sin respuesta.</summary>
public enum EstadoDeLaCarta { Lista, Esperando, SinValidar }

/// <summary>
/// La lógica de la factura de oficina ya confirmada: esperar a la DIAN e imprimir la tirilla y la carta. Feature 036 (T446): la usan la versión de hoy
/// (<c>ResultadoDeFactura</c>) y la del kit (<c>FacturaHecha</c>), que sólo dibujan.
/// </summary>
/// <param name="documento">La factura confirmada (su <c>PublicId</c>).</param>
/// <param name="numero">El número con que se muestra.</param>
public sealed class EstadoDelResultadoDeFactura(Guid documento, string numero, VentasClient ventas, INotificationService notification, DescargaDeArchivos descargas,
    IImpresionDeDocumentos impresion, AdjuntosClient adjuntos, Func<Func<Task>, Task> invocar, System.Action redibujar) : IResultadoDeFactura, IDisposable
{
    private static readonly TimeSpan EsperaDeLaCarta = TimeSpan.FromSeconds(60), IntervaloDeLaCarta = TimeSpan.FromSeconds(1.5);
    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeLaCarta Carta { get; private set; } = EstadoDeLaCarta.Lista;

    /// <summary>La DIAN la validó mientras esta pantalla esperaba.</summary>
    public bool CartaRecienLista { get; private set; }

    /// <summary>La tirilla salió sin CUFE.</summary>
    public bool TirillaPendiente { get; private set; }

    private CancellationTokenSource? _esperaDeLaCarta;
    private ClaveDeOperacion _claveEntrega = new();

    /// <summary>Los segundos que el servidor puede esperar la validación antes de dar la tirilla; nulo si no se está imprimiendo.</summary>
    public int? EsperaDeTirilla { get; private set; }

    public string? RechazoDian { get; private set; }

    private int _formatoDeTirilla = 80;

    /// <summary>¿Se puede imprimir la carta? (Ctrl+P de la pantalla lo pregunta.)</summary>
    public bool CartaDisponible => Carta == EstadoDeLaCarta.Lista && !Carga.Activa;

    /// <summary>¿Se puede imprimir la tirilla? (Ctrl+Alt+T de la pantalla lo pregunta.)</summary>
    public bool TirillaDisponible => EsperaDeTirilla is null && !Carga.Activa && (!TirillaPendiente || Carta == EstadoDeLaCarta.Lista);

    /// <summary>Por qué no se puede imprimir la tirilla ahora.</summary>
    public string PorQueNoTirilla => EsperaDeTirilla is not null ? "Está esperando la validación de la DIAN."
        : "La tirilla pendiente ya salió: espere a que la DIAN valide para imprimirla con CUFE.";

    public async Task IniciarAsync(bool esperarValidacion, SesionDeCajaDto? sesion)
    {
        if (esperarValidacion) EsperarLaValidacion();
        if (sesion is not { } s) return;
        var cajas = await ventas.ListarCajasAsync(s.PointOfSale.PointOfSalePublicId);
        if (cajas.IsSuccess && cajas.Value?.FirstOrDefault(c => c.CashRegisterPublicId == s.CashRegister.PublicId) is { } caja)
            _formatoDeTirilla = caja.PrintFormat is 58 ? 58 : 80;
    }

    /// <summary>Consulta el documento hasta que se pueda entregar (o venza la espera). Sin documento electrónico, la carta queda lista de una.</summary>
    public void EsperarLaValidacion()
    {
        _esperaDeLaCarta?.Cancel();
        var cts = _esperaDeLaCarta = new CancellationTokenSource();
        Carta = EstadoDeLaCarta.Esperando;
        CartaRecienLista = false;
        _ = invocar(async () =>
        {
            var hasta = DateTime.UtcNow + EsperaDeLaCarta;
            var primera = true;
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    var r = await ventas.ObtenerDocumentoDeFondoAsync(documento, cts.Token);
                    if (r.IsSuccess && r.Value is { } doc && (doc.Electronico is not { } electronico || electronico.Deliverable))
                    {
                        Carta = EstadoDeLaCarta.Lista;
                        CartaRecienLista = !primera && doc.Electronico is not null;
                        break;
                    }
                    primera = false;
                    if (DateTime.UtcNow >= hasta) { Carta = EstadoDeLaCarta.SinValidar; break; }
                    redibujar();
                    await Task.Delay(IntervaloDeLaCarta, cts.Token);
                }
            }
            catch (OperationCanceledException) { return; }
            finally
            {
                if (ReferenceEquals(_esperaDeLaCarta, cts)) _esperaDeLaCarta = null;
                cts.Dispose();
            }
            redibujar();
        });
    }

    /// <summary>La tirilla, esperando la validación en el servidor como el cobro del POS.</summary>
    public async Task ImprimirTirillaAsync()
    {
        if (!TirillaDisponible) return;
        RechazoDian = null;
        var espera = await ventas.EsperaDeValidacionAsync(documento);
        EsperaDeTirilla = espera is { IsSuccess: true, Value: { InProgress: true } v } ? v.Seconds : 0;
        redibujar();
        try
        {
            var r = await ventas.EntregarAsync(documento, new EntregaRequest(TextosDeVentas.NombreDeFormato(_formatoDeTirilla), WaitForValidation: true),
                _claveEntrega);
            if (!r.IsSuccess || r.Value is null)
            {
                // 4 = Rejected: los motivos están en el documento.
                if (r.ErrorCode == "ElectronicInvoicing.Document.NotDeliverable"
                    && await ventas.ObtenerDocumentoAsync(documento) is { IsSuccess: true, Value.Electronico: { Status: 4 } rechazada })
                    RechazoDian = rechazada.Messages is { Count: > 0 } m ? string.Join(" ", m.Select(x => x.Translation ?? x.Text)) : "sin motivos guardados.";
                else
                    await notification.ErrorAsync(r.ErrorCode == "Inventory.Document.AlreadyDelivered"
                        ? "Ya se entregó en tirilla: reimprímala desde el documento."
                        : r.ErrorMessage ?? "No se pudo imprimir la tirilla.");
                return;
            }
            _claveEntrega = new ClaveDeOperacion();
            if (r.Value.Ticket is { } tirilla) await impresion.ImprimirAsync(HtmlDeTirilla.Documento(tirilla), numero);
            var antes = TirillaPendiente;
            TirillaPendiente = r.Value.PendingValidation;
            if (TirillaPendiente && (!antes || Carta != EstadoDeLaCarta.Esperando)) EsperarLaValidacion();
        }
        finally
        {
            EsperaDeTirilla = null;
            redibujar();
        }
    }

    /// <summary>La carta: sólo validada (o no electrónica).</summary>
    public async Task ImprimirCartaAsync()
    {
        if (!CartaDisponible) { await notification.InfoAsync("La carta sale cuando la DIAN valide la factura: la pantalla lo avisa."); return; }
        using var carga = Carga.Iniciar();
        var r = await ventas.EntregarAsync(documento, new EntregaRequest(TextosDeVentas.NombreDeFormato(216)), _claveEntrega);
        _claveEntrega = new ClaveDeOperacion();
        if (!r.IsSuccess || r.Value is null)
        {
            await notification.ErrorAsync(r.ErrorCode == "Inventory.Document.AlreadyDelivered"
                ? "Ya se entregó en carta: reimprímala desde el documento."
                : r.ErrorCode == "ElectronicInvoicing.Document.RepresentationPending"
                    ? "La DIAN ya la validó y la representación gráfica se está guardando: intente de nuevo en unos segundos."
                    : r.ErrorMessage ?? "No se pudo imprimir (la factura electrónica se entrega cuando la DIAN la valida).");
            return;
        }
        if (r.Value.Archivo is { } archivo) await descargas.GuardarAsync(archivo.Nombre, archivo.TipoContenido, archivo.Contenido);
        if (r.Value.Link is { Url: { } url }) await adjuntos.DescargarAsync(url, $"{numero}.pdf");
        if (r.Value.Ticket is { } tirilla) await impresion.ImprimirAsync(HtmlDeTirilla.Documento(tirilla), numero);
    }

    public void Dispose() => _esperaDeLaCarta?.Cancel();
}
