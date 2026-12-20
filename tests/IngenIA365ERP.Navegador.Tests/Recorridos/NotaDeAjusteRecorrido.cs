using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// 2026-12-16: en la nota de ajuste de cartera, los botones de una línea sirven sin tener el cursor en ella y actúan sobre ella, también si la validación
/// de otra línea contesta con el ratón presionado; y al elegir en F7 y F8 el cursor queda en su campo. Las rutas de la nota están simuladas (una nota con
/// cuentas contables de dos personas); lo demás es el servidor de la prueba. Sin capturas.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class NotaDeAjusteRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "nota-de-ajuste")
{
    private const int Persona = 1, CuentaContable = 3, Debito = 5, Credito = 6, Detalle = 7, Acciones = 8;

    private static readonly Guid Nota = Guid.NewGuid();
    private static readonly object Puente = Cuenta(Guid.NewGuid(), ContabilidadE2E.CajaNorte, "Caja general", exigeTerceroYCruce: false);
    private static readonly object Cartera = Cuenta(Guid.NewGuid(), PilotoDelComprobante.Cartera, "Créditos de consumo", exigeTerceroYCruce: true);

    private readonly List<(string Metodo, string Ruta, JsonNode? Cuerpo)> _pedidos = [];

    /// <summary>Las líneas de la nota simulada; nulo = las cuatro de siempre.</summary>
    private Func<PilotoDelComprobante, object[]>? _lineasDeLaNota;

    /// <summary>Los productos de la persona en el estado de cuenta y el detalle del crédito («Ver cuotas»).</summary>
    private object[] _productos = [];
    private object? _detalleDelCredito;

    /// <summary>Lo que dice la validación de una línea y cuánto tarda.</summary>
    private Func<JsonNode, Task<object[]>> _validar = _ => Task.FromResult(Array.Empty<object>());

    private ILocator Contenido => Pagina.Locator(".erp-content");
    private ILocator Lineas => Contenido.Locator("table.grilla-nota-ajuste tbody tr[id^='fila-ajuste-']");
    private ILocator MedioRenglon => Contenido.Locator("table.grilla-nota-ajuste tr.fila-de-saldos");
    private ILocator Avisos => Contenido.Locator("table.grilla-nota-ajuste tr.fila-de-avisos");

    private ILocator Celda(int linea, int columna) => Lineas.Nth(linea - 1).Locator("> td").Nth(columna);
    private ILocator DetalleDe(int linea) => Celda(linea, Detalle).Locator("input");
    private ILocator Boton(int linea, string texto, int columna = Acciones) => Celda(linea, columna).Locator("button", new() { HasText = texto });
    private Task CursorEnLineaAsync(int linea, int columna, string paso) => CursorEnCeldaAsync("table.grilla-nota-ajuste", linea, columna, paso, "tr[id^='fila-ajuste-']");

    [Fact]
    public async Task Los_botones_sirven_en_cualquier_linea()
    {
        await AbrirAsync();
        await EnLineaAsync(2);
        await SeVeAsync(Boton(2, "≡", Persona), "≡ de la persona");
        await SeVeAsync(MedioRenglon.Locator("button[title^='Documentos cruce']"), "≡ del cruce");
        await SeVeAsync(Celda(2, 0), "el número de la línea activa");
        await SeVeAsync(Boton(2, "×"), "× de quitar la línea");

        // ---- ⧉ en una línea más abajo: la copia queda bajo ella, con el cursor en su valor ----
        await EnLineaAsync(1);
        await Boton(3, "⧉").ClickAsync();
        await Expect(Lineas).ToHaveCountAsync(5);
        await CursorEnLineaAsync(4, Credito, "⧉ en la línea 3");
        await DetallesAsync("uno", "dos", "tres", "tres", "cuatro");

        // ---- × quita la suya, hacia abajo y hacia arriba ----
        await EnLineaAsync(1);
        await Boton(4, "×").ClickAsync();
        await DetallesAsync("uno", "dos", "tres", "cuatro");
        await EnLineaAsync(4);
        await Boton(3, "×").ClickAsync();
        await DetallesAsync("uno", "dos", "cuatro");

        // ---- ⚖ cuadra a la persona de esa línea, no a la de la activa ----
        await EnLineaAsync(1);
        await Boton(3, "⚖").ClickAsync();
        await Expect(Lineas).ToHaveCountAsync(4);
        await CursorEnAsync("#clase-ajuste-3", "⚖ en la línea 3");
        await Expect(Celda(4, Persona)).ToContainTextAsync(PilotoDelComprobante.DocumentoDeDos);
        await Expect(Celda(4, Debito).Locator("input")).ToHaveValueAsync(new Regex(@"^35[.,]?000$"));

        // ---- Los de la persona: su estado de cuenta y cambiarla ----
        await EnLineaAsync(1);
        await Boton(3, "≡", Persona).ClickAsync();
        var estado = await DialogoAbiertoAsync("≡ en la persona de la línea 3");
        await Expect(estado.Locator(".e-dlg-header")).ToContainTextAsync(PilotoDelComprobante.DocumentoDeDos);
        await CerrarConEscAsync("el estado de cuenta");
        await EnLineaAsync(1);
        await Boton(2, PilotoDelComprobante.DocumentoDeDos, Persona).ClickAsync();
        await Expect((await DialogoAbiertoAsync("la persona de la línea 2")).Locator(".e-dlg-header")).ToContainTextAsync("Buscar la persona de la línea");
        await CerrarConEscAsync("buscar la persona");

        // ---- El × de la cuenta de otra línea la quita y deja buscar ----
        await EnLineaAsync(1);
        await Boton(3, "×", CuentaContable).ClickAsync();
        await Expect(Celda(3, CuentaContable).Locator("input")).ToHaveCountAsync(1);

        SinErrores();
    }

    /// <summary>
    /// Un valor a medio digitar se valida al presionar un botón de otra línea. La respuesta llega con el ratón todavía presionado y pone (o quita) el
    /// aviso de esa línea: espera a que se suelte, porque correría el botón bajo el ratón y el clic se perdería.
    /// </summary>
    [Fact]
    public async Task Un_aviso_que_llega_con_el_raton_presionado_no_se_lleva_el_clic()
    {
        await AbrirAsync();
        _validar = linea => Task.FromResult((decimal)linea["amount"]! == 150_000m ? [Problema("El valor pasa del saldo de la cuenta.")] : Array.Empty<object>());

        await ValorEnAsync(1, Debito, "150000");
        await PresionarAsync(Boton(3, "⧉"), alPresionar: () => Validada("150000"));
        await Expect(Avisos).ToHaveCountAsync(0);
        await Pagina.Mouse.UpAsync();
        await Expect(Lineas).ToHaveCountAsync(5);
        await CursorEnLineaAsync(4, Credito, "⧉ en la línea 3 con un aviso por llegar");
        await Expect(Avisos).ToContainTextAsync("El valor pasa del saldo de la cuenta.");
        await Expect(Lineas.Nth(3)).ToHaveClassAsync(new Regex("linea-activa"));

        // ---- Y el aviso que se va: las líneas subirían ----
        await ValorEnAsync(1, Debito, "90000");
        await PresionarAsync(Boton(4, "×"), alPresionar: () => Validada("90000"));
        await Expect(Avisos).ToHaveCountAsync(1);
        await Pagina.Mouse.UpAsync();
        await DetallesAsync("uno", "dos", "tres", "cuatro");
        await Expect(Avisos).ToHaveCountAsync(0);

        // ---- Presionar y soltar fuera no hace nada, y la línea sigue sirviendo con el teclado ----
        await EnLineaAsync(1);
        await PresionarAsync(Boton(3, "×"));
        await Pagina.Mouse.MoveAsync(5, 5);
        await Pagina.Mouse.UpAsync();
        await Expect(Lineas).ToHaveCountAsync(4);
        await DetalleDe(2).FocusAsync();
        await Expect(MedioRenglon).ToContainTextAsync(PilotoDelComprobante.NombreDeDos);
        await Expect(Contenido.Locator("tr.linea-activa + tr.fila-de-saldos")).ToHaveCountAsync(1);

        SinErrores();
    }

    [Fact]
    public async Task Al_elegir_en_F7_y_F8_el_cursor_queda_en_su_campo()
    {
        await AbrirAsync();

        // ---- F7 con el teclado: el tercero se pone y el cursor vuelve al campo donde estaba ----
        await EnLineaAsync(2);
        await Expect(MedioRenglon).ToContainTextAsync(new Regex(@"saldo 420[.,]000"));
        await TeclaAsync("F7");
        var terceros = await DialogoAbiertoAsync("F7");
        await terceros.Locator("tr.fila-elegible", new() { HasText = PilotoDelComprobante.NombreDeUno }).FocusAsync();
        await TeclaAsync("Enter");
        await Expect(MedioRenglon.Locator(".persona-chip")).ToContainTextAsync(PilotoDelComprobante.DocumentoDeUno);
        await CursorEnLineaAsync(2, Detalle, "al elegir el tercero en F7 con Enter");
        await ElCursorSigueAsync("F7");
        await Expect(DetalleDe(2)).ToHaveValueAsync("dos");

        // ---- F8 con Enter sobre el documento: el cruce, y el cursor en el valor ----
        await TeclaAsync("F8");
        var cruces = await DialogoAbiertoAsync("F8");
        await cruces.Locator("tr.fila-elegible").First.FocusAsync();
        await TeclaAsync("Enter");
        await CursorEnLineaAsync(2, Credito, "al elegir el documento en F8 con Enter");
        await ElCursorSigueAsync("F8 con Enter");
        await Expect(MedioRenglon.Locator("input.cruce-numero")).ToHaveValueAsync("900");
        await Expect(Celda(2, Credito).Locator("input")).ToHaveValueAsync(new Regex(@"^40[.,]?000$"));

        // ---- Los ≡ del medio renglón, con el ratón ----
        await MedioRenglon.Locator("button[title^='Terceros con saldo']").ClickAsync();
        terceros = await DialogoAbiertoAsync("≡ del tercero");
        await terceros.Locator("tr.fila-elegible", new() { HasText = PilotoDelComprobante.NombreDeDos }).ClickAsync();
        await Expect(MedioRenglon.Locator(".persona-chip")).ToContainTextAsync(PilotoDelComprobante.DocumentoDeDos);
        await Expect(Dialogo).ToHaveCountAsync(0);
        await MedioRenglon.Locator("button[title^='Documentos cruce']").ClickAsync();
        cruces = await DialogoAbiertoAsync("≡ del cruce");
        await cruces.Locator("button", new() { HasText = "Elegir y cancelar el saldo" }).First.ClickAsync();
        await CursorEnLineaAsync(2, Credito, "al cancelar el saldo con F8 y el ratón");
        await ElCursorSigueAsync("F8 con el ratón");
        await Expect(Celda(2, Credito).Locator("input")).ToHaveValueAsync(new Regex(@"^300[.,]?000$"));

        // ---- Lo que se manda a guardar es lo que quedó en la grilla ----
        await TeclaAsync("F9");
        await AvisoAsync("línea(s) guardadas");
        var lineas = Ultimo("PUT", "/lines$")["lines"]!.AsArray();
        lineas.Should().HaveCount(4);
        ((string?)lineas[1]!["crossDocumentType"], (string?)lineas[1]!["crossDocument"], (decimal)lineas[1]!["amount"]!, (string?)lineas[1]!["operation"],
            (string?)lineas[1]!["detail"]).Should().Be(("FV", "900", 300_000m, "Credit", "dos"));

        SinErrores();
    }

    /// <summary>
    /// 2026-12-20 (pedido del dueño): con cifras de miles de millones el pie de totales no se monta (débito, crédito y diferencia van aparte, cada una
    /// entera y sin «$» ni «COP»), el × de quitar la línea se ve a 1366 px, y el estado de cuenta muestra todos los rubros de las cuotas sin «COP»: los
    /// rubros marcados suman el valor de la línea.
    /// </summary>
    [Fact]
    public async Task Con_cifras_de_miles_de_millones_el_pie_no_se_monta()
    {
        var credito = Guid.NewGuid();
        _lineasDeLaNota = coop =>
        [
            Linea(1, coop.Uno, PilotoDelComprobante.DocumentoDeUno, PilotoDelComprobante.NombreDeUno, "Debit", 9_876_543_210.55m, Puente, "uno"),
            Linea(2, coop.Dos, PilotoDelComprobante.DocumentoDeDos, PilotoDelComprobante.NombreDeDos, "Credit", 1_234_567_890.12m, Cartera, "dos"),
            Linea(3, coop.Uno, PilotoDelComprobante.DocumentoDeUno, PilotoDelComprobante.NombreDeUno, "Credit", 7_777_777_777.77m, Puente, "tres"),
        ];
        _productos =
        [
            new { kind = "Loan", publicId = credito, number = "CR-77", description = "Consumo", balance = 2_345_678_901.23m, dueToday = 12_345_678.9m, pastDue = 10_000_000m,
                daysPastDue = 45, cycleInstallment = 3_456_789m },
        ];
        _detalleDelCredito = new
        {
            obligationPublicId = credito, number = "CR-77", creditLineName = "Consumo", status = "Vigente", daysPastDue = 45, dueToday = 12_345_678.9m, pastDue = 10_000_000m,
            payoffAmount = 2_345_678_901.23m, advance = 0m, creditBalance = 0m, regularInstallment = 3_456_789m, nextDueDate = "2027-01-05",
            balances = new object[] { new { concept = "DefaultInterest", name = "Interés de mora", amount = 150_000m } },
            installments = new object[]
            {
                Cuota(1, "2026-11-05", "PastDue", 1_000_000m, 200_000m, 30_000m, 20_000m, 10_000m,
                    new Dictionary<string, decimal> { ["Principal"] = 1_000_000m, ["CurrentInterest"] = 200_000m, ["DefaultInterest"] = 150_000m, ["Insurance"] = 30_000m,
                        ["Administration"] = 20_000m, ["CollectionFee"] = 10_000m }),
                Cuota(2, "2027-01-05", "Upcoming", 1_100_000m, 180_000m, 30_000m, 20_000m, 0m, null),
            },
            admittedModalities = new[] { 1, 2, 3, 7 }, allowsSpecificInstallmentOutOfOrder = false, notices = Array.Empty<string>(),
        };
        await AbrirAsync(3);
        await EnLineaAsync(2);
        await FotoAsync("lineas-con-miles-de-millones");
        await Boton(2, "≡", Persona).ClickAsync();
        await (await DialogoAbiertoAsync("≡ en la persona de la línea 2")).Locator("button", new() { HasText = "Ver cuotas" }).ClickAsync();
        await FotoAsync("estado-de-cuenta-con-rubros");
        await CerrarConEscAsync("el estado de cuenta");

        // ---- El pie: tres cifras enteras, sin símbolo, que no se tocan ----
        var pie = Contenido.Locator(".pie-de-la-nota");
        await Expect(pie).ToContainTextAsync("9.876.543.210,55");
        await Expect(pie).ToContainTextAsync("9.012.345.667,89");
        await Expect(pie).ToContainTextAsync("864.197.542,66");
        await Expect(pie).Not.ToContainTextAsync("$");
        await Expect(pie).Not.ToContainTextAsync("COP");
        var montadas = await pie.EvaluateAsync<string>("""
            el => {
              const cifras = [...el.querySelectorAll('.cifra-del-pie')].map(c => c.getBoundingClientRect());
              for (let i = 0; i < cifras.length; i++)
                for (let j = i + 1; j < cifras.length; j++)
                  if (cifras[i].right > cifras[j].left && cifras[j].right > cifras[i].left && cifras[i].bottom > cifras[j].top && cifras[j].bottom > cifras[i].top)
                    return `las cifras ${i + 1} y ${j + 1} se montan`;
              const cortada = [...el.querySelectorAll('.cifra-del-pie')].find(c => c.scrollWidth > c.clientWidth + 1);
              return cifras.length < 3 ? 'faltan cifras' : cortada ? `«${cortada.textContent}» no cabe` : '';
            }
            """);
        montadas.Should().BeEmpty("el pie muestra cada total entero y aparte");

        // ---- Los botones de la línea y la persona completa, a 1366 px ----
        await SeVeAsync(Boton(2, "×"), "× de quitar la línea");
        await SeVeAsync(Boton(2, "⧉"), "⧉ de duplicar la línea");
        await SeVeAsync(Boton(2, "≡", Persona), "≡ de la persona");
        await Expect(Celda(2, Persona)).ToContainTextAsync(PilotoDelComprobante.NombreDeDos);
        await SeVeAsync(Celda(2, Debito).Locator("input"), "el débito");
        await SeVeAsync(Celda(2, Credito).Locator("input"), "el crédito");

        // ---- El estado de cuenta: sin «COP», todos los rubros, y lo marcado es el valor ----
        await Boton(2, "≡", Persona).ClickAsync();
        var estado = await DialogoAbiertoAsync("≡ en la persona de la línea 2");
        await Expect(estado).ToContainTextAsync("2.345.678.901,23");
        await Expect(estado).Not.ToContainTextAsync("COP");
        await estado.Locator("button", new() { HasText = "Ver cuotas" }).ClickAsync();
        foreach (var rubro in (string[])["Capital", "Interés corriente", "Interés de mora", "Seguro", "Administración", "Otros"])
            await Expect(estado.Locator("th", new() { HasText = rubro }).First).ToBeVisibleAsync();
        await Expect(estado).ToContainTextAsync("prelación");
        await estado.Locator("label", new() { HasText = "Capital" }).First.ClickAsync();
        await Expect(estado.Locator(".suma-de-lo-marcado")).ToContainTextAsync("410.000");
        await estado.Locator("button", new() { HasText = "Usar lo marcado" }).ClickAsync();
        await Expect(Dialogo).ToHaveCountAsync(0);
        await Expect(Celda(2, Credito).Locator("input")).ToHaveValueAsync(new Regex(@"^410[.,]?000$"));

        SinErrores();
    }

    /// <summary>Con <c>CAPTURAS_A_MANO</c> (una carpeta), guarda cómo se ve la pantalla para revisarla a mano; sin ella no hace nada.</summary>
    private async Task FotoAsync(string nombre)
    {
        if (Environment.GetEnvironmentVariable("CAPTURAS_A_MANO") is not { Length: > 0 } carpeta) return;
        Directory.CreateDirectory(carpeta);
        await Pagina.ScreenshotAsync(new() { Path = Path.Combine(carpeta, $"{nombre}.png"), FullPage = true });
    }

    private static object Cuota(int numero, string vence, string estado, decimal capital, decimal interes, decimal seguro, decimal administracion, decimal otros,
        Dictionary<string, decimal>? debe) => new
    {
        number = numero, dueDate = vence, status = estado, principal = capital, interest = interes, insurance = seguro, other = otros,
        total = capital + interes + seguro + administracion + otros, owed = debe?.Values.Sum() ?? capital + interes + seguro + administracion + otros,
        advanceApplied = 0m, valueToAnticipate = estado == "Upcoming" ? capital + interes + seguro + administracion : 0m, administration = administracion, owedByConcept = debe,
    };

    // -------------------------------------------------------------------------------------------------------- pasos --

    private async Task AbrirAsync(int lineas = 4)
    {
        var coop = await PilotoDelComprobante.PrepararAsync(Producto);
        await EntrarAsync(coop.Administrador);
        await SimularAsync(coop);
        await IrAsync($"/cartera/ajustes/{Nota}");
        await Expect(Lineas).ToHaveCountAsync(lineas);
    }

    /// <summary>El cursor en el «Detalle» de la línea, con su medio renglón ya debajo.</summary>
    private async Task EnLineaAsync(int linea)
    {
        await DetalleDe(linea).FocusAsync();
        await CursorEnLineaAsync(linea, Detalle, $"foco en la línea {linea}");
        await Expect(Lineas.Nth(linea - 1)).ToHaveClassAsync(new Regex("linea-activa"));
        await Expect(Contenido.Locator($"#fila-ajuste-{linea - 1} + tr.fila-de-saldos")).ToHaveCountAsync(1);
    }

    private async Task ValorEnAsync(int linea, int columna, string cifras)
    {
        await Celda(linea, columna).Locator("input").FocusAsync();
        await CursorEnLineaAsync(linea, columna, "foco en el valor");
        await TeclaAsync("Control+a");
        await DigitarValorAsync(cifras, $"valor de la línea {linea}");
    }

    /// <summary>Se ve: cabe entero en la grilla (que no se desplaza de lado) y su letra no es del color del fondo.</summary>
    private static async Task SeVeAsync(ILocator elemento, string cual)
    {
        var falta = await elemento.EvaluateAsync<string>("""
            el => {
              const caja = el.getBoundingClientRect(), grilla = el.closest('.lineas-de-la-nota').getBoundingClientRect();
              if (caja.right > grilla.right + 0.5) return `se corta: termina en ${caja.right} y la grilla en ${grilla.right}`;
              const pinceles = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
              const luz = color => {
                pinceles.fillStyle = '#fff'; pinceles.fillRect(0, 0, 1, 1); pinceles.fillStyle = color; pinceles.fillRect(0, 0, 1, 1);
                const [r, g, b] = [...pinceles.getImageData(0, 0, 1, 1).data].map(v => (v /= 255) <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4);
                return 0.2126 * r + 0.7152 * g + 0.0722 * b;
              };
              let fondo = el;
              while (fondo && getComputedStyle(fondo).backgroundColor === 'rgba(0, 0, 0, 0)') fondo = fondo.parentElement;
              const [a, b] = [luz(getComputedStyle(el).color), luz(fondo ? getComputedStyle(fondo).backgroundColor : '#fff')];
              const contraste = (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
              return contraste < 4.5 ? `no se distingue del fondo: contraste ${contraste.toFixed(1)}` : '';
            }
            """);
        falta.Should().BeEmpty($"{cual} tiene que verse");
    }

    /// <summary>Presiona el ratón sobre el botón y no lo suelta; espera a que pase <paramref name="alPresionar"/> y la pantalla se pinte.</summary>
    private async Task PresionarAsync(ILocator boton, Func<bool>? alPresionar = null)
    {
        await Expect(MedioRenglon).Not.ToContainTextAsync("Consultando saldos"); // al llegar cambian el alto del renglón
        await boton.HoverAsync();
        await Pagina.Mouse.DownAsync();
        for (var i = 0; alPresionar is not null && !alPresionar(); i++)
        {
            if (i > 100) throw new Xunit.Sdk.XunitException("La línea no se validó al presionar el botón de otra.");
            await Task.Delay(50);
        }
        await Task.Delay(400);
    }

    private bool Validada(string valor)
    {
        lock (_pedidos) return _pedidos.Any(p => p.Ruta.EndsWith("/lines/validate") && (decimal)p.Cuerpo!["amount"]! == decimal.Parse(valor));
    }

    private async Task DetallesAsync(params string[] esperados)
    {
        await Expect(Lineas).ToHaveCountAsync(esperados.Length);
        for (var i = 0; i < esperados.Length; i++) await Expect(DetalleDe(i + 1)).ToHaveValueAsync(esperados[i]);
    }

    /// <summary>El cursor que ya llegó a su campo sigue ahí pasado un segundo: el diálogo termina de cerrarse 400 ms después de elegir.</summary>
    private async Task ElCursorSigueAsync(string ventana)
    {
        await Pagina.EvaluateAsync("() => { window.__cursor = document.activeElement; }");
        await Task.Delay(1100);
        (await Pagina.EvaluateAsync<bool>("() => document.activeElement === window.__cursor")).Should()
            .BeTrue($"un segundo después de cerrar la ventana de {ventana} el cursor sigue en su campo, y está en «{await Teclado.FocoAsync(Pagina)}»");
    }

    // --------------------------------------------------------------------------------------------- la nota simulada --

    private JsonNode Ultimo(string metodo, string ruta)
    {
        lock (_pedidos) return _pedidos.Last(p => p.Metodo == metodo && Regex.IsMatch(p.Ruta, ruta)).Cuerpo!;
    }

    private async Task SimularAsync(PilotoDelComprobante coop)
    {
        // Ningún rol integrado trae los permisos de las notas: se suman a los del administrador.
        await Pagina.RouteAsync(new Regex("/api/admin/permissions/mine$"), async ruta =>
        {
            var real = await ruta.FetchAsync();
            var permisos = JsonNode.Parse(await real.TextAsync())!;
            foreach (var p in (string[])["Read", "Register", "Import"]) permisos["permissions"]!.AsArray().Add($"Lending.Adjustments.{p}");
            await ruta.FulfillAsync(new() { Response = real, Body = permisos.ToJsonString() });
        });
        object[] lineas = _lineasDeLaNota?.Invoke(coop) ??
        [
            Linea(1, coop.Uno, PilotoDelComprobante.DocumentoDeUno, PilotoDelComprobante.NombreDeUno, "Debit", 100_000m, Puente, "uno"),
            Linea(2, coop.Dos, PilotoDelComprobante.DocumentoDeDos, PilotoDelComprobante.NombreDeDos, "Credit", 40_000m, Cartera, "dos"),
            Linea(3, coop.Uno, PilotoDelComprobante.DocumentoDeUno, PilotoDelComprobante.NombreDeUno, "Credit", 60_000m, Puente, "tres"),
            Linea(4, coop.Dos, PilotoDelComprobante.DocumentoDeDos, PilotoDelComprobante.NombreDeDos, "Debit", 5_000m, Puente, "cuatro"),
        ];
        await Pagina.RouteAsync(new Regex(@"/api/lending/adjustments(/|\?|$)"), async ruta =>
        {
            var url = new Uri(ruta.Request.Url);
            var camino = url.AbsolutePath["/api/lending/adjustments".Length..];
            if (ruta.Request.Method == "OPTIONS") { await ruta.FallbackAsync(); return; }
            var cuerpo = ruta.Request.PostData is { Length: > 0 } texto ? JsonNode.Parse(texto) : null;
            object respuesta = camino switch
            {
                "/reasons" => Array.Empty<object>(),
                "/accounts" => new[] { Puente, Cartera },
                "/accounting/cross-types" => new object[] { new { publicId = Guid.NewGuid(), code = "FV", name = "Factura de venta", isActive = true, isSeeded = true } },
                "/accounting/entry-balances" => new { accountCode = CodigoDe(url), accountName = "", nature = "Debit", date = "2026-12-16", account = 420_000m, thirdParty = 300_000m },
                "/accounting/entry-balances/third-parties" => new
                {
                    pageNumber = 1, pageSize = 10, totalCount = 2, totalPages = 1,
                    items = new object[]
                    {
                        new { personPublicId = coop.Uno, taxId = PilotoDelComprobante.DocumentoDeUno, name = PilotoDelComprobante.NombreDeUno, balance = 300_000m, lastMovement = "2026-12-01" },
                        new { personPublicId = coop.Dos, taxId = PilotoDelComprobante.DocumentoDeDos, name = PilotoDelComprobante.NombreDeDos, balance = 120_000m, lastMovement = "2026-12-01" },
                    },
                },
                "/accounting/entry-balances/cross-documents" => new object[]
                {
                    new { type = "FV", typeName = "Factura de venta", number = "900", balance = 300_000m, firstMovement = "2026-12-01", lastMovement = "2026-12-01" },
                },
                _ when camino.EndsWith("/options") => new
                {
                    personPublicId = camino.Split('/')[2], products = _productos, name = "PERSONA",
                    document = camino.Contains(coop.Dos.ToString()) ? PilotoDelComprobante.DocumentoDeDos : PilotoDelComprobante.DocumentoDeUno,
                },
                _ when camino.EndsWith("/lines/validate") => await _validar(cuerpo!),
                _ when camino.Contains("/loans/") && _detalleDelCredito is not null => _detalleDelCredito,
                _ => LaNota(lineas),
            };
            await ruta.FulfillAsync(new() { ContentType = "application/json", Body = JsonSerializer.Serialize(respuesta) });
            lock (_pedidos) _pedidos.Add((ruta.Request.Method, camino, cuerpo));
        });
    }

    private static string CodigoDe(Uri url) =>
        url.Query.Contains(JsonSerializer.SerializeToNode(Cartera)!["publicId"]!.GetValue<string>()) ? PilotoDelComprobante.Cartera : ContabilidadE2E.CajaNorte;

    private static object Cuenta(Guid id, string codigo, string nombre, bool exigeTerceroYCruce) => new
    {
        publicId = id, code = codigo, name = nombre, requiresThirdParty = exigeTerceroYCruce, requiresCrossDocument = exigeTerceroYCruce, requiresCostCenter = false,
        nature = "Debit", requiresBranch = false, requiresTaxBase = false,
    };

    private static object Problema(string mensaje) => new { field = "amount", code = "Prueba", message = mensaje, blocking = false };

    private static object Linea(int orden, Guid persona, string documento, string nombre, string operacion, decimal valor, object cuenta, string detalle)
    {
        var c = JsonSerializer.SerializeToNode(cuenta)!;
        return new
        {
            ordinal = orden, personPublicId = persona, personDocument = documento, personName = nombre, kind = "LedgerAccount", operation = operacion, side = operacion, amount = valor,
            accountPublicId = (string?)c["publicId"], accountCode = (string?)c["code"], accountName = (string?)c["name"], detail = detalle, accountRules = cuenta,
        };
    }

    private static object LaNota(object[] lineas) => new
    {
        publicId = Nota, number = "AJ-1", status = "Draft", valueDate = "2026-12-16", branchPublicId = Guid.NewGuid(), branchName = "Principal", description = "Cruce de saldos",
        totalAmount = 100_000m, lineCount = lineas.Length, preparedBy = "Prueba", createdAt = DateTime.UtcNow, lines = lineas,
        actions = new { canEdit = true, canReview = true, canSubmit = false, canApprove = false, canWithdraw = false, canVoid = false, canDiscard = true },
    };
}
