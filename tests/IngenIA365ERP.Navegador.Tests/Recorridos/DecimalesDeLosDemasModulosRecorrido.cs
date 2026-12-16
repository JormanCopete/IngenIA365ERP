using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Los 18 valores con decimales de Contabilidad, Asociados, Maestros, Débito, Canal digital y Ahorros. Como en Recaudo, se comprueba la
/// pantalla hasta la petición: lo que se guarda no llega al servidor, así que no cambia la cooperativa que comparte con los demás.
/// <para>
/// Falta el mínimo del pago parcial (/canal/conceptos): esa página no abre porque <c>CanalAdminClient</c> no está registrado en los hosts.
/// </para>
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class DecimalesDeLosDemasModulosRecorrido(ProductoCompleto producto, ITestOutputHelper salida)
    : RecorridoDeDecimales(producto, salida, "decimales-demas")
{
    private const string FormatoGuardado =
        """{"taxYear":2026,"formatCode":"9999","formatVersion":1,"name":"Formato del recorrido","applies":true,"origin":"Custom","minorAmountsTaxId":"222222222","concepts":[]}""";

    private static readonly Guid Uno = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Dos = new("22222222-2222-2222-2222-222222222222");

    [Fact]
    public async Task Contabilidad()
    {
        await PrepararAsync();

        // ---- Activos: costo, valor residual y acumulada al entrar ----
        var cuenta = new { publicId = Uno, code = "15240501", name = "Muebles" };
        var activo = new
        {
            publicId = Uno, code = "ACTX", name = "Activo del recorrido", kind = "Asset", status = "Active", assetAccount = cuenta, accumulatedAccount = cuenta, expenseAccount = cuenta,
            branchPublicId = Dos, branchName = "Principal", purchaseDate = "2026-01-01", cost = 9000m, residualValue = 0m, lifeMonths = 12, startDate = "2026-01-01",
            openingAccumulated = 0m, openingElapsedMonths = 0, accumulated = 0m, netBookValue = 9000m, remainingMonths = 12, hasPostedInstallments = false,
        };
        await PonerAsync("/api/accounting/assets", new[] { activo });
        await PonerAsync($"/api/accounting/assets/{Uno}", new { asset = activo, installments = Array.Empty<object>(), projection = Array.Empty<object>() });
        await PonerAsync("/api/accounting/accounts/search", new[] { new { publicId = Uno, code = cuenta.code, name = cuenta.name, nature = "D" } });
        await IrAsync("/contabilidad/activos");
        await FilaAsync("ACTX", "td");
        await DialogoAbiertoAsync("La ficha del activo");
        await BotonAsync(Dialogo, "Corregir");
        await Expect(Dialogo).ToContainTextAsync("Corregir activo");
        await Task.Delay(500);
        await ComprobarAsync("Activos, costo", CampoExacto("Costo"), 2);
        await ComprobarAsync("Activos, valor residual", CampoExacto("Valor residual"), 2);
        await ComprobarAsync("Activos, acumulada al entrar", CampoExacto("Acumulada al entrar"), 2);
        await NoGuardaSinEntenderAsync(CampoExacto("Costo"), "50.000", () => BotonAsync(Dialogo, "Guardar"), "/api/accounting/assets/");
        await EnviaAsync("Guardar", "/api/accounting/assets/", ("cost", 1.5m), ("residualValue", 1.5m), ("openingAccumulated", 1.5m));

        // ---- Configuración: la tolerancia ----
        await IrAsync("/contabilidad/configuracion");
        var tolerancia = Campo(Contenido, "Tolerancia en pesos");
        await ComprobarAsync("Configuración contable, tolerancia", tolerancia, 2);
        await NoGuardaSinEntenderAsync(tolerancia, "50.000", () => BotonAsync(Contenido, "Guardar cambios"), "/api/accounting/setup");
        await EnviaAsync(() => BotonAsync(Contenido, "Guardar cambios"), "/api/accounting/setup", ("taxTolerance", 1.5m));

        // ---- Exógena: la cuantía mínima ----
        await IrAsync("/contabilidad/exogena");
        await AbrirAsync("Nuevo formato");
        await Dialogo.Locator("label.campo", new() { HasText = "Código *" }).Locator("input").First.FillAsync("9999");
        await Dialogo.Locator("label.campo", new() { HasText = "Nombre *" }).Locator("input").First.FillAsync("Formato del recorrido");
        await Dialogo.Locator("label.campo", new() { HasText = "Elemento de cada fila" }).Locator("input").First.FillAsync("fila");
        await TeclaAsync("Tab");
        await Dialogo.Locator("table input").First.FillAsync("valor");
        await TeclaAsync("Tab");
        await ComprobarAsync("Exógena, cuantía mínima", Campo("Cuantía mínima"), 2);
        await NoGuardaSinEntenderAsync(Campo("Cuantía mínima"), "50.000", () => BotonAsync(Dialogo, "Guardar"), "/api/accounting/exogenous");
        await EnviaAsync("Guardar", "/api/accounting/exogenous", ("minAmount", 1.5m));

        // ---- Plan de cuentas: la tarifa de una cuenta de impuesto ----
        await PonerAsync("/api/accounting/accounts/tree", new[]
        {
            new { publicId = Uno, code = "24080101", name = "Cuenta del recorrido", level = 6, nature = "C", isMovement = true, isActive = true, origin = "Company" },
        });
        await PonerAsync($"/api/accounting/accounts/{Uno}", new
        {
            publicId = Uno, code = "24080101", name = "Cuenta del recorrido", level = 6, nature = "C", isMovement = true, isActive = true, origin = "Company", locked = false,
            enabledModules = new[] { "CNT" }, references = Array.Empty<object>(), tax = new { kind = "Vat", requiresTaxBase = false, rates = Array.Empty<object>() },
        });
        await IrAsync("/contabilidad/plan-de-cuentas");
        await Contenido.Locator(".arbol-fila", new() { HasText = "24080101" }).First.ClickAsync();
        await AbrirAsync("Editar");
        var tarifa = Campo("Tarifa %");
        await ComprobarAsync("Cuenta de impuesto, tarifa", tarifa, 4, maximo: true);
        await EscribirAsync(tarifa, "101");
        await MotivoAsync(tarifa, "El valor máximo es 100.");
        await BotonAsync(Dialogo, "Agregar tarifa");
        await SeDetuvoAsync(tarifa, "agregar la tarifa con «101»");
        await EscribirAsync(tarifa, "1.5");
        await Dialogo.Locator(".e-date-wrapper input").First.FillAsync("2026-01-01");
        await TeclaAsync("Tab");
        await BotonAsync(Dialogo, "Agregar tarifa");
        await Expect(Dialogo.Locator("table")).ToContainTextAsync("1,50 %");
        await EnviaAsync("Guardar", "/api/accounting/accounts", ("rate", 0.015m));

        SinErrores();
    }

    [Fact]
    public async Task Asociados_maestros_debito_y_ahorros()
    {
        var coop = await PrepararAsync();

        // ---- Registro de asociados: cinco valores en tres pestañas ----
        await IrAsync("/asociados/registro");
        await FilaAsync(coop.DocumentoDelAsociado, "button[title='Editar'], button:has(.e-edit)");
        await DialogoAbiertoAsync("Editar asociado");
        await Task.Delay(500);
        await PestanaAsync("Afiliación");
        await ComprobarAsync("Asociado, tasa de aporte", Campo("Tasa de aporte"), 2, maximo: true);
        await ComprobarAsync("Asociado, aporte comprometido", Campo("Aporte comprometido"), 2);
        await EscribirAsync(Campo("Aporte comprometido"), "50.000");
        await PestanaAsync("Cónyuge");
        await SeDetuvoAsync(Campo("Aporte comprometido"), "cambiar de pestaña");
        await NoGuardaSinEntenderAsync(Campo("Aporte comprometido"), "50.000", () => BotonAsync(Dialogo, "Guardar cambios"), "/api/core/associates/");
        await PestanaAsync("Empleo");
        await ComprobarAsync("Asociado, salario", CampoExacto("Salario"), 2);
        await ComprobarAsync("Asociado, cesantías", CampoExacto("Cesantías"), 2);
        await PestanaAsync("Cónyuge");
        await ComprobarAsync("Asociado, salario del cónyuge", Campo("Salario del cónyuge"), 2);
        await EnviaAsync("Guardar cambios", "/api/core/associates/", ("contributionRate", 1.5m), ("contributionPledged", 1.5m), ("externalSalary", 1.5m), ("externalSeverance", 1.5m),
            ("spouseSalary", 1.5m));

        // ---- Bancos y convenios ----
        await IrAsync("/maestros/bancos");
        await Contenido.Locator("button:has(.e-edit)").First.ClickAsync();
        await DialogoAbiertoAsync("Editar el banco");
        await Task.Delay(300);
        await ComprobarAsync("Bancos, tasa GMF", Campo("Tasa GMF"), 4, maximo: true);
        await NoGuardaSinEntenderAsync(Campo("Tasa GMF"), "101", () => BotonAsync(Dialogo, "Guardar"), "/api/core/banks");
        await EnviaAsync("Guardar", "/api/core/banks/", ("financialTaxRate", 1.5m));

        await IrAsync("/maestros/convenios");
        await Contenido.Locator("button:has(.e-plus)").First.ClickAsync();
        await DialogoAbiertoAsync("Nuevo convenio");
        await Task.Delay(300);
        await ComprobarAsync("Convenios, porcentaje máximo", Campo("% Maximo Descuento"), 2, maximo: true);
        await ComprobarAsync("Convenios, monto máximo", Campo("Monto Maximo"), 2);
        await NoGuardaSinEntenderAsync(Campo("Monto Maximo"), "50.000", () => BotonAsync(Dialogo, "Guardar"), "/api/core/agreements");
        await EnviaAsync("Guardar", "/api/core/agreements", ("maxDiscountPercentage", 1.5m), ("maxDiscountAmount", 1.5m));

        // ---- Parámetros diarios de la tarjeta débito ----
        await IrAsync("/debito/parametros-diarios");
        await Contenido.Locator("button:has(.e-plus)").First.ClickAsync();
        await DialogoAbiertoAsync("Nuevo parámetro diario");
        await Task.Delay(300);
        await ComprobarAsync("Débito, comisión de red", CampoExacto("Comision de Red"), 2);
        await ComprobarAsync("Débito, otra comisión", CampoExacto("Otra Comision"), 2);
        await NoGuardaSinEntenderAsync(CampoExacto("Otra Comision"), "50.000", () => BotonAsync(Dialogo, "Guardar"), "/api/debit/daily-parameters");
        await EnviaAsync("Guardar", "/api/debit/daily-parameters", ("networkCommission", 1.5m), ("otherNetworkCommission", 1.5m));

        // ---- Ahorro contractual: la cuota ----
        await PonerAsync("/api/lending/lines", new[] { new { publicId = Uno, code = "AHCX", name = "Ahorro del recorrido", nature = 2, depositClass = 2, status = 2 } });
        await PonerAsync($"/api/lending/lines/{Uno}", new { publicId = Uno, code = "AHCX", name = "Ahorro del recorrido", nature = 2, status = 2 });
        await IrAsync("/cartera/ahorros");
        await AbrirAsync("Abrir cuenta");
        await ListaAsync();
        await ElegirPersonaAsync(Dialogo, coop.DocumentoDelAsociado);
        await Dialogo.Locator("select:has(option:has-text('Elija la línea'))").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        if (await Dialogo.Locator("select:has(option:has-text('Elija la oficina'))").InputValueAsync() is "")
            await Dialogo.Locator("select:has(option:has-text('Elija la oficina'))").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await ListaAsync();
        await ComprobarAsync("Ahorro contractual, cuota", CampoExacto("Cuota"), 2);
        await Dialogo.Locator("label.campo", new() { HasText = "Plazo en meses" }).Locator("input.e-numerictextbox").First.FillAsync("12");
        await TeclaAsync("Tab");
        await NoGuardaSinEntenderAsync(CampoExacto("Cuota"), "50.000", () => BotonAsync(Dialogo, "Abrir cuenta"), "/api/lending/accounts");
        await EnviaAsync("Abrir cuenta", "/api/lending/accounts", ("installment", 1.5m));

        SinErrores();
    }

    // ------------------------------------------------------------------------------------------ ayudantes --

    private Task PestanaAsync(string texto) => Dialogo.Locator(".e-tab-header .e-toolbar-item", new() { HasText = texto }).First.ClickAsync();

    private async Task<PilotoDeCartera> PrepararAsync()
    {
        var coop = await PilotoDeCartera.DeLaCajaAsync(Producto);
        await EntrarAsync(coop.Administrador);
        await NoGuardarAsync("accounting|core|debit|lending", ruta =>
            ruta.EndsWith("/accounts", StringComparison.Ordinal) ? "null" : ruta.Contains("/exogenous", StringComparison.Ordinal) ? FormatoGuardado : "{}");
        return coop;
    }
}
