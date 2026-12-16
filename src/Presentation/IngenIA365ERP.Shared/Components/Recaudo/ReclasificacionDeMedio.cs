using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Recaudo;

namespace IngenIA365ERP.Shared.Components.Recaudo;

/// <summary>
/// «Reclasificar un medio», en Mi caja: lo esperado pasa de un medio a otro, con la aprobación de otra persona si sale de efectivo (feature 036,
/// etapa 4: salió de la pantalla sin cambiar nada). Es una pieza de <see cref="EstadoDeMiCaja"/>.
/// </summary>
public sealed class ReclasificacionDeMedio(EstadoDeMiCaja caja, SesionesClient cliente, INotificationService notification)
{
    public bool Visible { get; private set; }
    public string Desde { get; set; } = "";
    public string Hacia { get; set; } = "";
    public decimal Valor { get; set; }
    public Guid? Soporte { get; set; }

    /// <summary>La solicitud que espera la aprobación presente, con su huella y lo que se aprueba.</summary>
    public Guid? Aprobacion { get; set; }
    public string? Huella { get; private set; }
    public string? MotivoDeAprobacion { get; private set; }

    /// <summary>Al cargar la caja: desde el primer medio hacia el segundo.</summary>
    public void ElegirMedios(SesionDeCajaDto s)
    {
        Desde = s.Means.FirstOrDefault()?.PaymentMeansPublicId.ToString() ?? "";
        Hacia = s.Means.Skip(1).FirstOrDefault()?.PaymentMeansPublicId.ToString() ?? "";
    }

    /// <summary>Abrir o cerrar la ventana de reclasificar deja la aprobación que estaba pidiendo: cada vez empieza de cero.</summary>
    public void CambiarVisible(bool visible)
    {
        Visible = visible;
        Aprobacion = null;
    }

    public async Task RegistrarAsync(Guid? aprobacion)
    {
        if (caja.Actual is null || !Guid.TryParse(Desde, out var desde) || !Guid.TryParse(Hacia, out var hacia)) return;
        if (string.IsNullOrWhiteSpace(caja.Motivo)) { await notification.WarningAsync("Escriba el motivo."); return; }
        using var g = caja.Guardado.Iniciar();
        var r = await cliente.ReclasificarAsync(caja.Actual.PublicId, new ReclasificacionRequest(desde, hacia, Valor, caja.Motivo.Trim(), Soporte), caja.Clave, aprobacion);
        if (r.ErrorCode == "Approvals.PresenceRequired")
        {
            // Un 428: muestra la aprobación presente; al aprobarla se repite con la misma clave.
            Aprobacion = r.Dato<Guid?>("approvalRequestPublicId");
            Huella = r.Dato<string>("contentSha256");
            MotivoDeAprobacion = $"Reclasificar {Valor:N0}";
            return;
        }
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo reclasificar."); return; }
        caja.RenovarClave();
        Visible = false;
        Aprobacion = null;
        Soporte = null;
        await notification.SuccessAsync("Medio reclasificado.");
        await caja.CargarAsync();
    }

    public Task RepetirConAprobacionAsync(Guid solicitud) => RegistrarAsync(solicitud);
}
