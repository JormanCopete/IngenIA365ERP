using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Models.Contabilidad;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Recaudo;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// 2026-12-10 (pedido del dueño, egresos de caja simples): el comprobante que legaliza un egreso de caja, ya armado en su primera línea —el crédito a la cuenta
/// en tránsito con el tercero, el documento cruce y lo que falta— y una segunda línea con el mismo tercero para el gasto real. El contador completa el gasto, el
/// IVA y las retenciones y contabiliza; lo legalizado se reconoce por la cuenta, el tercero y el cruce. Feature 036, T435: salió de la pantalla del comprobante.
/// </summary>
public static class LegalizacionDeEgreso
{
    public static async Task ProponerAsync(Guid egreso, ComprobanteModelo modelo, Guid? sucursal, SesionesClient recaudo, ContabilidadClient contabilidad,
        INotificationService notification)
    {
        var r = await recaudo.EgresosPorLegalizarAsync(todos: false);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo consultar el egreso por legalizar."); return; }
        if (r.Value?.FirstOrDefault(e => e.PublicId == egreso) is not { } e)
        {
            await notification.WarningAsync("Ese egreso ya no tiene nada por legalizar.");
            return;
        }
        if (e.AccountCode is null)
        {
            await notification.WarningAsync($"El egreso {e.Number} no tiene la cuenta de su concepto en la matriz de Recaudo: no se puede proponer la legalización.");
            return;
        }
        var b = await contabilidad.BuscarCuentasAsync(e.AccountCode, "CNT", onlyMovement: false);
        var cuenta = b.IsSuccess ? b.Value!.FirstOrDefault(c => c.Code == e.AccountCode) : null;
        var tercero = new PersonSearchPicker.PersonSearchItem
        {
            PublicId = e.BeneficiaryPersonPublicId, IdentificationNumber = e.BeneficiaryTaxId ?? string.Empty, FullName = e.BeneficiaryName,
        };
        modelo.Descripcion = $"Legalización del egreso de caja {e.Number} · {e.ConceptName} · {e.BeneficiaryName}";
        modelo.Lineas.Clear();
        modelo.Lineas.Add(new LineaDeComprobanteModelo
        {
            Cuenta = cuenta, Tercero = tercero, SucursalPublicId = sucursal, TipoCruce = e.CrossDocumentTypeCode, NumeroCruce = e.CrossDocument,
            Credito = e.Pending, Detalle = $"Legaliza el egreso {e.Number}",
        });
        modelo.Lineas.Add(new LineaDeComprobanteModelo { Tercero = tercero, SucursalPublicId = sucursal, Detalle = e.Reason });
        await notification.InfoAsync($"Comprobante propuesto para legalizar {e.Pending:N0} del egreso {e.Number}: complete el gasto, el IVA y las retenciones y contabilice.");
    }
}
