using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Adjuntos;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Http;

namespace IngenIA365ERP.Shared.Components.Cartera;

/// <summary>
/// La lógica del expediente de una solicitud de crédito: lo que falta para avanzar, los documentos, radicar, decidir con la huella del enrutamiento que se
/// vio, consultar la central y anular o desistir. La pantalla (<c>Pages/Cartera/SolicitudDetalle.razor</c>) sólo dibuja (feature 036, etapa 4: «partir sin
/// cambiar nada»).
/// </summary>
public sealed class EstadoDelExpedienteDeSolicitud(OriginacionClient originacion, AdjuntosClient adjuntos, INotificationService notification)
{
    private ClaveDeOperacion _clave = new();
    private Guid _id;

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Accion { get; } = new();
    public SolicitudDto? Solicitud { get; private set; }
    public EnrutamientoDeSolicitudDto? Ruta { get; private set; }
    public RequisitosParaDesembolsarDto? Requisitos { get; private set; }

    /// <summary>Los documentos subidos que todavía no están en un requisito, y el requisito que se eligió para cada uno.</summary>
    public List<AdjuntoDto> SinAsociar { get; private set; } = [];
    public Dictionary<Guid, string?> RequisitoDe { get; } = [];
    public string? Error { get; private set; }

    /// <summary>Feature 039: de quién falta la autorización cuando por eso no se pudo radicar.</summary>
    public Guid? SinAutorizacion { get; private set; }

    /// <summary>La autorización que faltaba quedó registrada: se quita el error y se vuelve a radicar.</summary>
    public void AutorizacionRegistrada()
    {
        SinAutorizacion = null;
        Error = null;
    }
    public string? ErrorDelDialogo { get; private set; }
    public string? Motivo { get; set; }
    public string? Central { get; set; } = "DATACREDITO";
    public string ClaseDeCancelacion { get; set; } = "Withdrawal";
    public bool MostrarDecision { get; set; }
    public bool MostrarCancelar { get; set; }
    public DecisionDeCredito.PedidoDeDecision Pedido { get; set; } = new();

    /// <summary>Abre la solicitud de la ruta.</summary>
    public Task AbrirAsync(Guid solicitud)
    {
        _id = solicitud;
        return CargarAsync();
    }

    private async Task CargarAsync()
    {
        using var carga = Carga.Iniciar();
        Error = null;
        var r = await originacion.SolicitudAsync(_id);
        if (!r.IsSuccess) { Solicitud = null; Error = r.ErrorMessage ?? "La solicitud no existe."; return; }
        Solicitud = r.Value;
        Ruta = Solicitud is { Status: >= 2 } ? (await originacion.EnrutamientoAsync(_id)).Value : null;
        await CargarRequisitosAsync();
        await CargarAdjuntosAsync();
    }

    /// <summary>2026-12-02: lo que la línea exige para desembolsar y lo que falta, mientras la solicitud no se haya desembolsado ni cerrado.</summary>
    public async Task CargarRequisitosAsync()
    {
        Requisitos = Solicitud is { Status: >= 1 and <= 5 } ? (await originacion.RequisitosParaDesembolsarAsync(_id)).Value : null;
    }

    /// <summary>Lo que falta para avanzar la solicitud en su estado, dicho para quien la tiene abierta.</summary>
    public List<string> QueSigue(SolicitudDto s)
    {
        var lista = new List<string>();
        switch (s.Status)
        {
            case 1 or 4:
                var faltan = s.Requirements.Where(r => r.Mandatory && !s.Documents.Any(d => d.RequirementCode == r.Code && d.RejectionReason is null))
                    .Select(r => r.Name).ToList();
                if (s.Status == 4) lista.Add(s.EditableGroups.Count > 0
                    ? $"La solicitud fue devuelta: corrija lo indicado en la decisión ({string.Join(", ", s.EditableGroups.Select(TextosDeOriginacion.GrupoEditable))}) con «Corregir datos» y vuelva a radicarla."
                    : "La solicitud fue devuelta: corrija lo indicado en la decisión y vuelva a radicarla.");
                lista.Add(faltan.Count > 0
                    ? $"Adjunte los documentos obligatorios que faltan: {string.Join(", ", faltan)}."
                    : "Los documentos obligatorios están completos.");
                lista.Add("Verifique que el solicitante y los codeudores tengan registrada su autorización de tratamiento de datos (Autorizaciones del titular).");
                lista.Add("Pulse «Radicar»: se corren las validaciones y la solicitud pasa a decisión.");
                break;
            case 3:
                if (s.EditableGroups.Any(g => g is not ("Documentos" or "Garantias")))
                    lista.Add("Si hay que cambiar algo, quien tenga el permiso lo corrige con «Editar radicada», sin devolverla y con motivo: se vuelven a correr las validaciones y el enrutamiento.");
                lista.Add(Ruta is { } r
                    ? r.CanDecide
                        ? $"Revise validaciones, puntaje y garantías, y pulse «Decidir…» (nivel {r.EffectiveLevelName})."
                        : r.EffectiveLevelKind == 2
                            ? $"La decide {r.EffectiveLevelName} en sesión: llévela a un acta."
                            : $"La decide alguien con la atribución del nivel {r.EffectiveLevelName}."
                    : "Está pendiente de decisión.");
                break;
            case 5:
                var plazo = s.Approval?.ExpiresAt is { } v ? $" antes del {v:dd/MM/yyyy}" : "";
                if (s.Approval is { Expired: true })
                    lista.Add("La aprobación venció: hay que decidirla de nuevo antes de desembolsar.");
                else if (Requisitos is { Ready: false } req)
                {
                    // 2026-12-02: lo que falta, uno por uno, con las mismas reglas que el desembolso.
                    lista.AddRange(req.Pending.Select(p => $"Falta para desembolsar: {p.Reason}."));
                    lista.AddRange(req.Shortfalls.Select(f => $"Falta para desembolsar: {f}"));
                    lista.Add($"Resuelto eso, desembolse{plazo}.");
                }
                else
                    lista.Add(Requisitos is { Required.Count: > 0 }
                        ? $"Las garantías y el pagaré que exige la línea están completos: desembolse{plazo}."
                        : $"Desembolse{plazo}.");
                break;
        }
        // 2026-12-02 (pedido del dueño): desde el borrador se sabe qué exige la línea para desembolsar, no al final.
        if (s.Status is >= 1 and <= 4 && Requisitos is { Required.Count: > 0 } exige)
            lista.Add($"Para desembolsar, la línea exige: {string.Join("; ", exige.Required)}.");
        return lista;
    }

