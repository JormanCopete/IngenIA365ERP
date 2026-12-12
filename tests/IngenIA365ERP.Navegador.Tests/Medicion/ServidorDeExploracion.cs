using System.Text.Json;
using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Medicion;

/// <summary>
/// FEATURE 036, ETAPA 0 — CÓDIGO DE PRUEBA, NO SE INTEGRA. Deja el producto completo arriba con sus cooperativas sembradas para
/// mirarlo a mano con un navegador mientras se escriben los guiones. Sólo corre con <c>NAVEGADOR_EXPLORAR=1</c>; escribe en
/// <c>artifacts/navegador/exploracion.json</c> la dirección y los usuarios (todos de la corrida) y espera a que exista el archivo
/// <c>artifacts/navegador/detener</c>.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class ServidorDeExploracion(ProductoCompleto producto, ITestOutputHelper salida)
{
    [Fact]
    public async Task Mantener_el_producto_arriba()
    {
        if (Environment.GetEnvironmentVariable("NAVEGADOR_EXPLORAR") != "1") return;
        var carpeta = Path.Combine(SitioWeb.RaizDelRepositorio(), "artifacts", "navegador");
        var detener = Path.Combine(carpeta, "detener");
        File.Delete(detener);

        var medicion = await CooperativaDeMedicion.PrepararAsync(producto);
        var conta = await CooperativaContable.PrepararAsync(producto);
        await File.WriteAllTextAsync(Path.Combine(carpeta, "exploracion.json"), JsonSerializer.Serialize(new
        {
            origen = producto.Origen,
            api = producto.Api.Direccion,
            usuarios = new[] { new { de = "medicion", u = medicion.Administrador }, new { de = "conta", u = conta.Administrador } },
            cuentas = conta.Cuentas,
        }, new JsonSerializerOptions { WriteIndented = true }));
        salida.WriteLine($"Arriba en {producto.Origen}");

        var limite = DateTime.UtcNow.AddMinutes(int.TryParse(Environment.GetEnvironmentVariable("NAVEGADOR_EXPLORAR_MINUTOS"), out var m) ? m : 90);
        var recargar = Path.Combine(carpeta, "recargar");
        while (!File.Exists(detener) && DateTime.UtcNow < limite)
        {
            await Task.Delay(1000);
            if (!File.Exists(recargar)) continue;
            File.Delete(recargar);
            try
            {
                await producto.Sitio.RecargarAsync(producto.Api.Direccion);
                await File.WriteAllTextAsync(Path.Combine(carpeta, "recargado"), DateTime.Now.ToString("HH:mm:ss"));
            }
            catch (Exception ex)
            {
                await File.WriteAllTextAsync(Path.Combine(carpeta, "recargado"), "ERROR " + ex.Message);
            }
        }
    }
}

/// <summary>La cooperativa con contabilidad iniciada y cuentas auxiliares de movimiento que no exigen nada, para medir el comprobante.</summary>
public sealed class CooperativaContable
{
    public required Usuario Administrador { get; init; }
    public required IReadOnlyList<string> Cuentas { get; init; }

    private static readonly Dictionary<ProductoCompleto, Task<CooperativaContable>> Preparadas = [];
    private static readonly object Cerrojo = new();

    public static Task<CooperativaContable> PrepararAsync(ProductoCompleto producto)
    {
        lock (Cerrojo)
        {
            if (!Preparadas.TryGetValue(producto, out var tarea)) Preparadas[producto] = tarea = PrepararDeVerdadAsync(producto);
            return tarea;
        }
    }

    private static async Task<CooperativaContable> PrepararDeVerdadAsync(ProductoCompleto producto)
    {
        const string sufijo = "medconta";
        var coop = await ContabilidadE2E.CooperativaAisladaAsync(producto.Api, sufijo, DateTime.Today.Year);
        using var http = producto.Api.CreateClient();
        var cuentas = new List<string>();
        foreach (var (codigo, nombre) in new[] { (ContabilidadE2E.GastoSeguros, "Seguros generales"), (ContabilidadE2E.GastoAseo, "Aseo y elementos"), (ContabilidadE2E.CajaNorte, "Caja general") })
        {
            await ContabilidadE2E.CrearAuxiliarAsync(http, coop.TokenAdmin, codigo, nombre);
            cuentas.Add(codigo);
        }
        var administrador = await Ingreso.ConSegundoFactorAsync(http, coop.TokenAdmin, $"admin.{sufijo}@coop.contabilidad.test", $"Conta-{sufijo}-2026!");
        return new CooperativaContable { Administrador = administrador, Cuentas = cuentas };
    }
}
