using IngenIA365ERP.Domain.Enums.Receipts;

namespace IngenIA365ERP.Domain.Receipts.Parameters;

/// <summary>
/// El texto del parámetro <c>Caja.RechazoDeEntregasDelPuntoDeVenta</c> (2026-12-19, pedido del dueño): las salidas que la caja principal o un supervisor puede
/// elegir al rechazar una entrega de una caja del punto de venta, separadas por coma. Vacío de fábrica: no se rechaza (como hasta ese día). (nuevo)
/// </summary>
public static class RechazoDeEntregasDelPuntoDeVenta
{
    /// <summary>El dinero quedó en el cajón del cajero del punto de venta.</summary>
    public const string VuelveALaCaja = "VuelveALaCaja";

    /// <summary>El dinero está en la caja fuerte de la oficina.</summary>
    public const string CajaFuerte = "CajaFuerte";

    /// <summary>Nadie tiene el dinero: queda a cargo del cajero del punto de venta.</summary>
    public const string ACargoDelCajero = "ACargoDelCajero";

    /// <summary>Los nombres admitidos, en el orden en que se muestran.</summary>
    public static IReadOnlyList<string> Nombres { get; } = [VuelveALaCaja, CajaFuerte, ACargoDelCajero];

    /// <summary>La forma del texto: vacío, o uno o más nombres admitidos separados por coma, sin espacios.</summary>
    public static string Patron { get; } = $"^$|^({string.Join("|", Nombres)})(,({string.Join("|", Nombres)}))*$";

    /// <summary>Las salidas del texto, sin repetir y en el orden de <see cref="Nombres"/>. Vacío o con un nombre desconocido se ignora (lo seguro).</summary>
    public static IReadOnlyList<PosDeliveryRejectionOutcome> Leer(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return [];
        var pedidos = texto.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Nombres.Where(pedidos.Contains).Select(Salida).ToList();
    }

    /// <summary>La salida de un nombre admitido.</summary>
    public static PosDeliveryRejectionOutcome Salida(string nombre) => nombre switch
    {
        VuelveALaCaja => PosDeliveryRejectionOutcome.BackToRegister,
        CajaFuerte => PosDeliveryRejectionOutcome.Vault,
        ACargoDelCajero => PosDeliveryRejectionOutcome.ChargedToCashier,
        _ => throw new ArgumentOutOfRangeException(nameof(nombre), nombre, "Salida desconocida."),
    };

    /// <summary>El nombre del parámetro de una salida.</summary>
    public static string Nombre(PosDeliveryRejectionOutcome salida) => salida switch
    {
        PosDeliveryRejectionOutcome.BackToRegister => VuelveALaCaja,
        PosDeliveryRejectionOutcome.Vault => CajaFuerte,
        PosDeliveryRejectionOutcome.ChargedToCashier => ACargoDelCajero,
        _ => throw new ArgumentOutOfRangeException(nameof(salida), salida, "Salida desconocida."),
    };

    /// <summary>Cómo la ve la persona.</summary>
    public static string Rotulo(PosDeliveryRejectionOutcome salida) => salida switch
    {
        PosDeliveryRejectionOutcome.BackToRegister => "Quedó en la caja del cajero",
        PosDeliveryRejectionOutcome.Vault => "Está en la caja fuerte",
        PosDeliveryRejectionOutcome.ChargedToCashier => "A cargo del cajero",
        _ => salida.ToString(),
    };
}