    public static string? Terminada(SolicitudDto s) => s.Status switch
    {
        6 => "La solicitud fue negada.",
        7 => "La solicitud ya fue desembolsada: el crédito está en Créditos.",
        8 => "El cupo fue otorgado.",
        9 => "La solicitud fue anulada o desistida.",
        _ => null,
    };

    public async Task CargarAdjuntosAsync()
    {
        if (Solicitud is not { Status: 1 or 4 } s) { SinAsociar = []; return; }
        var r = await adjuntos.ListarAsync(OriginacionClient.DuenoDeDocumentos, s.PublicId);
        var asociados = s.Documents.Select(d => d.AttachmentPublicId).ToHashSet();
        SinAsociar = (r.Value ?? []).Where(a => !asociados.Contains(a.PublicId) && a.Disponible).ToList();
    }

    public async Task AsociarAsync(AdjuntoDto adjunto)
    {
        using var carga = Accion.Iniciar();
        var r = await originacion.AdjuntarDocumentoAsync(_id, new DocumentoDeSolicitudRequest(RequisitoDe.GetValueOrDefault(adjunto.PublicId), adjunto.PublicId),
            new ClaveDeOperacion());
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo asociar el documento."); return; }
        await CargarAsync();
    }

    public async Task RadicarAsync()
    {
        if (Solicitud is not { } s) return;
        using var carga = Accion.Iniciar();
        var r = await originacion.RadicarAsync(_id, s.RowVersion, new ClaveDeOperacion());
        SinAutorizacion = Personas.AutorizacionFaltante.De(r);
        if (!r.IsSuccess)
        {
            var faltan = r.Dato<List<System.Text.Json.JsonElement>>("missing");
            Error = (r.ErrorMessage ?? "No se pudo radicar.") + (faltan is { Count: > 0 }
                ? " Faltan: " + string.Join(", ", faltan.Select(f => f.TryGetProperty("name", out var n) ? n.GetString() : "")) + "."
                : "");
            return;
        }
        await notification.SuccessAsync($"Solicitud radicada con el número {r.Value?.Number}.");
        await CargarAsync();
    }

    public void AbrirCancelacion()
    {
        MostrarCancelar = true;
        _clave = new();
        Motivo = null;
    }

    public void AbrirDecision()
    {
        Pedido = new DecisionDeCredito.PedidoDeDecision();
        ErrorDelDialogo = null;
        _clave = new ClaveDeOperacion();
        MostrarDecision = true;
    }

    public async Task DecidirAsync()
    {
        using var carga = Accion.Iniciar();
        ErrorDelDialogo = null;
        var r = await originacion.DecidirSolicitudAsync(_id, Pedido.ComoRequest(Ruta?.ContentSha256), _clave);
        if (!r.IsSuccess)
        {
            ErrorDelDialogo = r.ErrorMessage ?? "No se pudo registrar la decisión.";
            await CargarAsync();
            return;
        }
        MostrarDecision = false;
        await notification.SuccessAsync("Decisión registrada.");
        await CargarAsync();
    }

    public async Task ConsultarCentralAsync()
    {
        if (Solicitud is not { } s || string.IsNullOrWhiteSpace(Central)) return;
        using var carga = Accion.Iniciar();
        var r = await originacion.ConsultarCentralAsync(new ConsultaACentralRequest(s.Applicant.PersonPublicId, Central.Trim(), "CreditApplication", s.PublicId),
            new ClaveDeOperacion());
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo consultar la central."); return; }
        await notification.SuccessAsync($"Consulta registrada: {TextosDeOriginacion.EstadoDeConsulta(r.Value!.Status)}{(r.Value.Simulated ? " (canal simulado)" : "")}.");
    }

    public async Task CancelarAsync()
    {
        if (string.IsNullOrWhiteSpace(Motivo)) return;
        using var carga = Accion.Iniciar();
        ErrorDelDialogo = null;
        var r = await originacion.CancelarAsync(_id, new CancelarSolicitudRequest(ClaseDeCancelacion, Motivo.Trim()), _clave);
        if (!r.IsSuccess) { ErrorDelDialogo = r.ErrorMessage ?? "No se pudo registrar."; return; }
        MostrarCancelar = false;
        await CargarAsync();
    }
}
