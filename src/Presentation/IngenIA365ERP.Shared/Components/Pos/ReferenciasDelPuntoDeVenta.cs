using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Components.Pos;

/// <summary>2026-11-18 (feature 020): la placa o el lateral del vehículo en la línea, y su segundo dato. Pieza de <see cref="EstadoDelPuntoDeVenta"/> (feature 036, T450).</summary>
public sealed class ReferenciasDelPuntoDeVenta(EstadoDelPuntoDeVenta estado, VentasClient ventas, INotificationService notification)
{
    private Dictionary<Guid, string> _rotulosDeComplemento = [];

    /// <summary>Los productos que piden la placa o el lateral del vehículo en la línea, con su rótulo.</summary>
    public Dictionary<Guid, string> ConReferencia { get; private set; } = [];

    /// <summary>Cómo se mostró el vehículo de cada línea.</summary>
    public Dictionary<Guid, string> Etiquetas { get; } = [];

    /// <summary>2026-11-26: las líneas a las que les falta el segundo dato (el vehículo externo, su placa).</summary>
    public Dictionary<Guid, string> FaltaComplemento { get; } = [];

    /// <summary>Los productos que piden placa, leídos al abrir.</summary>
    public void Tomar(ResultadoDeInventario<IReadOnlyList<ProductoConReferenciaDto>> conReferencia)
    {
        ConReferencia = conReferencia.IsSuccess ? (conReferencia.Value ?? []).ToDictionary(p => p.ProductPublicId, p => p.Rotulo) : [];
        _rotulosDeComplemento = conReferencia.IsSuccess
            ? (conReferencia.Value ?? []).Where(p => p.RotuloDelComplemento is not null).ToDictionary(p => p.ProductPublicId, p => p.RotuloDelComplemento!)
            : [];
    }

    public string RotuloDelComplemento(LineaDelPosDto linea) => FaltaComplemento.GetValueOrDefault(linea.LinePublicId)
        ?? _rotulosDeComplemento.GetValueOrDefault(linea.Product.PublicId) ?? "Complemento";

    /// <summary>Resuelve la placa o el lateral de la línea; guarda la placa (la línea sale con ella) y muestra el vehículo.</summary>
    public async Task CambiarAsync(LineaDelPosDto linea, string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            Etiquetas.Remove(linea.LinePublicId);
            FaltaComplemento.Remove(linea.LinePublicId);
            await estado.CambiarLineaAsync(linea.LinePublicId, new LineaRequest(ItemReference: ""));
            return;
        }
        var r = await ventas.ResolverReferenciaAsync(linea.Product.PublicId, texto.Trim());
        if (!r.IsSuccess || r.Value is null)
        {
            await notification.ErrorAsync(r.ErrorMessage ?? "No se encontró el vehículo.");
            return;
        }
        AnotarResuelta(linea.LinePublicId, r.Value);
        await estado.CambiarLineaAsync(linea.LinePublicId, new LineaRequest(ItemReference: r.Value.Valor));
        await estado.Equipo.EnfocarLecturaAsync();
    }

    /// <summary>2026-11-26: la placa del vehículo externo; se resuelve con el lateral y la línea guarda las dos.</summary>
    public async Task CambiarComplementoAsync(LineaDelPosDto linea, string? texto)
    {
        var parte = ReferenciaConComplemento.Parte(linea.ItemReference);
        if (string.IsNullOrWhiteSpace(parte)) return;
        if (string.IsNullOrWhiteSpace(texto))
        {
            FaltaComplemento[linea.LinePublicId] = RotuloDelComplemento(linea);
            await estado.CambiarLineaAsync(linea.LinePublicId, new LineaRequest(ItemReference: parte));
            await estado.Equipo.EnfocarLecturaAsync();
            return;
        }
        var r = await ventas.ResolverReferenciaAsync(linea.Product.PublicId, ReferenciaConComplemento.Unir(parte, texto.Trim()));
        if (!r.IsSuccess || r.Value is null)
        {
            await notification.ErrorAsync(r.ErrorMessage ?? "La placa no sirve.");
            return;
        }
        AnotarResuelta(linea.LinePublicId, r.Value);
        await estado.CambiarLineaAsync(linea.LinePublicId, new LineaRequest(ItemReference: r.Value.Valor));
        await estado.Equipo.EnfocarLecturaAsync();
    }

    private void AnotarResuelta(Guid linea, ReferenciaResueltaDto resuelta)
    {
        Etiquetas[linea] = resuelta.Etiqueta;
        if (resuelta.FaltaComplemento is { } falta) FaltaComplemento[linea] = falta;
        else FaltaComplemento.Remove(linea);
    }

    public LineaDelPosDto? LaQueFalta() => estado.Modo != ModoDelPuntoDeVenta.Vendiendo ? null
        : estado.Venta?.Lines.Where(l => ConReferencia.ContainsKey(l.Product.PublicId)
                                   && (string.IsNullOrEmpty(l.ItemReference) || FaltaComplemento.ContainsKey(l.LinePublicId)))
            .OrderBy(l => l.LineNumber).FirstOrDefault();
}
