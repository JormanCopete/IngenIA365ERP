using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;

namespace IngenIA365ERP.Navegador.Tests.Medicion;

/// <summary>
/// FEATURE 036, ETAPA 0 — CÓDIGO DE PRUEBA, NO SE INTEGRA. La cooperativa de las mediciones: el escenario de inventario de las
/// pruebas de integración (bodegas y siete productos) más treinta productos M01..M30 con código de barras, y su administrador
/// con segundo factor para entrar por la pantalla.
/// </summary>
public sealed class CooperativaDeMedicion
{
    public const int Productos = 30;

    public required EscenarioDeInventario Escenario { get; init; }
    public required Usuario Administrador { get; init; }

    public static string Codigo(int i) => $"M{i:00}";

    /// <summary>Trece dígitos, como un EAN: lo que manda el lector.</summary>
    public static string CodigoDeBarras(int i) => $"77099900{i:00000}";

    private static readonly Dictionary<ProductoCompleto, Task<CooperativaDeMedicion>> Preparadas = [];
    private static readonly object Cerrojo = new();

    public static Task<CooperativaDeMedicion> PrepararAsync(ProductoCompleto producto)
    {
        lock (Cerrojo)
        {
            if (!Preparadas.TryGetValue(producto, out var tarea)) Preparadas[producto] = tarea = PrepararDeVerdadAsync(producto);
            return tarea;
        }
    }

    private static async Task<CooperativaDeMedicion> PrepararDeVerdadAsync(ProductoCompleto producto)
    {
        const string nombre = "medicion";
        var escenario = await EscenarioDeInventario.PrepararAsync(producto.Api, nombre);
        using var http = producto.Api.CreateClient();

        string[] encabezados = ["codigo", "nombre", "tipo", "categoria", "marca", "unidadBase", "grupoContable", "tratamientoIva", "tarifaIva", "conceptoRetencion"];
        var filas = new List<string?[]>();
        var codigos = new List<string?[]>();
        for (var i = 1; i <= Productos; i++)
        {
            filas.Add([Codigo(i), $"PRODUCTO DE MEDICION {i:00}", "Inventoriable", "GENERAL", null, "UND", "ABARROTES", "Taxed", "IVA19", "COMPRAS"]);
            codigos.Add([Codigo(i), CodigoDeBarras(i), null]);
        }
        await InventarioE2E.RevisarYAplicarAsync(http, escenario.Admin, "/api/inventory/products", InventarioE2E.Libro(
            ("Productos", encabezados, filas),
            ("CodigosDeBarras", ["producto", "codigoDeBarras", "unidad"], codigos)));

        var administrador = await Ingreso.ConSegundoFactorAsync(http, escenario.Admin, $"admin.{nombre}@coop.inventario.test", $"Inv-{nombre}-2026!");
        return new CooperativaDeMedicion { Escenario = escenario, Administrador = administrador };
    }
}
