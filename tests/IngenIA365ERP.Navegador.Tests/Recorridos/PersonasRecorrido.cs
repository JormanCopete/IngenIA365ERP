using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Recorrido 1 — Personas (<c>/maestros/personas</c>): buscar, crear una persona en el diálogo con el teclado, verla en la lista,
/// abrirla y cambiarle un dato. Exige lo que corrigieron los hallazgos de la etapa 1 (036): Enter dentro del diálogo sólo pasa al
/// campo siguiente, sin intentar guardar, y en el último llega a «Guardar»; guardar con datos que faltan dice el error junto al campo,
/// además del aviso; y al editar, el diálogo dice «Editar persona» desde que abre. Anota los tiempos del guion de teclado
/// (<see cref="Tiempos"/>) para compararlos con los de la versión con el kit (<see cref="PersonasConElKitRecorrido"/>, T411).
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
        var tiempos = new Tiempos("personas");

        // ---- La lista y la búsqueda ----
        (await filas.CountAsync()).Should().BeGreaterThan(1, "la cooperativa del piloto trae personas");
        await CapturaAsync("lista", Pagina.Locator(".e-grid .e-gridcontent"), Pagina.Locator(".e-grid .e-gridpager"));

        await buscador.ClickAsync();
        await tiempos.MedirAsync("buscar", () => DigitarAsync(PilotoComercial.NombreDelProveedor, "buscar al proveedor"),
            PilotoComercial.NombreDelProveedor.Length);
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
        // El error también sale junto al campo, no sólo como aviso.
        await Expect(dialogo.Locator(".validation-message", new() { HasText = "Número de documento obligatorio." })).ToBeVisibleAsync();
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
        await tiempos.MedirAsync("documento", () => DigitarAsync(documento, "documento"), documento.Length);
        await tiempos.MedirAsync("Enter en el documento", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnAsync("input[placeholder='DV']", "Enter en el documento");
        });
        // Enter sólo pasa al campo siguiente: no intenta guardar (antes, con los nombres vacíos, avisaba que eran obligatorios).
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

        // Con los obligatorios completos, Enter en el apellido tampoco guarda: pasa al segundo apellido.
        await tiempos.MedirAsync("Enter en el primer apellido", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnAsync("input[placeholder='Segundo apellido']", "Enter en el primer apellido");
        });
        (await dialogo.CountAsync()).Should().Be(1, "Enter en un campo no guarda");

        // Enter sigue de campo en campo hasta «Guardar», y ahí guarda.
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
        await buscador.ClickAsync();
        await DigitarAsync(nombre, "buscar a la persona nueva");
        await Expect(filas).ToHaveCountAsync(1);
        (await filas.First.InnerTextAsync()).Should().Contain(documento).And.Contain("PILOTO");

        // ---- Abrirla y cambiarle un dato ----
        // Se anotan los títulos que muestra el diálogo mientras abre y lee a la persona: ninguno puede ser «Nueva persona».
        await Pagina.EvaluateAsync("""
            () => {
              window.titulosDelDialogo = [];
              const anotar = () => document.querySelectorAll('.e-dialog.e-popup-open .e-dlg-header')
                .forEach(h => window.titulosDelDialogo.push(h.textContent.trim()));
              new MutationObserver(anotar).observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true });
            }
            """);
        await filas.First.Locator("button[title='Editar']").ClickAsync();
        await dialogo.WaitForAsync();
        await ListaAsync();
        await Expect(dialogo.Locator(".e-dlg-header")).ToContainTextAsync("Editar persona: ");
        var titulos = await Pagina.EvaluateAsync<string[]>("() => window.titulosDelDialogo");
        titulos.Should().NotBeEmpty().And.OnlyContain(t => t.StartsWith("Editar persona"), "al editar, el diálogo no dice «Nueva persona» ni un momento");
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
