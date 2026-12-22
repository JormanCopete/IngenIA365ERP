using System.Text;
using System.Text.RegularExpressions;
using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Feature 038: «Cargar desde archivo» en las dos versiones de la lista de comprobantes. Un archivo con errores los muestra bajo su línea y no se puede
/// cargar; corregido (con el mismo nombre) se carga y se abre el borrador.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class ComprobanteDesdeArchivoRecorrido(ProductoCompleto producto, ITestOutputHelper salida)
    : RecorridoDelComprobante(producto, salida, "comprobante-desde-archivo")
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Se_revisa_se_corrige_y_queda_en_borrador(bool conElKit)
    {
        var coop = await PilotoDelComprobante.PrepararAsync(Producto);
        await EnLaVersionAsync(coop.Token, conElKit, () => CargarAsync(coop));
    }

    private async Task CargarAsync(PilotoDelComprobante coop)
    {
        await EntrarAsync(coop.Administrador);
        await IrAsync("/contabilidad/comprobantes");
        await BotonAsync(Contenido, "Cargar desde archivo");
        var ventana = await DialogoAbiertoAsync("«Cargar desde archivo»");
        await Expect(ventana).ToContainTextAsync("Cómo se llena el archivo");
        await FotoDeAsync(ventana, "ventana", Fechas(ventana));
        await Expect(ventana.Locator("button", new() { HasText = "Revisar" })).ToBeDisabledAsync();

        await ventana.Locator(".kit-campo", new() { HasText = "Tipo de comprobante" }).Locator(".e-ddl").First.ClickAsync();
        await Pagina.Locator(".e-ddl.e-popup-open li", new() { HasText = "CG · " }).First.ClickAsync();
        await ventana.Locator(".kit-campo", new() { HasText = "Descripción" }).Locator("input").FillAsync("Seguros del mes");
        await ventana.Locator(".kit-campo", new() { HasText = "Descripción" }).Locator("input").BlurAsync();

        await SubirAsync(ventana, $"{ContabilidadE2E.GastoSeguros};1.234;\n99999999;;1234\n");
        await BotonAsync(ventana, "Revisar");
        await Expect(ventana).ToContainTextAsync("El archivo tiene 2 errores");
        await Expect(ventana).ToContainTextAsync("La cuenta 99999999 no existe.");
        await Expect(ventana).ToContainTextAsync("sin separador de miles");
        await Expect(ventana.Locator("button", new() { HasText = "Cargar como borrador" })).ToBeDisabledAsync();
        await FotoDeAsync(ventana, "con-errores", Fechas(ventana));

        await SubirAsync(ventana, $"{ContabilidadE2E.GastoSeguros};1234.50;\n{ContabilidadE2E.CajaNorte};;1234.50\n");
        await Expect(ventana).Not.ToContainTextAsync("El archivo tiene");
        await BotonAsync(ventana, "Revisar");
        await Expect(ventana).ToContainTextAsync("El archivo está bien: 2 líneas");
        await FotoDeAsync(ventana, "sin-errores", Fechas(ventana));
        await BotonAsync(ventana, "Cargar como borrador");
        await Pagina.WaitForURLAsync(new Regex("/contabilidad/comprobantes/[0-9a-f-]{36}$"));
        await Expect(Titulo).ToHaveTextAsync("Borrador de comprobante");
        await Expect(Lineas).ToHaveCountAsync(2);
        await Expect(Contenido.Locator("#comprobante-descripcion")).ToHaveValueAsync("Seguros del mes");
        await Expect(Pie).ToContainTextAsync("Cuadrado");
        SinErrores();
    }

    /// <summary>Siempre con el mismo nombre, como quien corrige y vuelve a elegir. El contenido cambia por versión: si no, la segunda avisaría de repetido.</summary>
    private async Task SubirAsync(ILocator ventana, string filas)
    {
        var detalle = ConElKit ? "\n" : "\r\n";
        await ventana.Locator("input[type=file]").SetInputFilesAsync(new FilePayload
        {
            Name = "seguros.csv", MimeType = "text/csv", Buffer = Encoding.UTF8.GetBytes("cuenta;debito;credito" + detalle + filas),
        });
        await Expect(ventana).ToContainTextAsync("Elegido: seguros.csv");
    }
}
