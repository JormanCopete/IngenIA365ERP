using System.Text.Json;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Herramientas;

/// <summary>
/// Para quien escribe un recorrido: deja el producto completo arriba, con las cooperativas del piloto sembradas, para mirarlo con un
/// navegador mientras se escribe. No es una prueba: sin <c>NAVEGADOR_EXPLORAR</c> termina de inmediato.
/// <list type="bullet">
/// <item><c>NAVEGADOR_EXPLORAR</c>: qué cooperativas sembrar, separadas por coma: <c>comercial</c>, <c>caja</c>, <c>sesiones</c>, <c>contable</c>,
/// <c>canal</c> (ésta exige <c>CANAL_URL</c> y el canal digital ya arriba).</item>
/// <item>Escribe en <c>artifacts/navegador/exploracion.json</c> (carpeta que git ignora) la dirección y los usuarios de la corrida.</item>
/// <item>Con el archivo <c>artifacts/navegador/recargar</c> vuelve a publicar el sitio y lo reinicia en el mismo puerto (después de
/// cambiar una pantalla); responde con <c>recargado</c>. Con <c>detener</c> termina. Si nadie lo detiene, a los 90 minutos
/// (<c>NAVEGADOR_EXPLORAR_MINUTOS</c>).</item>
/// </list>
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class ProductoArriba(ProductoCompleto producto, ITestOutputHelper salida)
{
    [Fact]
    public async Task Mantener_el_producto_arriba()
    {
        var pedido = (Environment.GetEnvironmentVariable("NAVEGADOR_EXPLORAR") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (pedido.Length == 0) return;
        var carpeta = Path.Combine(SitioWeb.RaizDelRepositorio(), "artifacts", "navegador");
        Directory.CreateDirectory(carpeta);
        string detener = Path.Combine(carpeta, "detener"), recargar = Path.Combine(carpeta, "recargar"), recargado = Path.Combine(carpeta, "recargado");
        File.Delete(detener);
        File.Delete(recargar);

        var cooperativas = new Dictionary<string, object>();
        foreach (var cual in pedido)
            cooperativas[cual] = cual switch
            {
                "comercial" => DeLaComercial(await PilotoComercial.PrepararAsync(producto)),
                "caja" => DeCartera(await PilotoDeCartera.DeLaCajaAsync(producto)),
                "sesiones" => DeCartera(await PilotoDeCartera.DeLasSesionesAsync(producto)),
                "contable" => await DeLaContableAsync(),
                "canal" => DelCanal(await PilotoDelCanal.PrepararAsync(producto)),
                _ => throw new InvalidOperationException($"NAVEGADOR_EXPLORAR no conoce «{cual}»: comercial, caja, sesiones, contable o canal."),
            };
        await File.WriteAllTextAsync(Path.Combine(carpeta, "exploracion.json"),
            JsonSerializer.Serialize(new { origen = producto.Origen, api = producto.Api.Direccion, cooperativas }, new JsonSerializerOptions { WriteIndented = true }));
        salida.WriteLine($"Arriba en {producto.Origen}");

        var limite = DateTime.UtcNow.AddMinutes(int.TryParse(Environment.GetEnvironmentVariable("NAVEGADOR_EXPLORAR_MINUTOS"), out var m) ? m : 90);
        while (!File.Exists(detener) && DateTime.UtcNow < limite)
        {
            await Task.Delay(1000);
            if (!File.Exists(recargar)) continue;
            File.Delete(recargar);
            try
            {
                await producto.Sitio.RecargarAsync(producto.Api.Direccion);
                await File.WriteAllTextAsync(recargado, DateTime.Now.ToString("HH:mm:ss"));
            }
            catch (Exception ex)
            {
                await File.WriteAllTextAsync(recargado, "ERROR " + ex.Message);
            }
        }

        async Task<object> DeLaContableAsync()
        {
            var c = await PilotoContable.PrepararAsync(producto);
            return new { usuario = c.Administrador, token = c.Token, cuentas = c.Cuentas };
        }
    }

    private static object DeLaComercial(PilotoComercial c) => new
    {
        usuario = c.Administrador, token = c.Token,
        proveedor = new { c.Proveedor, c.DocumentoDelProveedor }, cliente = new { c.Cliente, c.DocumentoDelCliente },
        productos = c.Ventas.Inv.Productos.Select(p => new { p.Key, p.Value.CodigoDeBarras }),
        cajas = new { c.Ventas.Caja1, c.Ventas.Caja2, c.Ventas.Punto },
    };

    private static object DelCanal(PilotoDelCanal c) => new
    {
        usuario = c.Administrador, token = c.Token, cooperativa = c.Cooperativa, destino = c.Destino,
        asociado = new { c.Asociado, c.DocumentoDelAsociado, c.CreditoA, c.CreditoB, c.CuentaDeAportes },
        sinContacto = new { c.PersonaSinContacto, c.DocumentoSinContacto },
        segunda = new { usuario = c.AdministradorDeLaSegunda, cooperativa = c.SegundaCooperativa, persona = c.PersonaEnLaSegunda },
    };

    private static object DeCartera(PilotoDeCartera c) => new
    {
        usuario = c.Administrador, token = c.Token,
        asociado = new { c.Caja.Persona, c.DocumentoDelAsociado, c.Caja.CreditoA, c.Caja.CreditoB },
        consulta = new { c.PersonaDeConsulta, c.DocumentoDeConsulta }, solicitante = new { c.PersonaParaSolicitar, c.DocumentoParaSolicitar },
        caja = new { c.Caja.Punto, c.Caja.CajaPublicId, c.Caja.Sesion },
    };
}
