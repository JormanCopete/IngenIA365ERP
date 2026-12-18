using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Ventas;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Pos;

/// <summary>
/// La espera de una aprobación en la caja: consulta cada 2 s y deja decidir al aprobador presente. Es la lógica de <see cref="AprobacionEnCaja"/> sin cambiarla, para que la versión con el kit la comparta (feature 036, T451).
/// </summary>
public abstract class AprobacionEnCajaBase : ComponentBase, IAsyncDisposable
{
    [Inject] protected VentasClient Ventas { get; set; } = default!;
    [Inject] protected InventarioClient Inventario { get; set; } = default!;
    [Inject] protected WebAuthnInterop Passkeys { get; set; } = default!;
    [Inject] protected INotificationService Notification { get; set; } = default!;

    /// <summary>La venta (o el documento de venta del POS) que espera.</summary>
    [Parameter, EditorRequired] public Guid VentaId { get; set; }

    /// <summary>Las solicitudes que espera; con la venta ya en aprobación por la política o el crédito, la de <see cref="SolicitudDelDocumento"/>.</summary>
    [Parameter] public IReadOnlyList<AprobacionPendienteDelPosDto> Pendientes { get; set; } = [];

    /// <summary>La solicitud del documento (el cobro quedó en aprobación): se espera a que la venta deje de estar en aprobación.</summary>
    [Parameter] public Guid? SolicitudDelDocumento { get; set; }

    /// <summary>La venta cambió: ya no espera (confirmada, devuelta a borrador o con todos sus descuentos decididos).</summary>
    [Parameter] public EventCallback<VentaDelPosDto> Resuelta { get; set; }

    protected readonly EstadoDeCarga _decidiendo = new();
    protected readonly ClaveDeOperacion _claveDesafio = new(), _claveDecision = new();
    protected CancellationTokenSource? _parar;
    protected bool _enPersona;
    protected Guid? _solicitud;
    protected string? _correo, _totp, _motivo;
    protected DesafioDePresenciaDto? _desafio;

    protected override void OnParametersSet()
    {
        _solicitud ??= SolicitudDelDocumento ?? Pendientes.FirstOrDefault()?.ApprovalRequestPublicId;
        if (_parar is null)
        {
            _parar = new CancellationTokenSource();
            _ = ConsultarCadaDosSegundosAsync(_parar.Token);
        }
    }

    protected async Task ConsultarCadaDosSegundosAsync(CancellationToken ct)
    {
        using var reloj = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            while (await reloj.WaitForNextTickAsync(ct))
            {
                var r = await Ventas.ObtenerVentaAsync(VentaId, ct);
                if (!r.IsSuccess || r.Value is not { } venta) continue;
                var sigueEsperando = venta.Status == 1 || venta.PendingApprovals.Any(p => p.Status == "Pending");
                if (sigueEsperando) continue;
                await InvokeAsync(() => Resuelta.InvokeAsync(venta));
                return;
            }
        }
        catch (OperationCanceledException)
        {
            // La pantalla se cerró o la aprobación se resolvió: dejar de consultar es lo esperado.
            return;
        }
    }

    protected async Task PedirDesafioAsync()
    {
        if (_solicitud is not { } solicitud || string.IsNullOrWhiteSpace(_correo)) return;
        using var d = _decidiendo.Iniciar();
        var r = await Ventas.DesafioDePresenciaAsync(solicitud, _correo.Trim(), _claveDesafio);
        if (!r.IsSuccess || r.Value is null) { await Notification.ErrorAsync(r.ErrorMessage ?? "No se pudo preparar la aprobación en persona."); return; }
        _desafio = r.Value;
    }

    protected async Task DecidirAsync(string decision, bool conPasskey)
    {
        if (_solicitud is not { } solicitud || _desafio is null) return;
        using var d = _decidiendo.Iniciar();
        string? asercion = null;
        if (conPasskey)
        {
            var firma = await Passkeys.FirmarAsync(_desafio.PublicKeyOptions!);
            if (!firma.Ok)
            {
                if (firma.Motivo != MotivosWebAuthn.Cancelado) await Notification.ErrorAsync(firma.Mensaje ?? "No se pudo usar la llave del aprobador.");
                return;
            }
            asercion = firma.RespuestaJson;
        }
        var detalle = await Inventario.AprobacionAsync(solicitud);
        var huella = detalle.IsSuccess ? detalle.Value?.ContentSha256 : null;
        var r = await Ventas.DecidirEnPersonaAsync(solicitud, new DecisionEnPersonaRequest(decision, string.IsNullOrWhiteSpace(_motivo) ? null : _motivo.Trim(),
            conPasskey ? "InPersonPasskey" : "InPersonTotp", new PresenciaRequest(_desafio.ChallengePublicId, asercion, conPasskey ? null : _totp?.Trim()), huella),
            _claveDecision);
        if (!r.IsSuccess)
        {
            await Notification.ErrorAsync(r.ErrorMessage ?? "No se pudo registrar la decisión.");
            if (r.ErrorCode is "Approvals.Presence.Expired" or "Approvals.Presence.TotpReused") _desafio = null;
            return;
        }
        await Notification.SuccessAsync(decision == "Approve" ? "Aprobado por el aprobador presente." : "Rechazado por el aprobador presente.");
        Cancelar();
    }

    protected void Cancelar()
    {
        _enPersona = false;
        _desafio = null;
        _totp = null;
        _motivo = null;
    }

    public ValueTask DisposeAsync()
    {
        _parar?.Cancel();
        _parar?.Dispose();
        return ValueTask.CompletedTask;
    }
}
