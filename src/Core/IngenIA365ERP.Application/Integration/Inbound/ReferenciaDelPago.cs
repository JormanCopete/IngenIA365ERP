using IngenIA365ERP.Domain.Sales.Payments;

namespace IngenIA365ERP.Application.Integration.Inbound;

/// <summary>
/// La referencia con que el pago de una transacción de entrada queda en la venta o en el recibo. Es la del integrador; si tiene forma de número
/// de tarjeta (13 a 19 dígitos seguidos: muchos comprobantes de pasarela la tienen), Comercial no la admite porque el número de la tarjeta nunca
/// se guarda, así que se usa el <c>transactionId</c> y, si también la tiene, la referencia propia del ERP. Con cualquiera de las dos se llega a la
/// transacción, que es la que concilia. Hasta el 2026-12-16 el pago quedaba <c>EnRevision</c> sin forma de corregirlo.
/// </summary>
public static class ReferenciaDelPago
{
    public static string Para(string? delIntegrador, string transactionId, int transaccionId, int largo)
    {
        foreach (var candidata in new[] { delIntegrador, transactionId })
        {
            var texto = candidata?.Trim();
            if (string.IsNullOrEmpty(texto) || ValidadorDePagos.PareceNumeroDeTarjeta(texto)) continue;
            return texto.Length <= largo ? texto : texto[..largo];
        }
        return $"INT-{transaccionId}";
    }
}
