using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.Receipts.CashDesk;

/// <summary>
/// 2026-12-20 (pedido del dueño): el nombre del producto de cada renglón del recibo —la línea de crédito o la línea de ahorro o aportes— preguntado a Cartera
/// por sus puertos de consulta (<see cref="IConsultaDeObligaciones"/>, <see cref="IConsultasDeCartera"/>; Recaudo no lee las tablas de Cartera). Lo usa la
/// confirmación para guardarlo (<c>RCD_ReceiptApplications.ProductName</c>) y el documento para los recibos anteriores que no lo tienen. Si Cartera no
/// responde o no está activada, no hay nombre: el renglón cae al texto genérico y nada se bloquea. (nuevo)
/// </summary>
public sealed class NombresDeProductosDeRecaudo(IConsultaDeObligaciones obligaciones, IConsultasDeCartera cartera,
    ILogger<NombresDeProductosDeRecaudo>? log = null)
{
    /// <summary>El largo de <c>RCD_ReceiptApplications.ProductName</c>.</summary>
    public const int Largo = 150;

    /// <summary>Un producto a nombrar: el destino, el producto (la obligación o la cuenta) y su titular.</summary>
    public sealed record Producto(ApplicationTarget Target, Guid ProductPublicId, Guid PersonPublicId);

    /// <summary>El nombre de cada producto por su <c>PublicId</c>; los que Cartera no conoce no vienen.</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> NombresAsync(IReadOnlyCollection<Producto> productos, DateOnly fecha, CancellationToken ct)
    {
        var nombres = new Dictionary<Guid, string>();
        var creditos = productos.Where(p => p.Target == ApplicationTarget.Loan).ToList();
        if (creditos.Count > 0)
        {
            try
            {
                var r = await obligaciones.ObligacionesAsync(new ConsultaDeObligaciones(creditos.Select(p => p.PersonPublicId).Distinct().ToList(), fecha,
                    IncludeAsCoDebtor: true, IncludeClosed: true), ct);
                foreach (var o in r.People.SelectMany(p => p.Obligations))
                    if (!string.IsNullOrWhiteSpace(o.CreditLineName)) 
                        // 2026-12-21 (feature 039): con su referencia, para saber en el recibo qué obligación se pagó.
                        nombres.TryAdd(o.ObligationPublicId, Recortar(o.DisplayReference is { } referencia ? $"{o.CreditLineName.Trim()} · {referencia}" : o.CreditLineName));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log?.LogWarning(ex, "[Recaudo.NombreDeProducto] Cartera no respondió las obligaciones; el recibo usa el texto genérico.");
            }
        }
        var cuentas = productos.Where(p => p.Target == ApplicationTarget.Account).ToList();
        if (cuentas.Count > 0)
        {
            try
            {
                var r = await cartera.ProductosDeCaptacionAsync(new ConsultaDeProductosDeCaptacion(cuentas.Select(p => p.PersonPublicId).Distinct().ToList(), fecha,
                    IncludeClosed: true, IncludeAsParty: true), ct);
                foreach (var c in r.People.SelectMany(p => p.Products))
                    if (!string.IsNullOrWhiteSpace(c.LineName)) nombres.TryAdd(c.AccountPublicId, Recortar(c.LineName));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log?.LogWarning(ex, "[Recaudo.NombreDeProducto] Cartera no respondió las cuentas; el recibo usa el texto genérico.");
            }
        }
        return nombres;
    }

    public static string Recortar(string nombre)
    {
        var n = nombre.Trim();
        return n.Length <= Largo ? n : n[..Largo];
    }

    /// <summary>
    /// El texto del renglón del recibo: el nombre del producto seguido del número; sin nombre, el texto genérico del destino en español. Con pagador tercero el
    /// número va completo (decisión del dueño del 2026-12-20, que cambia FR-177 para el recibo).
    /// </summary>
    public static string Descripcion(ApplicationTarget destino, string? nombre, string? numero, string? codigoDelConcepto)
    {
        if (destino == ApplicationTarget.MiscConcept)
            return string.IsNullOrWhiteSpace(nombre) ? $"Concepto {codigoDelConcepto}".Trim() : nombre.Trim();
        var generico = destino switch
        {
            ApplicationTarget.Loan => "Pago de crédito",
            ApplicationTarget.Account => "Consignación",
            ApplicationTarget.CommercialReceivable => "Pago de factura",
            ApplicationTarget.PendingApplication => "Recaudo por aplicar",
            _ => "Pago",
        };
        return string.IsNullOrWhiteSpace(nombre) ? generico : nombre.Trim();
    }
}
