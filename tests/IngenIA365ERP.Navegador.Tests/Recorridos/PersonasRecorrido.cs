using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Recorrido 1 — Personas (<c>/maestros/personas</c>): buscar, crear una persona en el diálogo con el teclado, verla en la lista,
/// abrirla y cambiarle un dato. Graba cómo se comporta hoy, incluido que Enter dentro del diálogo pasa al campo siguiente y
/// además intenta guardar: con los obligatorios completos, guarda.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class PersonasRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "personas")
{
    [Fact]
    public async Task Buscar_crear_con_el_teclado_y_editar()
    {
        var coop = await PilotoComercial.PrepararAsync(Producto);
        await EntrarAsync(coop.Administrador);
        await IrAsync("/maestros/personas");

        var filas = Pagina.Locator(".e-gridcontent tr.e-row");
        var buscador = Pagina.Locator(".campo-busqueda-personas");
        var dialogo = Pagina.Locator(".e-dialog.e-popup-open");
        const string Numero = "input[placeholder='Número de identificación *']";
        const string Nombre = "input[placeholder='Primer nombre *']";
        const string Apellido = "input[placeholder='Primer apellido *']";
        // El documento cambia en cada corrida (la misma cooperativa puede recibir el recorrido más de una vez al escribirlo).
        var documento = $"9{DateTime.UtcNow:HHmmssfff}";
        var nombre = $"RECORRIDO{DateTime.UtcNow:HHmmss}";

        // ---- La lista y la búsqueda ----
        (await filas.CountAsync()).Should().BeGreaterThan(1, "la cooperativa del piloto trae personas");
        await CapturaAsync("lista", Pagina.Locator(".e-grid .e-gridcontent"), Pagina.Locator(".e-grid .e-gridpager"));

        await buscador.ClickAsync();
        await DigitarAsync(PilotoComercial.NombreDelProveedor, "buscar al proveedor");
        await Expect(filas).ToHaveCountAsync(1);
        (await filas.First.InnerTextAsync()).Should().Contain(coop.DocumentoDelProveedor);

        // ---- El diálogo vacío y lo que pasa al guardar sin datos ----
        await Pagina.GetByRole(AriaRole.Button, new() { Name = "Nueva persona" }).ClickAsync();
        // El diálogo toma el cursor (en su primer campo) un momento después de abrir: la captura va después, siempre igual.
        await DialogoAbiertoAsync("Nueva persona (con el ratón)");
        (await dialogo.Locator(".e-dlg-header").InnerTextAsync()).Should().Be("Nueva persona");
        await CapturaDeAsync(dialogo, "dialogo-vacio");

        await dialogo.GetByRole(AriaRole.Button, new() { Name = "Guardar" }).ClickAsync();
        await AvisoAsync("El número de documento es obligatorio.");
        (await dialogo.CountAsync()).Should().Be(1, "sin el documento no se guarda y el diálogo sigue abierto");
        await CapturaDeAsync(dialogo, "dialogo-con-error");

        // ---- Esc cierra el diálogo ----
        await TeclaAsync("Escape");
        await dialogo.WaitForAsync(new() { State = WaitForSelectorState.Hidden });

        // ---- El guion de teclado: crear la persona sin ratón ----
        await Pagina.GetByRole(AriaRole.Button, new() { Name = "Nueva persona" }).ClickAsync();
        // El diálogo pone el cursor en su primer campo (el tipo de documento) un momento después de abrir: se espera a que lo haga
        // antes de llevarlo al número, o lo pisa.
        await DialogoAbiertoAsync("Nueva persona");
        await PonerCursorAsync(Numero);
        await DigitarAsync(documento, "documento");
        await TeclaAsync("Enter");
        await CursorEnAsync("input[placeholder='DV']", "Enter en el documento");
        // Hoy cada Enter dentro del diálogo también intenta guardar: con los nombres vacíos lo dice.
        await AvisoAsync("Los nombres son obligatorios.");

        await TeclaAsync("Tab");
        await CursorEnAsync(".e-ddl", "Tab en el dígito de verificación (tipo de persona)");
        await TeclaAsync("Tab");
        await CursorEnAsync(Nombre, "Tab en el tipo de persona");
        await DigitarAsync(nombre, "primer nombre");
        await TeclaAsync("Enter");
        await CursorEnAsync("input[placeholder='Segundo y demás nombres']", "Enter en el primer nombre");
        await TeclaAsync("Enter");
        await CursorEnAsync(Apellido, "Enter en otros nombres");
        await DigitarAsync("PILOTO", "primer apellido");

        // F1 muestra la ayuda del campo; Esc cierra la ayuda y no el diálogo.
        var ayuda = Pagina.Locator("#ayuda-de-campo");
        await TeclaAsync("F1");
        await ayuda.WaitForAsync();
        (await ayuda.InnerTextAsync()).Should().Contain("Enter: siguiente campo");
        await TeclaAsync("Escape");
        await ayuda.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
        (await dialogo.CountAsync()).Should().Be(1, "el Esc que cierra la ayuda no cierra el diálogo");
        await CursorEnAsync(Apellido, "tras cerrar la ayuda");

        // Con los obligatorios completos, Enter guarda.
        await TeclaAsync("Enter");
        await dialogo.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
        await ListaAsync();

        // ---- Verla en la lista ----
        await IrAsync("/maestros/personas");
        await buscador.ClickAsync();
        await DigitarAsync(nombre, "buscar a la persona nueva");
        await Expect(filas).ToHaveCountAsync(1);
        (await filas.First.InnerTextAsync()).Should().Contain(documento).And.Contain("PILOTO");

        // ---- Abrirla y cambiarle un dato ----
        await filas.First.Locator("button[title='Editar']").ClickAsync();
        await dialogo.WaitForAsync();
        await ListaAsync();
        // El diálogo abre con el título de «Nueva persona» y lo cambia cuando termina de leer a la persona.
        await Expect(dialogo.Locator(".e-dlg-header")).ToContainTextAsync("Editar persona");
        await Expect(dialogo.Locator(Numero)).ToHaveValueAsync(documento);
        await dialogo.Locator(".e-tab-header .e-toolbar-item", new() { HasText = "Contacto" }).ClickAsync();
        var celular = dialogo.Locator("input[placeholder='Celular']");
        await celular.WaitForAsync();
        await celular.FillAsync("3001234567");
        await dialogo.GetByRole(AriaRole.Button, new() { Name = "Guardar" }).ClickAsync();
        await dialogo.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
        await AvisoAsync("Persona actualizada correctamente.");
        await ListaAsync();
        await Expect(filas.First).ToContainTextAsync("3001234567");

        SinErrores();
    }
}
