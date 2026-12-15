using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Feature 036 (T411): el recorrido de Personas con el interruptor encendido, sobre la versión hecha con el kit. Es el mismo de
/// <see cref="PersonasRecorrido"/>, con las mismas teclas y el mismo resultado: buscar, abrir «Nueva persona», guardar sin datos (el
/// error junto al campo y en el aviso), cerrar con Esc, crear a la persona sólo con el teclado (Enter avanza sin guardar y en el último
/// campo llega a «Guardar»; F1 y su Esc no cierran el diálogo), verla en la lista y editarla (el título dice «Editar persona» desde que
/// abre). Exige además lo del molde: con una o dos letras la búsqueda corre con Enter y el cursor no se va; lo buscado se resalta; la
/// fila elegida enciende «Editar» y Enter sobre ella la abre; «Eliminar» pregunta antes y Esc no elimina. El interruptor se enciende
/// con la preferencia del usuario y se apaga al terminar, pase o falle: los demás recorridos ven la versión de hoy.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class PersonasConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "personas-kit")
{
    private const string Buscador = "input[placeholder^='Documento, nombre, razón social']";

    [Fact]
    public async Task Con_el_kit_buscar_crear_con_el_teclado_y_editar()
    {
        var coop = await PilotoComercial.PrepararAsync(Producto);
        await VentanasDelUsuarioAsync(coop, "[\"personas\"]");
        try
        {
            await RecorrerAsync(coop);
        }
        finally
        {
            await VentanasDelUsuarioAsync(coop, "[]");
        }
    }

    private async Task RecorrerAsync(PilotoComercial coop)
    {
        await EntrarAsync(coop.Administrador);
        await IrAsync("/maestros/personas");

        var filas = Pagina.Locator(".erp-content .e-gridcontent tr.e-row");
        var dialogo = Pagina.Locator(".e-dialog.e-popup-open");
        const string Numero = "input[placeholder='Número de identificación *']";
        const string Nombre = "input[placeholder='Primer nombre *']";
        const string Apellido = "input[placeholder='Primer apellido *']";
        var documento = $"9{DateTime.UtcNow:HHmmssfff}";
        var nombre = $"RECORRIDO{DateTime.UtcNow:HHmmss}";
        var proveedor = PilotoComercial.NombreDelProveedor;
        var tiempos = new Tiempos("personas-kit");

        // ---- La lista: es la del kit (molde «Lista con ficha») ----
        await Expect(Pagina.Locator(".erp-content h1").First).ToHaveTextAsync("Personas");
        await Expect(filas.First).ToBeVisibleAsync();
        (await filas.CountAsync()).Should().BeGreaterThan(1, "la cooperativa del piloto trae personas");
        // Cada corrida crea una persona: las filas y el paginador van tapados, como en la versión de hoy.
        await CapturaAsync("lista", Pagina.Locator(".erp-content .e-gridcontent"), Pagina.Locator(".erp-content .e-gridpager"));

        // ---- Con una o dos letras, la búsqueda corre con Enter y el cursor se queda (pedido del dueño del 2026-11-16) ----
        var dosLetras = proveedor[..2];
        await PonerCursorAsync(Buscador);
        await DigitarAsync(dosLetras, "dos letras en la búsqueda");
        await Pagina.RunAndWaitForRequestAsync(() => TeclaAsync("Enter"),
            r => r.Url.Contains("/api/core/people?") && r.Url.Contains($"SearchTerm={Uri.EscapeDataString(dosLetras)}"), new() { Timeout = 10_000 });
        await CursorEnAsync(Buscador, "Enter en la búsqueda con dos letras");
        await ListaAsync();

        // ---- Desde la tercera letra busca sola y resalta lo buscado ----
        await TeclaAsync("Control+A");
        await tiempos.MedirAsync("buscar", () => DigitarAsync(proveedor, "buscar al proveedor"), proveedor.Length);
        await Expect(filas).ToHaveCountAsync(1);
        (await filas.First.InnerTextAsync()).Should().Contain(coop.DocumentoDelProveedor);
        (await filas.First.Locator("mark.coincidencia").First.InnerTextAsync()).Should().Be(proveedor, "lo buscado queda resaltado");

        // ---- «Eliminar» pregunta antes; Esc cierra la pregunta y no elimina ----
        await filas.First.Locator("button[title='Eliminar']").ClickAsync();
        var pregunta = await DialogoAbiertoAsync("Eliminar en la fila");
        await Expect(pregunta.Locator(".e-dlg-header")).ToHaveTextAsync("Eliminar persona");
        await CerrarConEscAsync("Esc en la pregunta de eliminar");
        await ListaAsync();
        await Expect(filas).ToHaveCountAsync(1);

        // ---- El diálogo vacío y lo que pasa al guardar sin datos ----
        await Pagina.GetByRole(AriaRole.Button, new() { Name = "Nueva persona" }).ClickAsync();
        await DialogoAbiertoAsync("Nueva persona (con el ratón)");
        (await dialogo.Locator(".e-dlg-header").InnerTextAsync()).Should().Be("Nueva persona");
        await CapturaDeAsync(dialogo, "dialogo-vacio");

        await dialogo.GetByRole(AriaRole.Button, new() { Name = "Guardar" }).ClickAsync();
        await AvisoAsync("El número de documento es obligatorio.");
        (await dialogo.CountAsync()).Should().Be(1, "sin el documento no se guarda y el diálogo sigue abierto");
        await Expect(dialogo.Locator(".validation-message", new() { HasText = "Número de documento obligatorio." })).ToBeVisibleAsync();
        await CapturaDeAsync(dialogo, "dialogo-con-error");

        // ---- Esc cierra el diálogo ----
        await TeclaAsync("Escape");
        await dialogo.WaitForAsync(new() { State = WaitForSelectorState.Hidden });

        // ---- El guion de teclado, el mismo de la versión de hoy: crear la persona sin ratón ----
        await Pagina.GetByRole(AriaRole.Button, new() { Name = "Nueva persona" }).ClickAsync();
        await DialogoAbiertoAsync("Nueva persona");
        await PonerCursorAsync(Numero);
        await tiempos.MedirAsync("documento", () => DigitarAsync(documento, "documento"), documento.Length);
        await tiempos.MedirAsync("Enter en el documento", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnAsync("input[placeholder='DV']", "Enter en el documento");
        });
        await NoIntentoGuardarAsync("Enter en el documento");

        await TeclaAsync("Tab");
        await CursorEnAsync(".e-ddl", "Tab en el dígito de verificación (tipo de persona)");
        await TeclaAsync("Tab");
        await CursorEnAsync(Nombre, "Tab en el tipo de persona");
        await tiempos.MedirAsync("primer nombre", () => DigitarAsync(nombre, "primer nombre"), nombre.Length);
        await tiempos.MedirAsync("Enter en el primer nombre", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnAsync("input[placeholder='Segundo y demás nombres']", "Enter en el primer nombre");
        });
        await tiempos.MedirAsync("Enter en otros nombres", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnAsync(Apellido, "Enter en otros nombres");
        });
        await tiempos.MedirAsync("primer apellido", () => DigitarAsync("PILOTO", "primer apellido"), "PILOTO".Length);

        // F1 muestra la ayuda del campo; Esc cierra la ayuda y no el diálogo.
        var ayuda = Pagina.Locator("#ayuda-de-campo");
        await TeclaAsync("F1");
        await ayuda.WaitForAsync();
        (await ayuda.InnerTextAsync()).Should().Contain("Enter: siguiente campo");
        await TeclaAsync("Escape");
        await ayuda.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
        (await dialogo.CountAsync()).Should().Be(1, "el Esc que cierra la ayuda no cierra el diálogo");
        await CursorEnAsync(Apellido, "tras cerrar la ayuda");

        await tiempos.MedirAsync("Enter en el primer apellido", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnAsync("input[placeholder='Segundo apellido']", "Enter en el primer apellido");
        });
        (await dialogo.CountAsync()).Should().Be(1, "Enter en un campo no guarda");

        for (var enters = 0; !await CursorEnGuardarAsync(); enters++)
        {
            enters.Should().BeLessThan(10, $"Enter debía llegar a «Guardar» recorriendo los campos; el cursor quedó en «{await Teclado.FocoAsync(Pagina)}»");
            (await dialogo.CountAsync()).Should().Be(1, "Enter en un campo no guarda");
            await tiempos.MedirAsync($"Enter {enters + 1} hasta «Guardar»", async () =>
            {
                await TeclaAsync("Enter");
                await Pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
            });
        }
        tiempos.Guardar(Salida);
        await TeclaAsync("Enter");
        await dialogo.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
        await ListaAsync();

        // ---- Verla en la lista ----
        await IrAsync("/maestros/personas");
        await PonerCursorAsync(Buscador);
        await DigitarAsync(nombre, "buscar a la persona nueva");
        await Expect(filas).ToHaveCountAsync(1);
        (await filas.First.InnerTextAsync()).Should().Contain(documento).And.Contain("PILOTO");

        // ---- Elegirla enciende «Editar»; Enter sobre la fila la abre, y el título dice «Editar persona» desde que abre ----
        var editar = Pagina.GetByRole(AriaRole.Toolbar, new() { Name = "Acciones de personas" }).GetByRole(AriaRole.Button, new() { Name = "Editar" });
        await Expect(editar).ToBeDisabledAsync();
        await Pagina.EvaluateAsync("""
            () => {
              window.titulosDelDialogo = [];
              const anotar = () => document.querySelectorAll('.e-dialog.e-popup-open .e-dlg-header')
                .forEach(h => window.titulosDelDialogo.push(h.textContent.trim()));
              new MutationObserver(anotar).observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true });
            }
            """);
        await filas.First.Locator("td").Nth(2).ClickAsync();
        await Expect(editar).ToBeEnabledAsync();
        await TeclaAsync("Enter");
        await dialogo.WaitForAsync();
        await ListaAsync();
        await Expect(dialogo.Locator(".e-dlg-header")).ToContainTextAsync("Editar persona: ");
        var titulos = await Pagina.EvaluateAsync<string[]>("() => window.titulosDelDialogo");
        titulos.Should().NotBeEmpty().And.OnlyContain(t => t.StartsWith("Editar persona"), "al editar, el diálogo no dice «Nueva persona» ni un momento");
        await Expect(dialogo.Locator(Numero)).ToHaveValueAsync(documento);

        // ---- Cambiarle un dato ----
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

    /// <summary>Enter no intentó guardar: no aparece el aviso de los nombres que faltan (lo primero que diría guardar ahí).</summary>
    private async Task NoIntentoGuardarAsync(string paso)
    {
        await Pagina.WaitForTimeoutAsync(500);
        (await Pagina.Locator(".e-toast", new() { HasText = "Los nombres son obligatorios." }).CountAsync())
            .Should().Be(0, $"{paso}: Enter pasa al campo siguiente y no intenta guardar");
    }

    private Task<bool> CursorEnGuardarAsync() => Pagina.EvaluateAsync<bool>(
        "() => { const e = document.activeElement; return !!e && e.tagName === 'BUTTON' && e.textContent.trim() === 'Guardar'; }");
}
