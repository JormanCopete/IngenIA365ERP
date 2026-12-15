using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using IngenIA365ERP.API.IntegrationTests.Payroll;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Los valores con decimales de Nómina se leen con la regla del dueño (2026-12-15): el punto es siempre decimal. Hasta ese día usaban el
/// campo numérico de Syncfusion, que se salta el punto: «1.5» quedaba en 15, sin aviso. En cada campo se escribe «1.5», «1500», «1,5» y
/// «50.000», y en cada formulario se comprueba lo que sale hacia el servidor y que con algo sin entender no se guarda.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class DecimalesDeNominaRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "decimales-nomina")
{
    private static int _sufijo = 500;

    private ILocator Contenido => Pagina.Locator(".erp-content");

    [Fact]
    public async Task Catalogos_y_parametros()
    {
        await EntrarConNominaAsync();

        await IrAsync("/nomina/arl");
        await AbrirAsync("Nuevo");
        await CodigoYNombreAsync("R1", "Nombre *", "ARL del recorrido");
        await ComprobarAsync("ARL, factor", Campo("Factor"), 4);
        await NoGuardaSinEntenderAsync(Campo("Factor"), "1,23456", "Guardar", "/api/payroll/work-risk");
        await EnviaAsync("Guardar", "/api/payroll/work-risk", ("factor", 1.5m));

        await IrAsync("/nomina/arl-tarifas");
        // Se edita una de las cinco clases que trae la semilla: crear otra con el mismo número responde 500 (fallo anterior a este recorrido).
        await ListaAsync();
        await Contenido.Locator(".e-row button:has(.e-edit)").First.ClickAsync();
        await DialogoAbiertoAsync("Editar clase ARL");
        await Task.Delay(300);
        await ComprobarAsync("Clases ARL, tarifa", Campo("Tarifa (%)"), 3);
        await EnviaAsync("Guardar", "/api/payroll/work-risk-rates", ("rate", 1.5m));

        await IrAsync("/nomina/parametros-autoaportes");
        await AbrirAsync("Nuevo");
        foreach (var rotulo in new[] { "% Salud", "% Pension", "% ARL", "% CCF", "% SENA", "% ICBF" }) await ComprobarAsync($"Autoaportes, {rotulo}", Campo(rotulo), 3);
        await ComprobarAsync("Autoaportes, salario mínimo", Campo("Salario Minimo"), 2);
        await EnviaAsync("Guardar", "/api/payroll/auto-contribution-params", ("healthRate", 1.5m), ("icbfRate", 1.5m), ("minimumWage", 1.5m));

        await IrAsync("/nomina/parametros-retencion");
        await AbrirAsync("Nuevo tramo");
        await Dialogo.Locator("select").First.SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await ComprobarAsync("Retención, tarifa", Campo("Tarifa marginal (%)"), 2, maximo: true);
        await EnviaAsync("Guardar", "/api/payroll/withholding-parameters", ("rate", 1.5m));

        await IrAsync("/nomina/conceptos");
        await AbrirAsync("Nuevo concepto");
        var forma = Dialogo.Locator("select:has(option[value='FixedAmount'])").First;
        await ComprobarAsync("Concepto, valor fijo", Campo("Valor fijo"), 2);
        await ComprobarAsync("Concepto, tope de cantidad", Campo("Tope de cantidad"), 2);
        await ComprobarAsync("Concepto, tope de valor", Campo("Tope de valor"), 2);
        await forma.SelectOptionAsync("PercentOfBase");
        await ComprobarAsync("Concepto, porcentaje", Campo("Porcentaje fijo (%)"), 4, maximo: true);
        await forma.SelectOptionAsync("CompositeOfConcepts");
        await ComprobarAsync("Concepto, porcentaje sobre la suma", Campo("Porcentaje sobre la suma"), 4, maximo: true);
        await forma.SelectOptionAsync("QuantityTimesUnit");
        await ComprobarAsync("Concepto, factor", Campo("Factor de recargo"), 4);

        await IrAsync("/nomina/parametros-legales");
        await AbrirAsync("Nuevo parámetro");
        var tipo = Dialogo.Locator("select:has(option[value='RangeTable'])");
        await TextoAsync("Código (", "PRUEBA_DECIMALES");
        await TextoAsync("Nombre *", "Parámetro del recorrido");
        await TextoAsync("Norma que lo fija", "Recorrido");
        await ComprobarAsync("Parámetro legal, valor", CampoExacto("Valor"), 2);
        await tipo.SelectOptionAsync("Percent");
        await ComprobarAsync("Parámetro legal, porcentaje", CampoExacto("Porcentaje"), 4);
        await tipo.SelectOptionAsync("RangeTable");
        await BotonAsync(Dialogo, "Agregar tramo");
        var celdas = Dialogo.Locator(".tabla-de-rangos tbody tr").First.Locator("input.campo-valor");
        for (var i = 0; i < 4; i++) await ComprobarAsync($"Tabla de rangos en pesos, columna {i + 1}", celdas.Nth(i), i == 2 ? 3 : 2);
        await tipo.SelectOptionAsync("Amount");
        await EnviaAsync("Guardar vigencia", "/api/payroll/legal-parameters", ("value", 1.5m));

        SinErrores();
    }

    [Fact]
    public async Task Empleados_novedades_saldos_vacaciones_y_definitiva()
    {
        var token = await EntrarConNominaAsync();
        var (empleado, documento, corrida) = await SembrarAsync(token);

        // ---- La ficha y la edición del empleado ----
        await IrAsync($"/nomina/empleados/{empleado}");
        await PestanaAsync("Datos Laborales");
        var salario = Contenido.Locator(".campo:has(> label:has-text('Salario Base'))").Locator("input.campo-valor").First;
        await ComprobarAsync("Ficha, salario", salario, 2);
        // Syncfusion quita el campo al cambiar de pestaña: con algo por corregir no se cambia, o se guardaría el salario anterior.
        await EscribirAsync(salario, "950.000");
        await PestanaAsync("Datos Personales");
        await SeDetuvoAsync(salario, "cambiar de pestaña");
        await NoSaleAsync(() => Contenido.Locator("button:has(.e-save)").First.ClickAsync(), "/api/payroll/employees");
        await SeDetuvoAsync(salario, "guardar la ficha");
        await Expect(salario).ToHaveValueAsync("950.000", new() { Timeout = 5_000 });
        await EscribirAsync(salario, "1500000.5");
        await EnviaAsync(() => Contenido.Locator("button:has(.e-save)").First.ClickAsync(), "/api/payroll/employees", ("baseSalary", 1_500_000.5m));
        await ListaAsync();

        await PestanaAsync("Retención y plan");
        await ListaAsync();
        await Contenido.Locator("select:has(option[value='2'])").First.SelectOptionAsync("2");
        await BotonAsync(Contenido, "Agregar porcentaje");
        await ComprobarAsync("Retención, porcentaje", Contenido.Locator("table.data-grid").First.Locator("input.campo-valor").First, 3, maximo: true);
        await BotonAsync(Contenido, "Agregar deducción");
        var deduccion = Contenido.Locator("table.data-grid").Nth(1).Locator("tbody input.campo-valor");
        await ComprobarAsync("Deducción, valor mensual", deduccion.Nth(0), 2);
        await ComprobarAsync("Deducción, porcentaje", deduccion.Nth(1), 2, maximo: true);
        await EnviaAsync(() => BotonAsync(Contenido, "Guardar retención"), "/api/payroll/employees", ("ratePercent", 1.5m), ("monthlyAmount", 1.5m), ("percent", 1.5m));

        await IrAsync("/nomina/empleados");
        await Contenido.Locator(".e-row", new() { HasText = documento }).Locator("button:has(.e-edit)").First.ClickAsync();
        await ListaAsync();
        await Dialogo.Locator(".e-toolbar-item", new() { HasText = "Datos laborales" }).ClickAsync();
        await ComprobarAsync("Empleados, salario", Dialogo.Locator(".campo:has(> label:has-text('Salario base'))").Locator("input.campo-valor").First, 2);

        // ---- Probar en seco un concepto ----
        await IrAsync("/nomina/conceptos");
        await FilaAsync("HEX_NOCTURNA", "button:has(.e-play)");
        await DialogoAbiertoAsync("Probar en seco");
        await ElegirEmpleadoAsync(documento);
        await Dialogo.Locator("label.campo", new() { HasText = "Período" }).Locator("select").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await ComprobarAsync("Prueba en seco, cantidad", CampoExacto("Cantidad"), 2);
        await ComprobarAsync("Prueba en seco, valor", CampoExacto("Valor"), 2);
        await EnviaAsync("Calcular", "/concept-definitions/dry-run", ("quantity", 1.5m), ("amount", 1.5m));

        // ---- Novedades ----
        await IrAsync("/nomina/novedades");
        await AbrirAsync("Nuevo");
        await ElegirConceptoAsync("HEX_NOCTURNA");
        await ComprobarAsync("Novedad, cantidad", Campo("Cantidad"), 2);
        await ElegirConceptoAsync("COMISION");
        await ComprobarAsync("Novedad, valor", CampoExacto("Valor"), 2);
        await BotonAsync(Dialogo, "Cancelar");

        await AbrirAsync("Cambio de salario");
        await ElegirEmpleadoAsync(documento);
        await ComprobarAsync("Cambio de salario", Campo("Salario nuevo"), 2);
        await TextoAsync("Motivo", "Recorrido");
        await NoGuardaSinEntenderAsync(Campo("Salario nuevo"), "950.000", "Guardar", "salary");
        await EnviaAsync("Guardar", "salary", ("newSalary", 1.5m));

        await IrAsync("/nomina/novedades");
        await AbrirAsync("Recurrentes");
        await BotonAsync(Dialogo, "Nueva recurrente");
        await Expect(Dialogo).ToContainTextAsync("Nueva novedad recurrente");
        await DialogoAbiertoAsync("Nueva recurrente");
        await ElegirEmpleadoAsync(documento);
        await Dialogo.Locator("select:has(option[value='LIBRANZA'])").First.SelectOptionAsync("LIBRANZA");
        await ComprobarAsync("Recurrente, cantidad", CampoExacto("Cantidad"), 2);
        await ComprobarAsync("Recurrente, valor", CampoExacto("Valor"), 2);
        await EnviaAsync("Guardar", "/api/payroll/recurring-novelties", ("quantity", 1.5m), ("amount", 1.5m));

        // ---- Saldos iniciales ----
        await IrAsync("/nomina/saldos-iniciales");
        await FilaAsync(documento, "button:has(.e-edit)");
        foreach (var rotulo in new[] { "Vacaciones pendientes", "Prima causada", "Cesantías causadas", "Intereses a las cesantías" }) await ComprobarAsync($"Saldos iniciales, {rotulo}", Campo(rotulo), 2);
        await EnviaAsync("Guardar saldo", "/api/payroll/benefit-balances/", ("pendingVacationDays", 1.5m), ("accruedServiceBonus", 1.5m), ("accruedSeverance", 1.5m), ("accruedSeveranceInterest", 1.5m));

        // ---- Vacaciones ----
        await IrAsync("/nomina/vacaciones");
        await FilaAsync(documento, "button[title='Ajuste con motivo'], [title='Ajuste con motivo'] button, button:has(.e-edit)");
        await ComprobarAsync("Vacaciones, ajuste", Campo("Días hábiles (con signo)"), 2);
        await EscribirAsync(Campo("Días hábiles (con signo)"), "-1.5");
        await Dialogo.Locator("textarea").First.FillAsync("Recorrido");
        await TeclaAsync("Tab");
        await EnviaAsync("Registrar ajuste", "/api/payroll/vacations/employees/", ("days", -1.5m));
        await ListaAsync();
        await FilaAsync(documento, "button:has(.e-plus)");
        await Dialogo.Locator("input[type='radio']").Nth(1).CheckAsync();
        await ComprobarAsync("Vacaciones, compensación", Campo("Días hábiles a compensar"), 2);
        await EscribirAsync(Campo("Días hábiles a compensar"), "0.25");
        await Expect(Campo("Días hábiles a compensar").Locator("xpath=..")).ToContainTextAsync("El valor mínimo es 0,5.");

        // ---- Bajar un descuento en la definitiva: pesos enteros y no más de lo propuesto ----
        await IrAsync($"/nomina/liquidacion-definitiva/{corrida}");
        await PestanaAsync("Descuentos");
        await Contenido.Locator("button:has(.e-edit)").First.ClickAsync();
        var aplicado = Campo("Valor a aplicar");
        foreach (var (escrito, motivo) in new[] { ("1.5", "En pesos no hay decimales"), ("50.000", "escriba 50000"), ("100001", "El valor máximo es 100000.") })
        {
            await EscribirAsync(aplicado, escrito);
            await Expect(aplicado.Locator("xpath=..")).ToContainTextAsync(motivo);
        }
        await EscribirAsync(aplicado, "1500");
        await Dialogo.Locator("textarea").First.FillAsync("Recorrido");
        await TeclaAsync("Tab");
        await EnviaAsync("Guardar", "/deductions/", ("applied", 1500m));

        SinErrores();
    }

    // ------------------------------------------------------------------------------------------ ayudantes --

    /// <summary>Los cuatro casos de la regla. El campo queda con 1,5, que es lo que después se busca en la petición.</summary>
    private async Task ComprobarAsync(string donde, ILocator campo, int decimales, bool maximo = false)
    {
        var unoYMedio = "1," + "5".PadRight(decimales, '0');
        await EscribirAsync(campo, "7");   // Otro campo de la pantalla puede compartir el valor: con el mismo, quedaría escrito tal cual.
        await QuedaAsync("1.5", unoYMedio, null);
        await QuedaAsync("1500", "1500", maximo ? "El valor máximo es 100." : null);
        await QuedaAsync("1,5", unoYMedio, null);
        await QuedaAsync("50.000", decimales >= 3 ? "50" : "50.000", decimales >= 3 ? null : "si son miles, escriba 50000");
        await QuedaAsync("1.5", unoYMedio, null);
        Salida.WriteLine($"{donde}: comprobado");

        async Task QuedaAsync(string escrito, string mostrado, string? motivo)
        {
            await EscribirAsync(campo, escrito);
            await Expect(campo).ToHaveValueAsync(mostrado);
            var aviso = campo.Locator("xpath=following-sibling::span[@role='alert']");
            if (motivo is null) await Expect(aviso).ToHaveCountAsync(0);
            else await Expect(aviso).ToContainTextAsync(motivo);
        }
    }

    private async Task EscribirAsync(ILocator campo, string texto)
    {
        // El campo vecino de Syncfusion termina de tomar el foco un instante después del Tab: se espera antes de volver, como una persona.
        await Task.Delay(150);
        await campo.FocusAsync();
        await Task.Delay(50);
        await Expect(campo).ToBeFocusedAsync();
        await TeclaAsync("Control+A");
        await DigitarAsync(texto, $"«{texto}»");
        await TeclaAsync("Tab");
    }

    /// <summary>Con algo sin entender, Guardar avisa, devuelve el cursor al campo y no manda nada; luego el campo queda en 1,5.</summary>
    private async Task NoGuardaSinEntenderAsync(ILocator campo, string escrito, string boton, string ruta)
    {
        await EscribirAsync(campo, escrito);
        await NoSaleAsync(() => BotonAsync(Dialogo, boton), ruta);
        await SeDetuvoAsync(campo, $"clic en «{boton}»");
        await EscribirAsync(campo, "1.5");
    }

    /// <summary>La pantalla se detuvo (valores.js) y dice el motivo que tiene el campo.</summary>
    private async Task SeDetuvoAsync(ILocator campo, string paso)
    {
        var motivo = await campo.GetAttributeAsync("data-sin-entender");
        motivo.Should().NotBeNullOrEmpty($"{paso}: el campo debe decir por qué no entiende lo escrito");
        await NoSeHizoNadaAsync(campo, motivo!, paso);
    }

    private async Task NoSaleAsync(Func<Task> accion, string ruta)
    {
        var salio = false;
        void Anotar(object? _, IRequest r) => salio |= r.Method is "POST" or "PUT" && r.Url.Contains(ruta, StringComparison.Ordinal);
        Pagina.Request += Anotar;
        await accion();
        await Task.Delay(700);
        Pagina.Request -= Anotar;
        salio.Should().BeFalse($"con un valor sin entender no se manda nada a {ruta}");
    }

    private Task EnviaAsync(string boton, string ruta, params (string Campo, decimal Valor)[] esperado) =>
        EnviaAsync(() => BotonAsync(Dialogo, boton), ruta, esperado);

    private async Task EnviaAsync(Func<Task> accion, string ruta, params (string Campo, decimal Valor)[] esperado)
    {
        var peticion = await Pagina.RunAndWaitForRequestAsync(accion, r => r.Method is "POST" or "PUT" && r.Url.Contains(ruta, StringComparison.Ordinal) && r.PostData is not null);
        var cuerpo = JsonDocument.Parse(peticion.PostData!).RootElement;
        foreach (var (campo, valor) in esperado) Buscar(cuerpo, campo).Should().Be(valor, $"«{campo}» en {peticion.Method} {ruta}");
        await ListaAsync();
    }

    private static decimal? Buscar(JsonElement e, string campo) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().Select(p =>
            string.Equals(p.Name, campo, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Number ? p.Value.GetDecimal() : Buscar(p.Value, campo)).FirstOrDefault(v => v is not null),
        JsonValueKind.Array => e.EnumerateArray().Select(i => Buscar(i, campo)).FirstOrDefault(v => v is not null),
        _ => null,
    };

    private ILocator Campo(string rotulo) => Dialogo.Locator(".campo", new() { HasText = rotulo }).Locator("input.campo-valor").First;

    private ILocator CampoExacto(string rotulo) =>
        Dialogo.Locator(".campo", new() { Has = Pagina.Locator("label", new() { HasTextRegex = new Regex($@"^\s*{Regex.Escape(rotulo)}\b") }) }).Locator("input.campo-valor").First;

    private async Task BotonAsync(ILocator donde, string texto) =>
        await donde.Locator("button", new() { HasTextRegex = new Regex($@"^\s*{Regex.Escape(texto)}\s*$") }).First.ClickAsync();

    /// <summary>Abre un diálogo y espera a que tome el cursor: lo hace un instante después de aparecer.</summary>
    private async Task AbrirAsync(string boton)
    {
        await BotonAsync(Contenido, boton);
        await DialogoAbiertoAsync(boton);
        await Task.Delay(300);
    }

    private async Task PestanaAsync(string texto) => await Contenido.Locator(".e-tab-header .e-toolbar-item", new() { HasText = texto }).First.ClickAsync();

    private async Task FilaAsync(string documento, string boton)
    {
        await ListaAsync();
        await Contenido.Locator("tr", new() { HasText = documento }).First.Locator(boton).First.ClickAsync();
        await ListaAsync();
    }

    private async Task TextoAsync(string rotulo, string valor)
    {
        await Dialogo.Locator(".e-float-input", new() { HasText = rotulo }).Locator("input, textarea").First.FillAsync(valor);
        await TeclaAsync("Tab");
    }

    private async Task CodigoYNombreAsync(string codigo, string rotulo, string nombre)
    {
        await Dialogo.Locator("input").First.FillAsync(codigo);
        await TeclaAsync("Tab");
        await ListaAsync();
        await TextoAsync(rotulo, nombre);
    }

    private async Task ElegirConceptoAsync(string codigo)
    {
        await Dialogo.Locator($"select:has(option[value='{codigo}'])").First.SelectOptionAsync(codigo);
        await ListaAsync();
    }

    private async Task ElegirEmpleadoAsync(string documento)
    {
        await Dialogo.Locator("input").First.FillAsync(documento);
        await TeclaAsync("Tab");
        await ListaAsync();
        await Dialogo.Locator(".picker-opcion, .lista-resultados button", new() { HasText = documento }).First.ClickAsync();
        await ListaAsync();
    }

    private async Task<string> EntrarConNominaAsync()
    {
        var nomina = await NominaE2E.PrepararAsync(Producto.Api);
        var usuario = await UnaVez.PorProductoAsync(Producto, "nomina:administrador", async () =>
        {
            using var http = Producto.Api.CreateClient();
            return await Ingreso.ConSegundoFactorAsync(http, nomina.TokenAdmin, NominaE2E.CorreoAdmin, NominaE2E.ClaveAdmin);
        });
        await EntrarAsync(usuario);
        return nomina.TokenAdmin;
    }

    /// <summary>Un empleado vigente y, aparte, otro con una libranza y su liquidación definitiva en borrador (propone descontar 100.000).</summary>
    private async Task<(Guid Empleado, string Documento, Guid Corrida)> SembrarAsync(string token)
    {
        using var http = Producto.Api.CreateClient();
        var (empleado, documento) = await NominaE2E.CrearEmpleadoAsync(http, token, "Decimal", 2_000_000m, new DateTime(2025, 1, 15));

        await NominaE2E.CrearPeriodoAsync(http, token, new DateTime(2026, 12, 1), new DateTime(2026, 12, 31));

        var n = Interlocked.Increment(ref _sufijo);
        var plan = await CrearAsync("/api/payroll/plans", new { code = $"DCN{n}", name = $"Decimales {n}", periodicity = "Biweekly" });
        var persona = await CrearAsync("/api/core/people", new { idType = "C", taxId = $"9100{n:00000}", firstName = "Retirado", lastName = "Decimal", email = $"retirado.{n}@coop.nomina.test", isEmployee = true });
        var eps = await CrearAsync("/api/payroll/health-insurance", new { code = $"ED{n}", name = $"EPS decimales {n}", taxId = $"8001{n:00000}", checkDigit = 1 });
        var afp = await CrearAsync("/api/payroll/pension-providers", new { code = $"AD{n}", name = $"Fondo decimales {n}", taxId = $"8002{n:00000}", checkDigit = 2 });
        var retirado = await CrearAsync("/api/payroll/employees", new
        {
            personPublicId = persona, baseSalary = 2_400_000m, contractType = 1, hireDate = new DateTime(2024, 10, 1), payrollPlanPublicId = plan,
            healthInsurancePublicId = eps, pensionProviderPublicId = afp,
        });
        var primera = await CrearAsync("/api/payroll/pay-periods", Quincena(new(2026, 8, 16), new(2026, 8, 31)));
        await CrearAsync("/api/payroll/pay-periods", Quincena(new(2026, 9, 1), new(2026, 9, 15)));
        await NominaE2E.AprobarAsync(http, token, (await NominaE2E.CalcularAsync(http, token, primera)).GetProperty("runPublicId").GetGuid());
        await CrearAsync("/api/payroll/recurring-novelties", new { employeePublicId = retirado, conceptCode = "LIBRANZA", amount = 50_000m, startDate = new DateTime(2026, 8, 16), totalInstallments = 12, notes = "Recorrido" });
        using var registro = await NominaE2E.EnviarAsync(http, token, HttpMethod.Post, "/api/payroll/settlements/terminations",
            new { employeePublicId = retirado, terminationDate = new DateOnly(2026, 9, 15), reasonCode = "DESP_SINJC", contractType = "Indefinite", notes = "Recorrido" });
        registro.StatusCode.Should().Be(HttpStatusCode.Created, await registro.Content.ReadAsStringAsync());
        return (empleado, documento, (await NominaE2E.LeerAsync(registro)).GetProperty("runPublicId").GetGuid());

        object Quincena(DateTime desde, DateTime hasta) => new { planPublicId = plan, startDate = desde, endDate = hasta, description = $"Quincena {desde:dd/MM}", statusMessage = string.Empty };

        async Task<Guid> CrearAsync(string ruta, object cuerpo)
        {
            using var resp = await NominaE2E.EnviarAsync(http, token, HttpMethod.Post, ruta, cuerpo);
            resp.StatusCode.Should().Be(HttpStatusCode.Created, $"{ruta}: «{await resp.Content.ReadAsStringAsync()}»");
            var json = await NominaE2E.LeerAsync(resp);
            return json.ValueKind == JsonValueKind.Object ? json.GetProperty("publicId").GetGuid() : json.GetGuid();
        }
    }
}
