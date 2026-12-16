using IngenIA365ERP.Shared.Components.Kit;

namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>Las formas de pago de la factura del proveedor, para las listas del kit (feature 036, T431).</summary>
public static class FormasDePagoDeLaCompra
{
    public static readonly IReadOnlyList<OpcionDeLista<string>> Opciones = [new("Cash", "Contado"), new("Credit", "Crédito")];
}
