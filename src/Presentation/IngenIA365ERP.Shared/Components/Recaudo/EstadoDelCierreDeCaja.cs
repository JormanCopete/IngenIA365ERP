using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Pagos;
using IngenIA365ERP.Shared.Services.Recaudo;

namespace IngenIA365ERP.Shared.Components.Recaudo;

/// <summary>
/// La lógica del arqueo de una caja de Recaudo: qué se cuenta y contra qué, a dónde va el efectivo y cómo se registra en cada modo (cierre propio,
/// caja olvidada, arqueo sorpresivo y corrección). La pantalla (<c>Pages/Recaudo/CierreDeCaja.razor</c>) sólo dibuja (feature 036, etapa 4:
/// «partir sin cambiar nada»).
/// </summary>
public sealed class EstadoDelCierreDeCaja(
    SesionesClient cliente,
    ConfiguracionDeRecaudoClient configuracion,
    INotificationService notification,
    DescargaDeArchivos descargas)
{
    private const int SinArqueo = 4, PorLote = 2, Efectivo = 1;
    public const string SalidaALaPrincipal = "1", SalidaALaBoveda = "2";

    private Guid _id;
    private string? _modo;
    private ClaveDeOperacion _clave = new();

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardado { get; } = new();
    public SesionDeCajaDto? Sesion { get; private set; }
    public bool Propia { get; private set; }
    public bool Ciego { get; private set; }
    public string? Error { get; private set; }
    public PoliticaDeCaja Politica { get; private set; } = PoliticaDeCaja.PorDefecto;
    public List<MedioAContar> Medios { get; private set; } = [];
    public IReadOnlyList<DenominacionDeConteo> Denominaciones { get; private set; } = [];
    public IReadOnlyList<PersonaDeLaCooperativaDto> Usuarios { get; private set; } = [];
    public IReadOnlyList<FilaDeMovimientoDeCaja> MovimientosDeEfectivo { get; private set; } = [];
    public IReadOnlyList<VentaACreditoDeCaja> Creditos { get; private set; } = [];
    public DestinosDelEfectivoDto? Destinos { get; private set; }
    public CajaCerradaDto? Correccion { get; private set; }

    public string Testigo { get; set; } = "";
    public Guid? Acta { get; set; }
    public string Salida { get; set; } = "";
    public string Custodio { get; set; } = "";
    public string MotivoDeCorreccion { get; set; } = "";

    public ArqueoDto? Resultado { get; private set; }

    /// <summary>A dónde fue el efectivo, para decirlo en el resultado.</summary>
    public string? SalidaHecha { get; private set; }

    public bool EsSorpresivo => string.Equals(_modo, "sorpresivo", StringComparison.OrdinalIgnoreCase);
    public bool EsCorreccion => string.Equals(_modo, "correccion", StringComparison.OrdinalIgnoreCase);
    public bool EsOlvidadaDeOtro => !EsSorpresivo && !Propia && Sesion?.Status == SesionesClient.EstadoOlvidada;
    public string Titulo => EsSorpresivo ? "Arqueo sorpresivo" : EsCorreccion ? "Corregir el arqueo de mi caja" : Propia ? "Arquear y cerrar mi caja"
        : "Cerrar la caja de otra persona";
    public string Volver => EsSorpresivo || !Propia ? "/recaudo/cajas" : "/recaudo/sesiones";

    public bool PuedeConfirmar => (!EsCorreccion || !string.IsNullOrWhiteSpace(MotivoDeCorreccion))
                                   && (!EsOlvidadaDeOtro || !Politica.Estricto || Guid.TryParse(Testigo, out _))
                                   && (!EsSorpresivo || !Politica.Estricto || Acta is not null)
                                   && (Salida != SalidaALaBoveda || Destinos?.Vault is not { RequiresCustodian: true, IsCustodian: false }
                                       || Guid.TryParse(Custodio, out _));

    private string NombreDeLaBoveda => Destinos?.Mode == 1 ? "bóveda" : "caja fuerte";

    /// <summary>2026-12-03: a dónde puede ir el efectivo al cerrar, según la oficina; sólo al cerrar la propia caja.</summary>
    public IEnumerable<(string Valor, string Texto)> OpcionesDeSalida()
    {
        if (EsSorpresivo || EsCorreccion || !Propia) yield break;
        if (Destinos?.MainCashBox is { IsThisSession: false, ClosingSessionPublicId: not null } principal)
            yield return (SalidaALaPrincipal, $"Entregar a la caja principal ({principal.CashBoxCode} · {principal.ClosingCashierName})");
        if (Destinos?.Vault is { Usable: true })
            yield return (SalidaALaBoveda, $"Llevar a la {NombreDeLaBoveda}");
    }

    /// <summary>2026-12-17 (pedido del dueño): por qué no se ofrece la caja principal, para que el efectivo no se quede en la caja sin que el cajero lo note.</summary>
    public string? AvisoSinPrincipal => !EsSorpresivo && !EsCorreccion && Propia
                                        && Destinos?.MainCashBox is { IsThisSession: false, ClosingSessionPublicId: null } principal
        ? $"La caja principal {principal.CashBoxCode} no está abierta: si cierra ahora, el efectivo no se le entrega. Pida que la abran y vuelva a entrar aquí."
        : null;

    public string AyudaDeLaSalida => Salida switch
    {
        SalidaALaPrincipal => "Sale todo el efectivo contado. La caja principal lo recibe contándolo; si no cuadra, la diferencia queda a su cargo o al gasto, según la política de la cooperativa.",
        SalidaALaBoveda => $"Sale todo el efectivo contado y va a la {NombreDeLaBoveda}. Cuéntelo por billetes y monedas.",
        _ => "El efectivo contado queda en la caja.",
    };

    private SalidaDelEfectivoRequest? SalidaPedida() => Salida switch
    {
        SalidaALaPrincipal => new SalidaDelEfectivoRequest(1),
        SalidaALaBoveda => new SalidaDelEfectivoRequest(2, Guid.TryParse(Custodio, out var c) ? c : null),
        _ => null,
    };

    public bool Cerrable(SesionDeCajaDto s) => EsCorreccion ? Correccion?.CanCorrect == true : EsSorpresivo ? s.Status is 1 or 5 : Propia ? s.Status is 1 or 5 : s.Status == SesionesClient.EstadoOlvidada;

    public string MotivoNoCerrable(SesionDeCajaDto s) => EsCorreccion
        ? Correccion?.Blocker ?? (Correccion?.LastRequest?.Status == SolicitudDeReaperturaDto.Pendiente
            ? "Pidió reabrir esta caja: retire la solicitud en «Mi caja» antes de corregir el arqueo."
            : "La cooperativa no permite que el cajero corrija su arqueo: pídale el ajuste al supervisor.")
        : s.Status is 3 or 4
        ? "Esta caja ya está cerrada."
        : "Sólo su cajero la cierra. Si quedó abierta después de la hora de corte, aquí se puede cerrar en cuanto el sistema la marque como olvidada.";

    public async Task CargarAsync(Guid id, string? modo)
    {
        (_id, _modo) = (id, modo);
        using var carga = Carga.Iniciar();
        Resultado = null;
        Politica = await cliente.PoliticaAsync();
        var d = await cliente.DenominacionesAsync();
        Denominaciones = d.IsSuccess && d.Value is not null
            ? d.Value.Where(x => x.IsActive).Select(x => new DenominacionDeConteo(x.CashDenominationPublicId, x.Value, x.Kind != 1)).ToList()
            : [];

        if (EsCorreccion)
        {
            await CargarCorreccionAsync();
            return;
        }

        // La propia sale de «mi sesión»; la de otra persona, por su id (Receipts.Session.View).
        var actual = await cliente.ActualAsync();
        Propia = actual is { IsSuccess: true, Value: not null } && actual.Value.PublicId == _id;
        if (Propia) Sesion = actual.Value;
        else
        {
            var r = await cliente.SesionAsync(_id);
            Sesion = r.IsSuccess ? r.Value : null;
            Error = r.IsSuccess ? null : r.ErrorMessage;
        }
        if (Sesion is not { } s) return;

        // 2026-12-03: a dónde puede ir el efectivo al cerrar (caja principal, caja fuerte). Sin el permiso de mover efectivo, no se ofrece.
        Destinos = null;
        Salida = Custodio = "";
        SalidaHecha = null;
        if (Propia && !EsSorpresivo)
        {
            var destinos = await cliente.DestinosAsync(s.PublicId);
            Destinos = destinos.IsSuccess ? destinos.Value : null;
            // 2026-12-04 (pedido del dueño): si la oficina tiene caja principal abierta, entregarle el efectivo es lo que viene elegido.
            if (OpcionesDeSalida().Any(o => o.Valor == SalidaALaPrincipal)) Salida = SalidaALaPrincipal;
        }

        if (EsSorpresivo || EsOlvidadaDeOtro)
        {
            var u = await configuracion.UsuariosAsync();
            Usuarios = u.IsSuccess && u.Value is not null ? u.Value.Items.Where(x => x.IsActive).ToList() : [];
        }

        // Lo esperado (sin arqueo ciego y con Receipts.Session.ViewExpected) y, con caja única, lo de la caja del punto de venta.
        var e = await cliente.EsperadoAsync(s.PublicId);
        // 2026-12-03: con el cierre ciego sólo del efectivo, el servidor manda los demás medios y no el efectivo (CashHidden).
        Ciego = !e.IsSuccess || e.Value is null || e.Value.AlgunoCiego;
        var visibles = e is { IsSuccess: true, Value: { Hidden: false } v } ? v.Means : [];
        var cu = await cliente.CajaUnicaAsync(s.PublicId);
        IReadOnlyList<CajaUnicaMedioDto> delPunto = cu is { IsSuccess: true, Value: { PosSessionOpen: true } caja } ? caja.Means : [];
        // 2026-12-01 (pedido del dueño): informativo, lo que la caja entregó, recibió o llevó a la caja fuerte y lo vendido a crédito en el punto de venta.
        var mov = await cliente.MovimientosDeEfectivoAsync(s.PublicId);
        MovimientosDeEfectivo = mov.IsSuccess && mov.Value is not null
            ? mov.Value.Select(x => new FilaDeMovimientoDeCaja(x.Number, x.Description, x.Counterpart, x.Amount, x.Reason)).ToList()
            : [];
        Creditos = cu is { IsSuccess: true, Value.Credits: { } creditos }
            ? creditos.Select(c => new VentaACreditoDeCaja(c.Code, c.Expected ?? 0m)).ToList()
            : [];
        Medios = s.Means.Where(m => m.CountMethod != SinArqueo).OrderBy(m => m.DisplayOrder).Select(m =>
        {
            var esperado = visibles.FirstOrDefault(x => x.PaymentMeansPublicId == m.PaymentMeansPublicId);
            var extra = delPunto.FirstOrDefault(x => x.PaymentMeansPublicId == m.PaymentMeansPublicId)?.Expected ?? 0m;
            var forma = m.Class == Efectivo ? FormaDeContar.Efectivo : m.CountMethod == PorLote && Politica.Estricto ? FormaDeContar.Lotes : FormaDeContar.Total;
            decimal? total = esperado is null ? null : esperado.Expected + extra;
            return new MedioAContar
            {
                Id = m.PaymentMeansPublicId,
                Codigo = m.Code,
                Nombre = m.Name,
                Forma = forma,
                Esperado = total,
                // 2026-12-03 (pedido del dueño): tarjetas, transferencias y cheques vienen llenos con lo esperado.
                Contado = MedioAContar.ContadoInicial(forma, total),
                Tolerancia = m.Tolerance,
                DetalleDelEsperado = esperado is null ? null
                    : $"base {LecturaDeValor.MostrarMonto(esperado.Base)} · recibos {LecturaDeValor.MostrarMonto(esperado.Receipts)} · entradas {LecturaDeValor.MostrarMonto(esperado.In)} · salidas {LecturaDeValor.MostrarMonto(esperado.Out)}{(extra != 0m ? $" · punto de venta {LecturaDeValor.MostrarMonto(extra)}" : "")}",
                Datafonos = (m.CardTerminals ?? []).Select(t => new DatafonoDeConteo(t.CardTerminalPublicId, $"{t.Code} · {t.CardAcquirerCode}")).ToList(),
            };
        }).ToList();
    }

    /// <summary>2026-12-04: la corrección abre con lo que el cajero contó en el arqueo que rige; lo esperado es el mismo con que cerró.</summary>
    private async Task CargarCorreccionAsync()
    {
        Destinos = null;
        Salida = Custodio = "";
        SalidaHecha = null;
        MotivoDeCorreccion = "";
        Ciego = false;
        Creditos = [];
        var r = await cliente.ArqueoACorregirAsync(_id);
        if (!r.IsSuccess || r.Value is not { } dato)
        {
            Sesion = null;
            Correccion = null;
            Error = r.ErrorMessage;
            return;
        }
        Propia = true;
        Sesion = dato.Session;
        Correccion = dato.Correction;
        var mov = await cliente.MovimientosDeEfectivoAsync(_id);
        MovimientosDeEfectivo = mov.IsSuccess && mov.Value is not null
            ? mov.Value.Select(x => new FilaDeMovimientoDeCaja(x.Number, x.Description, x.Counterpart, x.Amount, x.Reason)).ToList()
            : [];
        Medios = dato.Session.Means.Where(m => m.CountMethod != SinArqueo).OrderBy(m => m.DisplayOrder).Select(m =>
        {
            var previo = dato.Means.FirstOrDefault(x => x.PaymentMeansPublicId == m.PaymentMeansPublicId);
            var forma = m.Class == Efectivo ? FormaDeContar.Efectivo
                : previo is { TerminalBatches.Count: > 0 } || (m.CountMethod == PorLote && Politica.Estricto) ? FormaDeContar.Lotes : FormaDeContar.Total;
            var medio = new MedioAContar
            {
                Id = m.PaymentMeansPublicId,
                Codigo = m.Code,
                Nombre = m.Name,
                Forma = forma,
                Esperado = previo?.Expected,
                Contado = previo?.Counted ?? 0m,
                Tolerancia = m.Tolerance,
                DetalleDelEsperado = previo is null ? null
                    : $"antes contó {LecturaDeValor.MostrarMonto(previo.Counted)} · diferencia {LecturaDeValor.MostrarMonto(previo.Difference)}",
                Datafonos = (m.CardTerminals ?? []).Select(t => new DatafonoDeConteo(t.CardTerminalPublicId, $"{t.Code} · {t.CardAcquirerCode}")).ToList(),
                Motivo = previo?.Reason,
            };
            if (previo is not null)
            {
                foreach (var b in previo.Denominations) medio.Billetes[b.DenominationPublicId] = b.Quantity;
                medio.PorBilletes = previo.Denominations.Count > 0;
                foreach (var l in previo.TerminalBatches) medio.Lotes.Add(new LoteDigitado { Datafono = l.CardTerminalPublicId, Numero = l.BatchNumber, Valor = l.Amount });
            }
            return medio;
        }).ToList();
    }

    private IReadOnlyList<ConteoDeMedioRequest> Conteos() => Medios.Select(m =>
    {
        var motivo = string.IsNullOrWhiteSpace(m.Motivo) ? null : m.Motivo.Trim();
        if (m.Forma == FormaDeContar.Efectivo && FormasDeConteo.PorBilletes(Politica.FormaDelEfectivo, m.PorBilletes))
            return new ConteoDeMedioRequest(m.Id, Denominations: m.Billetes.Where(b => b.Value > 0).Select(b => new DenominacionContadaRequest(b.Key, b.Value)).ToList(),
                Reason: motivo);
        if (m.Forma == FormaDeContar.Lotes && m.Lotes.Where(l => l.Datafono is not null && !string.IsNullOrWhiteSpace(l.Numero)).ToList() is { Count: > 0 } lotes)
            return new ConteoDeMedioRequest(m.Id, TerminalBatches: lotes.Select(l => new LoteContadoRequest(l.Datafono!.Value, l.Numero.Trim(), l.Valor)).ToList(),
                Reason: motivo);
        return new ConteoDeMedioRequest(m.Id, Total: m.Contado, Reason: motivo);
    }).ToList();

    public async Task ConfirmarAsync()
    {
        if (Sesion is not { } s) return;
        using var g = Guardado.Iniciar();
        Guid? testigo = Guid.TryParse(Testigo, out var t) ? t : null;
        var r = EsSorpresivo
            ? await cliente.ArqueoSorpresivoAsync(new SorpresivoRequest(s.PublicId, Acta, Conteos(), testigo), _clave)
            : EsCorreccion
                ? await cliente.CorregirArqueoAsync(s.PublicId, new CorregirArqueoRequest(Conteos(), MotivoDeCorreccion.Trim()), _clave)
            : EsOlvidadaDeOtro
                ? await cliente.CerrarOlvidadaAsync(s.PublicId, new CerrarOlvidadaRequest(testigo, Conteos()), _clave)
                : await cliente.ContarAsync(s.PublicId, new ConteoRequest(Conteos(), SalidaPedida()), _clave);
        if (r.ErrorCode == "Receipts.Count.ReasonRequired")
        {
            await notification.WarningAsync(r.ErrorMessage ?? "Hay diferencia: escriba el motivo.");
            return;
        }
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo registrar lo contado."); return; }
        // 036 (hallazgo de la etapa 1): el encabezado toma el estado en que quedó la caja; antes seguía diciendo «Abierta» después de cerrarla.
        (_clave, Resultado, Sesion) = (new ClaveDeOperacion(), r.Value, r.Value?.SessionStatus is { } estado ? s with { Status = estado } : s);
        SalidaHecha = EsSorpresivo ? null : EsCorreccion
            ? Correccion?.PendingDeliveryToMainBox is not null
                ? "La entrega anterior a la caja principal se devolvió y quedó por recibir otra con lo contado ahora."
                : null
            : Salida switch
        {
            SalidaALaPrincipal => $"El efectivo quedó por recibir en la caja principal ({Destinos?.MainCashBox?.CashBoxCode}): la cajera principal lo cuenta al recibirlo.",
            SalidaALaBoveda => $"El efectivo quedó en la {NombreDeLaBoveda}.",
            _ => null,
        };
        await notification.SuccessAsync(EsSorpresivo ? "Arqueo sorpresivo registrado." : EsCorreccion ? "Arqueo corregido." : "Caja cerrada.");
    }

    public IReadOnlyList<LineaDelResultado> Lineas(ArqueoDto a) => a.Lines.Select(l => new LineaDelResultado(
        Medios.FirstOrDefault(m => m.Id == l.PaymentMeansPublicId)?.Nombre ?? l.MeansCode, l.Expected, l.Counted, l.Difference,
        l.Difference == 0m ? "Cuadra" : l.PendingApproval ? "Por aprobar" : SesionesClient.Tratamiento(l.Treatment))).ToList();

    public async Task DescargarAsync()
    {
        var r = await cliente.InformeDeCierreAsync(_id);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo descargar el informe."); return; }
        await descargas.GuardarAsync(r.Value!.Nombre, r.Value.TipoContenido, r.Value.Contenido);
    }
}
