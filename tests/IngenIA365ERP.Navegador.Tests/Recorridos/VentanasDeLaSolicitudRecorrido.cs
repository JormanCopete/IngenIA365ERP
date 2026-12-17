using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// La solicitud de crédito, lo que el recorrido de la etapa 1 (<see cref="SolicitudDeCreditoRecorrido"/>) no abre: corregir un borrador, editar una
/// radicada sin devolverla, las que no se pueden corregir, y el expediente devuelto, por decidir, en un nivel colegiado, aprobado y cerrado. Las escrituras
/// las contesta la prueba, comprobando lo que la pantalla manda. Se grabó con las pantallas sin partir (T440).
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class VentanasDeLaSolicitudRecorrido(ProductoCompleto producto, ITestOutputHelper salida)
    : RecorridoDeSolicitud(producto, salida, "ventanas-de-la-solicitud")
{
    private static readonly string Hoy = DateTime.Today.ToString("yyyy-MM-dd");

    [Fact]
    public async Task Corregir_un_borrador_manda_lo_que_tenia_y_lo_que_cambio()
    {
        var coop = await BorradorAsync();
        var proveedor = Guid.NewGuid();
        var recogido = Guid.NewGuid();
        Solicitud["parties"]!.AsArray().Add(new JsonObject
        {
            ["person"] = new JsonObject { ["personPublicId"] = Guid.NewGuid(), ["fullName"] = "Avalista de Prueba" },
            ["role"] = 3, ["order"] = 2, ["monthlyIncome"] = 3000000, ["monthlyExpenses"] = 900000, ["externalInstallments"] = 150000,
        });
        Con(new
        {
            editableGroups = Todo.Except(["Recogidas"]), insurances = new[] { "VIDA" }, policyExceptionRequested = true, policyExceptionReason = "Antigüedad",
            subsidizedPurchase = new
            {
                assetValue = 2_500_000m, supplier = new { personPublicId = proveedor, fullName = "Proveedor de Prueba" }, optionCode = "P20", optionName = "20 %",
                fraction = 0.2m, fundCode = "FONDO", fundedAmount = 500_000m, loanAmount = 2_000_000m,
            },
            payoffs = new[]
            {
                new
                {
                    kind = 1, productPublicId = recogido, number = "CR-000900", mode = 1, projectedAmount = 400_000m, projectedDate = Hoy,
                    recordedAsOf = DateTime.UtcNow, projected = true, order = 1, installmentTreatment = 1, breakdown = new { principal = 400_000m },
                },
            },
            payoffSummary = new { total = 400_000m, netToDisburse = 1_600_000m, projectedDate = Hoy, recordedAsOf = DateTime.UtcNow },
        });
        await IrAsync($"{Expediente}/corregir");
        var datos = Zona("Datos de la solicitud");
        await Expect(Contenido.Locator("h3").First).ToHaveTextAsync("Corregir la solicitud en borrador");
        await Expect(Contenido).ToContainTextAsync("La solicitud está en borrador. Puede cambiar: condiciones (monto, cuotas, fechas), línea de crédito, oficina");
        await Expect(datos).ToContainTextAsync("(no cambia: para otra persona, otra solicitud)");
        await Expect(datos).ToContainTextAsync("Proveedor de Prueba");
        await Expect(Campo(datos, "Destino")).ToHaveValueAsync("Libre inversión (e2e)");
        await Expect(Campo(datos, "Ingreso mensual")).ToHaveValueAsync(new Regex(@"^40000000(\.0+)?$"));
        var codeudores = datos.Locator("table tbody tr");
        await Expect(codeudores).ToHaveCountAsync(1);
        await Expect(codeudores.First).ToContainTextAsync("Avalista de Prueba (avalista)");
        await CapturaAsync("corregir-borrador", LoQueCambia);

        // ---- Nómina propia: el ingreso es obligatorio y lo dice ----
        await Campo(datos, "Forma de pago").SelectOptionAsync("2");
        await Expect(datos).ToContainTextAsync("Con pago por nómina propia digite el ingreso mensual neto");
        await Expect(datos).ToContainTextAsync("Ingreso mensual del solicitante *");

        // ---- Codeudores: el solicitante no entra; otra persona sí, se digita su capacidad y se puede quitar ----
        await CodeudorAsync(coop.DocumentoParaSolicitar!);
        await Expect(codeudores).ToHaveCountAsync(1);
        await datos.Locator(".persona-chip button").Last.ClickAsync();
        await CodeudorAsync(coop.DocumentoDeConsulta!);
        await Expect(codeudores).ToHaveCountAsync(2);
        await Boton(codeudores.Nth(1), "Quitar").ClickAsync();
        await Expect(codeudores).ToHaveCountAsync(1);
        await CodeudorAsync(coop.DocumentoDeConsulta!);
        await Expect(codeudores).ToHaveCountAsync(2);
        await codeudores.Nth(1).Locator("input").Nth(0).FillAsync("1800000");
        await codeudores.Nth(1).Locator("input").Nth(1).FillAsync("700000");
        await Campo(datos, "Destino").FillAsync("  Vivienda  ");
        await Campo(datos, "Abonos extraordinarios").SelectOptionAsync("2");
        await CapturaDeAsync(datos, "corregir-codeudores", LoQueCambia);

        // ---- El servidor lo rechaza: se dice qué campo y queda lo digitado. Guardar otra vez va con la misma clave ----
        var rechazar = true;
        await ResponderAsync("PUT", $"/applications/{Id}", () => rechazar
            ? Rechazo(400, "Lending.Application.Invalid", "Revise los datos.", new { errors = new[] { new { field = "coDebtors", message = "El codeudor no tiene autorización." } } })
            : (200, Solicitud));
        await Boton(datos, "Guardar la corrección").ClickAsync();
        await Expect(datos.Locator("p[role=alert]")).ToHaveTextAsync("Revise los datos. Campo coDebtors: El codeudor no tiene autorización.");
        await Expect(codeudores).ToHaveCountAsync(2);
        rechazar = false;
        await Boton(datos, "Guardar la corrección").ClickAsync();
        await AvisoAsync("Corrección guardada: revise los documentos y vuelva a radicar.");
        await Pagina.WaitForURLAsync(new Regex($"{Id}$"));

        Enviados.Select(e => e.Clave).Distinct().Should().HaveCount(1, "reintentar lo mismo va con la misma clave");
        var mandado = Ultimo($"/applications/{Id}").Cuerpo;
        Dato(mandado, "rowVersion").Should().Be(Dato(Solicitud, "rowVersion"));
        Dato(mandado, "applicantPersonPublicId").Should().Be(coop.PersonaParaSolicitar.ToString());
        Dato(mandado, "purpose").Should().Be("Vivienda", "el destino va sin espacios a los lados");
        Dato(mandado, "paymentForm").Should().Be("2");
        Dato(mandado, "prepaymentPreference").Should().Be("2");
        Cifra(mandado, "amount").Should().Be(2_000_000m);
        Dato(mandado, "installments").Should().Be("36");
        Dato(mandado, "policyExceptionReason").Should().Be("Antigüedad");
        mandado["insurances"]!.ToJsonString().Should().Be("[\"VIDA\"]");
        Dato(mandado, "supplierPersonPublicId").Should().Be(proveedor.ToString());
        Dato(mandado, "discountOptionCode").Should().Be("P20");
        var partes = mandado["coDebtors"]!.AsArray();
        partes.Should().HaveCount(2);
        Dato(partes[0]!, "role").Should().Be("3");
        Cifra(partes[0]!, "externalInstallments").Should().Be(150_000m);
        Cifra(partes[1]!, "monthlyIncome").Should().Be(1_800_000m);
        Cifra(partes[1]!, "monthlyExpenses").Should().Be(700_000m);
        mandado["payoffs"]!.AsArray().Should().HaveCount(1, "sin poder cambiar las recogidas, van las que tiene");
        Dato(mandado["payoffs"]![0]!, "productPublicId").Should().Be(recogido.ToString());
        Dato(mandado["payoffProjection"]!, "projectedDisbursementDate").Should().Be(Hoy);
        SinErrores();

        async Task CodeudorAsync(string documento)
        {
            await datos.Locator(Buscador).Last.FocusAsync();
            await DigitarAsync(documento, "documento del codeudor");
            await Expect(Pagina.Locator(".lista-de-busqueda [role=option]")).ToHaveCountAsync(1);
            await TeclaAsync("Enter");
            await Boton(datos, "Agregar codeudor").ClickAsync();
        }
    }

    [Fact]
    public async Task Editar_una_radicada_pide_el_motivo_y_la_que_no_se_puede_corregir_lo_dice()
    {
        await BorradorAsync();
        Con(new { number = "SOL-000900", status = 3, editableGroups = new[] { "Oficina", "Destino" } });
        await IrAsync($"{Expediente}/corregir");
        var datos = Zona("Datos de la solicitud");
        await Expect(Contenido.Locator("h3").First).ToHaveTextAsync("Editar la solicitud radicada SOL-000900");
        await Expect(Contenido).ToContainTextAsync("Puede cambiar: oficina, destino. Lo demás queda como está.");
        await Expect(Contenido.Locator(".simulador-credito")).ToHaveCountAsync(0);
        await Expect(Campo(datos, "Forma de pago")).ToBeDisabledAsync();
        await Expect(Campo(datos, "Gasto mensual")).ToBeDisabledAsync();
        await Expect(Campo(datos, "Destino")).ToBeEnabledAsync();
        await Expect(datos).ToContainTextAsync("Sin codeudores.");
        await Expect(Boton(datos, "Agregar codeudor")).ToHaveCountAsync(0);
        await Expect(datos).ToContainTextAsync("Para guardar falta: el motivo del cambio.");
        await Expect(Boton(datos, "Guardar los cambios")).ToBeDisabledAsync();
        await CapturaAsync("editar-radicada", LoQueCambia);

        await ResponderAsync("PUT", $"/applications/{Id}/submitted", () => (200, Solicitud));
        await Campo(datos, "Oficina").SelectOptionAsync("");
        await Expect(datos).ToContainTextAsync("Para guardar falta: la oficina, el motivo del cambio.");
        await Campo(datos, "Oficina").SelectOptionAsync(new SelectOptionValue { Label = "Agencia O1" });
        await Campo(datos, "Destino").FillAsync("Educación");
        await Campo(datos, "Motivo del cambio").FillAsync(" Corrige el destino ");
        await Expect(datos).Not.ToContainTextAsync("Para guardar falta");
        await Boton(datos, "Guardar los cambios").ClickAsync();
        await AvisoAsync("Cambios guardados: se volvieron a correr las validaciones y el enrutamiento.");
        await Pagina.WaitForURLAsync(new Regex($"{Id}$"));
        var mandado = Ultimo("/submitted").Cuerpo;
        Dato(mandado, "editReason").Should().Be("Corrige el destino");
        Dato(mandado, "purpose").Should().Be("Educación");
        Dato(mandado, "simulationSha256").Should().BeNull("no se simuló de nuevo");

        // ---- Las que no se pueden corregir aquí ----
        Con(new { editableGroups = Array.Empty<string>() });
        await IrAsync($"{Expediente}/corregir");
        await Expect(Contenido.Locator(".aviso-alerta")).ToContainTextAsync("no deja editarla sin devolverla");
        await Expect(Contenido.Locator(".info-card")).ToHaveCountAsync(0);
        Con(new { status = 1, editableGroups = Todo, usesAdvancedTerms = true });
        await IrAsync($"{Expediente}/corregir");
        await Expect(Contenido.Locator(".aviso-alerta")).ToContainTextAsync("tiene condiciones que esta pantalla no maneja");
        await Boton(Contenido, "Volver").ClickAsync();
        await Pagina.WaitForURLAsync(new Regex($"{Id}$"));
        SinErrores();
    }

    [Fact]
    public async Task El_expediente_devuelto_dice_que_falta_asocia_documentos_y_se_radica()
    {
        await BorradorAsync();
        var adjunto = Guid.NewGuid();
        Con(new
        {
            number = "SOL-000901", status = 4, editableGroups = new[] { "Destino", "Documentos" },
            requirements = new object[] { new { code = "CED", name = "Cédula", mandatory = true }, new { code = "DES", name = "Desprendible", mandatory = false } },
            documents = new object[]
            {
                new { publicId = Guid.NewGuid(), requirementCode = "DES", name = "Desprendible", mandatory = false, attachmentPublicId = Guid.NewGuid(), rejectionReason = "Ilegible" },
            },
            changesSinceReturn = new[] { new { group = "Destino", field = "Destino", before = (string?)null, after = "Vivienda" } },
        });
        await ResponderAsync("GET", "/by-owner", () => (200, new[]
        {
            new
            {
                publicId = adjunto, ownerEntityType = "LoanApplicationDocument", ownerEntityPublicId = Id, fileName = "cedula.pdf", contentType = "application/pdf",
                sizeBytes = 10, sha256Hex = "00", createdAt = DateTime.UtcNow, canDelete = true, status = 2, format = 1, needsConfirmation = false,
            },
        }));
        await EnrutamientoAsync(() => Ruta(decide: false, nota: null));
        await RequisitosAsync(() => Requisitos(listo: false, exige: ["pagaré firmado", "un codeudor"]));
        await IrAsync(Expediente);
        await Expect(Contenido.Locator("h3").First).ToHaveTextAsync("Solicitud SOL-000901");
        await Expect(QueSigue.Locator("li")).ToHaveTextAsync(
        [
            "La solicitud fue devuelta: corrija lo indicado en la decisión (destino, documentos) con «Corregir datos» y vuelva a radicarla.",
            "Adjunte los documentos obligatorios que faltan: Cédula.",
            "Verifique que el solicitante y los codeudores tengan registrada su autorización de tratamiento de datos (Autorizaciones del titular).",
            "Pulse «Radicar»: se corren las validaciones y la solicitud pasa a decisión.",
            "Para desembolsar, la línea exige: pagaré firmado; un codeudor.",
        ]);
        await Expect(Zona("Qué cambió desde la devolución")).ToContainTextAsync("Vivienda");
        var documentos = Zona("Documentos");
        await Expect(documentos).ToContainTextAsync("Adjunto (rechazado: Ilegible)");
        await Expect(documentos).ToContainTextAsync("cedula.pdf");
        await CapturaAsync("expediente-devuelto", LoQueCambia);

        // ---- Asociar el documento subido a su requisito ----
        await ResponderAsync("POST", $"/applications/{Id}/documents", () =>
        {
            Solicitud["documents"]!.AsArray().Add(new JsonObject
            {
                ["publicId"] = Guid.NewGuid(), ["requirementCode"] = "CED", ["name"] = "Cédula", ["mandatory"] = true, ["attachmentPublicId"] = adjunto,
            });
            return (200, Solicitud["documents"]![1]);
        });
        var renglon = documentos.Locator(".toolbar", new() { HasText = "cedula.pdf" });
        await renglon.Locator("select").SelectOptionAsync("CED");
        await Boton(renglon, "Asociar").ClickAsync();
        await Expect(renglon).ToHaveCountAsync(0);
        await Expect(QueSigue).ToContainTextAsync("Los documentos obligatorios están completos.");
        Dato(Ultimo("/documents").Cuerpo, "requirementCode").Should().Be("CED");
        Dato(Ultimo("/documents").Cuerpo, "attachmentPublicId").Should().Be(adjunto.ToString());

        // ---- Radicar: lo que falta se dice; después, queda radicada ----
        var rechazar = true;
        await ResponderAsync("POST", $"/applications/{Id}/submit", () =>
        {
            if (rechazar) return Rechazo(400, "Lending.Application.Incomplete", "No se puede radicar.", new { missing = new[] { new { name = "Autorización de datos" } } });
            Con(new { status = 3, editableGroups = Array.Empty<string>() });
            return (200, Solicitud);
        });
        await Boton(Contenido, "Radicar").ClickAsync();
        await Expect(Contenido.Locator("p.aviso-error[role=alert]")).ToHaveTextAsync("No se puede radicar. Faltan: Autorización de datos.");
        rechazar = false;
        await Boton(Contenido, "Radicar").ClickAsync();
        await AvisoAsync("Solicitud radicada con el número SOL-000901.");
        await Expect(Boton(Contenido, "Radicar")).ToHaveCountAsync(0);
        Dato(Ultimo("/submit").Cuerpo, "rowVersion").Should().Be(Dato(Solicitud, "rowVersion"));
        await Boton(Contenido, "Volver").ClickAsync();
        await Pagina.WaitForURLAsync(new Regex("/cartera/solicitudes$"));
        SinErrores();
    }

    [Fact]
    public async Task Por_decidir_se_consulta_la_central_se_decide_y_se_anula()
    {
        await BorradorAsync();
        Con(new
        {
            number = "SOL-000902", status = 3, editableGroups = new[] { "Destino" }, blockedByRestrictiveLists = true, isRelatedParty = true,
            consolidatedExposure = 5_000_000m,
            checks = new object[]
            {
                new { kind = 3, stage = 1, outcome = 1, isExceptionable = true, evidenceSha256 = new string('a', 64), at = DateTime.UtcNow },
                new { kind = 8, stage = 1, outcome = 3, isExceptionable = false, evidenceSha256 = new string('b', 64), at = DateTime.UtcNow },
            },
            score = new
            {
                value = 612.5m, minimum = 650m, belowMinimum = true,
                variables = new[] { new { code = "ANTIGUEDAD", points = 40m, contribution = 0.25m, explanation = "cinco años" } },
            },
            submittedEdits = new[]
            {
                new
                {
                    editedAt = DateTime.UtcNow, editedBy = "Analista", statusAtEdit = 3, reason = "Corrige el destino", levelBefore = "N1", levelAfter = "N2",
                    changes = new[] { new { group = "Destino", field = "Destino", before = "Libre", after = "Vivienda" } },
                },
            },
        });
        await EnrutamientoAsync(() => Ruta(decide: true, nota: null));
        await RequisitosAsync(() => Requisitos(listo: true, exige: []));
        await IrAsync(Expediente);
        await Expect(QueSigue).ToContainTextAsync("pulse «Decidir…» (nivel Gerencia).");
        await Expect(Contenido).ToContainTextAsync("La persona coincide con una lista restrictiva");
        await Expect(Contenido).ToContainTextAsync("Persona vinculada (decide el consejo)");
        await Expect(Zona("Ediciones después de radicar (1)")).ToContainTextAsync("nivel: N1 → N2");
        await Expect(Zona("Validaciones")).ToContainTextAsync("(no admite excepción)");
        await Expect(Zona("Puntaje")).ToContainTextAsync("Bajo el mínimo: la solicitud va al nivel de excepción.");
        await Expect(Zona("Nivel de decisión: Gerencia")).ToContainTextAsync("Tope de monto: hasta 10 millones");
        await Expect(Boton(Contenido, "Editar radicada")).ToBeVisibleAsync();
        await CapturaAsync("expediente-por-decidir", LoQueCambia);

        // ---- La central ----
        var central = Zona("Centrales de riesgo");
        await ResponderAsync("POST", "/bureau-queries", () => (200, new
        {
            bureauQueryPublicId = Guid.NewGuid(), status = "Completed", simulated = true, queriedAt = DateTime.UtcNow, validUntil = Hoy, reused = false,
        }));
        await Campo(central, "Central").FillAsync("CIFIN");
        await Boton(central, "Consultar").ClickAsync();
        await AvisoAsync("(canal simulado)");
        Dato(Ultimo("/bureau-queries").Cuerpo, "bureauCode").Should().Be("CIFIN");
        Dato(Ultimo("/bureau-queries").Cuerpo, "applicationPublicId").Should().Be(Id.ToString());

        // ---- Decidir, con condiciones: el servidor la rechaza una vez y el diálogo sigue abierto con lo digitado ----
        var rechazar = true;
        await ResponderAsync("POST", $"/applications/{Id}/decisions", () => rechazar
            ? Rechazo(409, "Lending.Decision.StaleContent", "La solicitud cambió desde que la abrió.")
            : (200, new { decisionPublicId = Guid.NewGuid(), outcome = 2, subjectStatus = "Approved" }));
        await Boton(Contenido, "Decidir…").ClickAsync();
        var decidir = await DialogoAbiertoAsync("Decidir…");
        await Expect(decidir).ToContainTextAsync("Nivel de decisión: Gerencia.");
        await Campo(decidir, "Resultado").SelectOptionAsync("2");
        await Campo(decidir, "Monto aprobado").FillAsync("1500000");
        await Campo(decidir, "Cuotas aprobadas").FillAsync("24");
        await Campo(decidir, "Motivo").FillAsync("Capacidad justa");
        await CapturaDeAsync(decidir, "decidir");
        await Boton(decidir, "Registrar decisión").ClickAsync();
        await Expect(decidir.Locator("p[role=alert]")).ToHaveTextAsync("La solicitud cambió desde que la abrió.");
        rechazar = false;
        await Boton(decidir, "Registrar decisión").ClickAsync();
        await AvisoAsync("Decisión registrada.");
        await Expect(Pagina.Locator(".e-dialog.e-popup-open")).ToHaveCountAsync(0);
        var decision = Ultimo("/decisions").Cuerpo;
        Dato(decision, "outcome").Should().Be("2");
        Dato(decision, "reason").Should().Be("Capacidad justa");
        Cifra(decision["conditions"]!, "amount").Should().Be(1_500_000m);
        Dato(decision["conditions"]!, "installments").Should().Be("24");
        Dato(decision, "expectedContentSha256").Should().Be("huella-vista", "se decide sobre lo que se vio");

        // ---- Anular o desistir: pide el motivo ----
        await ResponderAsync("POST", $"/applications/{Id}/cancel", () => { Con(new { status = 9 }); return (200, new { }); });
        await Boton(Contenido, "Anular o desistir…").ClickAsync();
        var anular = await DialogoAbiertoAsync("Anular o desistir…");
        await Expect(Boton(anular, "Registrar")).ToBeDisabledAsync();
        await Campo(anular, "Clase").SelectOptionAsync("Annulment");
        await Campo(anular, "Motivo").FillAsync("Se digitó dos veces");
        await TeclaAsync("Tab");
        await Expect(Boton(anular, "Registrar")).ToBeEnabledAsync();
        await CapturaDeAsync(anular, "anular");
        await Boton(anular, "Registrar").ClickAsync();
        await Expect(Contenido).ToContainTextAsync("La solicitud fue anulada o desistida.");
        await Expect(Boton(Contenido, "Anular o desistir…")).ToHaveCountAsync(0);
        Dato(Ultimo("/cancel").Cuerpo, "kind").Should().Be("Annulment");
        Dato(Ultimo("/cancel").Cuerpo, "reason").Should().Be("Se digitó dos veces");
        SinErrores();
    }

    [Fact]
    public async Task El_nivel_colegiado_va_a_sesion_y_la_aprobada_dice_que_falta_para_desembolsar()
    {
        await BorradorAsync();
        Con(new { number = "SOL-000903", status = 3, editableGroups = Array.Empty<string>() });
        var colegiado = true;
        var requisitos = Requisitos(listo: true, exige: []);
        await EnrutamientoAsync(() => Ruta(decide: false, nota: "La decide el Comité de crédito en sesión.", colegiado));
        await RequisitosAsync(() => requisitos);
        await IrAsync(Expediente);
        await Expect(QueSigue).ToContainTextAsync("La decide Comité de crédito en sesión: llévela a un acta.");
        var nivel = Zona("Nivel de decisión");
        await Expect(nivel).ToContainTextAsync("La decide el Comité de crédito en sesión.");
        await Expect(nivel).ToContainTextAsync("No admite excepción: Usura.");
        await Expect(Boton(nivel, "Llevar a sesión")).ToBeVisibleAsync();
        await Expect(Boton(Contenido, "Decidir…")).ToHaveCountAsync(0);
        await CapturaDeAsync(nivel, "nivel-colegiado");

        // ---- Aprobada: lo que falta para desembolsar, uno por uno ----
        colegiado = false;
        requisitos = Requisitos(listo: false, exige: ["pagaré firmado"], pendiente: "el pagaré no está firmado", faltante: "falta un codeudor");
        Con(new
        {
            status = 5, approval = new { amount = 1_500_000m, conditions = "24 cuotas", expiresAt = Hoy, expired = false },
            decisions = new[] { new { publicId = Guid.NewGuid(), outcome = 2, reason = "Capacidad justa", at = DateTime.UtcNow } },
        });
        await IrAsync(Expediente);
        await Expect(QueSigue.Locator("li")).ToHaveTextAsync(
        [
            "Falta para desembolsar: el pagaré no está firmado.", "Falta para desembolsar: falta un codeudor",
            $"Resuelto eso, desembolse antes del {DateTime.Today:dd/MM/yyyy}.",
        ]);
        await Expect(Zona("Decisiones")).ToContainTextAsync("Capacidad justa");
        await CapturaAsync("expediente-aprobado", LoQueCambia);
        Con(new { approval = new { amount = 1_500_000m, expiresAt = Hoy, expired = true } });
        await IrAsync(Expediente);
        await Expect(Contenido.Locator("p.aviso-alerta").First).ToContainTextAsync("La aprobación venció: hay que decidir de nuevo antes de desembolsar.");
        await Boton(Contenido, "Desembolsar").ClickAsync();
        await Pagina.WaitForURLAsync(new Regex($@"/cartera/desembolsos\?solicitud={Id}$"));

        // ---- Las que ya terminaron ----
        foreach (var (estado, texto) in new[]
                 {
                     (6, "La solicitud fue negada."), (7, "La solicitud ya fue desembolsada: el crédito está en Créditos."), (8, "El cupo fue otorgado."),
                 })
        {
            Con(new { status = estado });
            await IrAsync(Expediente);
            await Expect(Contenido).ToContainTextAsync(texto);
            await Expect(QueSigue).ToHaveCountAsync(0);
        }
        SinErrores();
    }

    private ILocator QueSigue => Contenido.Locator(".que-sigue");

    private Task EnrutamientoAsync(Func<object> ruta) => ResponderAsync("GET", $"/applications/{Id}/routing", () => (200, ruta()));

    private Task RequisitosAsync(Func<object> requisitos) => ResponderAsync("GET", $"/applications/{Id}/disbursement-requirements", () => (200, requisitos()));

    private static string? Dato(JsonNode cuerpo, string campo) => cuerpo[campo]?.ToString();

    private static decimal Cifra(JsonNode cuerpo, string campo) => decimal.Parse(Dato(cuerpo, campo)!, System.Globalization.CultureInfo.InvariantCulture);

    private static object Requisitos(bool listo, string[] exige, string? pendiente = null, string? faltante = null) => new
    {
        required = exige, ready = listo,
        pending = pendiente is null ? Array.Empty<object>() : [new { kind = "PromissoryNote", reason = pendiente }],
        shortfalls = faltante is null ? Array.Empty<string>() : [faltante],
    };

    private static object Ruta(bool decide, string? nota, bool colegiado = false) => new
    {
        matrixVersion = 3, effectiveLevelCode = colegiado ? "COM" : "GER", effectiveLevelName = colegiado ? "Comité de crédito" : "Gerencia",
        effectiveLevelKind = colegiado ? 2 : 1, reasons = new[] { new { kind = 1, levelCode = "GER", detail = "hasta 10 millones" } },
        consolidatedAmount = 5_000_000m, relatedParty = false, nonExceptionable = colegiado ? new[] { 4 } : [], contentSha256 = "huella-vista",
        canDecide = decide, decisionNote = nota,
    };
}
