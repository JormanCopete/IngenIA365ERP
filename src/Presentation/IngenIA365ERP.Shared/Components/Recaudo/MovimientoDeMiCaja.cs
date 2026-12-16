using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Recaudo;

namespace IngenIA365ERP.Shared.Components.Recaudo;

/// <summary>
/// «Movimiento de efectivo» de Mi caja: a dónde va o de dónde viene el efectivo, cuánto y por qué (feature 036, etapa 4: salió de la pantalla
/// sin cambiar nada). Es una pieza de <see cref="EstadoDeMiCaja"/>.
/// </summary>
public sealed class MovimientoDeMiCaja(
    EstadoDeMiCaja caja,
    SesionesClient cliente,
    ConfiguracionDeRecaudoClient configuracion,
    INotificationService notification)
{
    public const string OpcionPrincipal = "principal", OpcionLlevar = "llevar", OpcionSacar = "sacar", OpcionOtraCaja = "otra";

    public bool Visible { get; set; }
    public string Opcion { get; set; } = OpcionOtraCaja;
    public string Contraparte { get; set; } = "";
    public string SegundoCustodio { get; set; } = "";
    public string? Sello { get; set; }
    public DestinosDelEfectivoDto? Destinos { get; private set; }
    public IReadOnlyList<SesionDeCajaDto> OtrasAbiertas { get; private set; } = [];
    public IReadOnlyList<PersonaDeLaCooperativaDto> Usuarios { get; private set; } = [];

    // 2026-12-03 (pedido del dueño): la entrega también con un solo valor (Caja.FormaDeConteoDelEfectivo).
    public Dictionary<Guid, int> Billetes { get; } = [];
    public bool PorBilletes { get; set; }
    public decimal? Valor { get; set; }

    public bool EsEntregaACaja => Opcion is OpcionPrincipal or OpcionOtraCaja;

    private bool SeCuentaPorBilletes => !EsEntregaACaja || FormasDeConteo.PorBilletes(caja.Politica.FormaDelEfectivo, PorBilletes);

    public string NombreDeLaBoveda => Destinos?.Mode == 1 ? "bóveda" : "caja fuerte";

    /// <summary>2026-12-01: sólo lo que la oficina de la caja tiene configurado, en el orden en que se usa.</summary>
    public IEnumerable<(string Valor, string Texto)> Opciones()
    {
        if (Destinos?.MainCashBox is { IsThisSession: false, SessionPublicId: not null } principal)
            yield return (OpcionPrincipal, $"Entregar a la caja principal ({principal.CashBoxCode} · {principal.CashierName})");
        if (Destinos?.Vault is { Usable: true })
        {
            yield return (OpcionLlevar, $"Llevar a la {NombreDeLaBoveda}");
            yield return (OpcionSacar, $"Sacar de la {NombreDeLaBoveda}");
        }
        yield return (OpcionOtraCaja, "Pasar a otra caja");
    }

    public async Task AbrirAsync()
    {
        Billetes.Clear();
        Valor = null;
        caja.Motivo = null;
        Contraparte = "";
        SegundoCustodio = "";
        Sello = null;
        Destinos = null;
        Visible = true;
        if (caja.Actual is not null)
        {
            var destinos = await cliente.DestinosAsync(caja.Actual.PublicId);
            Destinos = destinos.IsSuccess ? destinos.Value : null;
        }
        Opcion = Opciones().First().Valor;
        // Las otras cajas abiertas hoy (para pasar efectivo) y, con el arqueo estricto, quién puede ser segundo custodio.
        var abiertas = await cliente.SesionesAsync(estado: 1);
        OtrasAbiertas = abiertas.IsSuccess && abiertas.Value is not null ? abiertas.Value.Where(x => x.PublicId != caja.Actual?.PublicId).ToList() : [];
        if (caja.Politica.Estricto && Usuarios.Count == 0)
        {
            var u = await configuracion.UsuariosAsync();
            if (u.IsSuccess && u.Value is not null) Usuarios = u.Value.Items.Where(x => x.IsActive).ToList();
        }
    }

    public async Task RegistrarAsync()
    {
        if (caja.Actual is null) return;
        if (string.IsNullOrWhiteSpace(caja.Motivo)) { await notification.WarningAsync("Escriba el motivo."); return; }
        using var g = caja.Guardado.Iniciar();
        var (clase, contraparte) = Opcion switch
        {
            OpcionPrincipal => (4, Destinos?.MainCashBox?.SessionPublicId),
            OpcionLlevar => (3, (Guid?)null),
            OpcionSacar => (2, (Guid?)null),
            _ => (4, Guid.TryParse(Contraparte, out var c) ? c : (Guid?)null),
        };
        if (clase == 4 && contraparte is null) { await notification.WarningAsync("Elija la caja que recibe."); return; }
        var porBilletes = SeCuentaPorBilletes;
        if (!porBilletes && Valor is not > 0m) { await notification.WarningAsync("Escriba el valor que entrega."); return; }
        var r = await cliente.MoverAsync(caja.Actual.PublicId, new MovimientoRequest(clase, porBilletes ? EstadoDeMiCaja.Contados(Billetes) : [],
            caja.Motivo.Trim(), contraparte, clase != 4 && Guid.TryParse(SegundoCustodio, out var s) ? s : null, clase != 4 ? Sello : null,
            porBilletes ? null : Valor), caja.Clave);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo registrar el movimiento."); return; }
        caja.RenovarClave();
        Visible = false;
        await notification.SuccessAsync(r.Value!.Kind == 11
            ? $"Entrega {r.Value.Number} registrada: queda por recibir hasta que la otra caja la cuente y la confirme."
            : $"Movimiento {r.Value.Number} registrado.");
        // 2026-12-03 (pedido del dueño): el comprobante del movimiento, para firmar quien entrega y quien recibe.
        await caja.ImprimirMovimientoAsync(r.Value.PublicId, r.Value.Number);
        await caja.CargarAsync();
    }
}
