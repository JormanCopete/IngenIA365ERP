using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.ElectronicInvoicing.Channels;
using IngenIA365ERP.Application.Payroll.ElectronicPayroll;
using IngenIA365ERP.Domain.Enums.Payroll;
using IngenIA365ERP.ElectronicInvoicing.Channels;
using IngenIA365ERP.ElectronicInvoicing.Processor;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Payroll.ElectronicPayroll;

/// <summary>Feature 010, US6: la entrega a Conecta contra un servidor simulado. Lo central: reintentar o perder la respuesta nunca duplica.</summary>
public class TransmitirNominaElectronicaTests
{
    private readonly TransmisionDePrueba _t = new();

    [Fact]
    public async Task Lo_transmitido_queda_aceptado_con_numero_CUNE_y_archivos()
    {
        await _t.EnColaAsync();

        var r = await _t.ProcesarAsync();

        r.Should().BeEquivalentTo(new { Attempted = true, Status = ElectronicPayrollDocumentStatus.Accepted });
        var d = _t.Doc;
        d.Number.Should().Be("NOM1");
        (d.Prefix, d.Consecutive).Should().Be(("NOM", 1L));
        d.Cune.Should().HaveLength(96);
        d.QrUrl.Should().NotBeNull();
        d.AcceptedAt.Should().NotBeNull();
        d.NextAttemptAt.Should().BeNull();
        d.LeaseUntil.Should().BeNull();
        d.TranslatedErrorsJson.Should().BeNull();
        new[] { d.SignedXmlAttachmentPublicId, d.ApplicationResponseAttachmentPublicId, d.GraphicPdfAttachmentPublicId }.Should().NotContainNulls();
        _t.P.Subidas.Select(s => s.FileName).Should().BeEquivalentTo("NOM1-respuesta-dian.xml", "NOM1.xml", "NOM1.pdf");
        _t.P.D.Db.ElectronicPayrollTransmissions.Should().ContainSingle().Which.Outcome.Should().Be(TransmissionOutcome.Accepted);

        var e = _t.Conecta.Entregas.Should().ContainSingle().Subject;
        e.Ruta.Should().Be("/v1/payrolls");
        e.Tenant.Should().Be("11111111-2222-3333-4444-555555555555");
        e.Clave.Should().Be($"nomina:{d.PublicId:N}:v1").And.Match(k => k.Length <= 64);
        var cuerpo = JsonNode.Parse(e.Cuerpo)!;
        cuerpo["prefix"]!.GetValue<string>().Should().Be("NOM");
        cuerpo["issueDate"]!.GetValue<string>().Should().Be("2027-01-04");
        cuerpo.AsObject().ContainsKey("number").Should().BeFalse("numera Conecta");
        ConectaDeNomina.Contenido(cuerpo["content"]!).Earnings.Total().Should().Be(d.TotalAccrued);
    }

    [Fact]
    public async Task Probar_la_conexion_dice_lo_que_falta_para_la_nomina_y_no_lo_de_las_facturas()
    {
        var destino = new PayrollGatewayTarget(Domain.Enums.Dian.DianEnvironment.Testing, "QA", Guid.Parse("11111111-2222-3333-4444-555555555555"));
        (await _t.Servicio.CheckAsync(destino, default)).Ok.Should().BeTrue();

        _t.Conecta.FaltaParaNomina = ["software de nómina"];
        var falta = await _t.Servicio.CheckAsync(destino, default);
        falta.Ok.Should().BeFalse();
        falta.Problems.Should().ContainSingle().Which.Should().Contain("software de nómina");

        _t.Conecta.FaltaParaNomina = null;
        (await _t.Servicio.CheckAsync(destino, default)).Problems.Should().ContainSingle().Which.Should().Contain("actualizarla");
    }

    [Fact]
    public async Task Nada_sale_sin_que_la_responsable_lo_pida()
    {
        await _t.P.GenerarAsync();

        (await ElectronicPayrollQueue.DueAsync(_t.P.D.Db, _t.Ahora.AddDays(30), 50, default)).Should().BeEmpty();
        (await _t.ProcesarAsync()).Attempted.Should().BeFalse();
        _t.Conecta.Entregas.Should().BeEmpty();
    }

    [Fact]
    public async Task Si_se_pierde_la_respuesta_el_reintento_recupera_el_mismo_documento()
    {
        _t.Conecta.DespuesDeCrear.Enqueue(new TaskCanceledException("tiempo agotado", new TimeoutException()));
        await _t.EnColaAsync();

        await _t.ProcesarAsync();
        _t.Doc.Status.Should().Be(ElectronicPayrollDocumentStatus.Generated);
        _t.Doc.NextAttemptAt.Should().Be(_t.Ahora.AddSeconds(15));
        (await _t.ProcesarAsync()).Attempted.Should().BeFalse("todavía no le toca");

        // Mientras tanto nadie puede rehacer el contenido, aunque la nómina cambie.
        _t.P.Fila(_t.P.Diciembre, _t.P.Ana).Lines.First(l => l.ConceptCode == "SALARIO").Amount += 1_000m;
        _t.P.D.Db.SaveChanges();
        (await _t.P.GenerarAsync()).Should().BeEquivalentTo(new { InProcess = 1, Refreshed = 0, Created = 0 });

        _t.Avanzar(TimeSpan.FromSeconds(16));
        (await _t.ProcesarAsync()).Status.Should().Be(ElectronicPayrollDocumentStatus.Accepted);

        _t.Conecta.Entregas.Should().HaveCount(2);
        _t.Conecta.Claves.Distinct().Should().ContainSingle();
        _t.Conecta.Entregas.Select(e => e.Cuerpo).Distinct().Should().ContainSingle("el cuerpo quedó congelado");
        _t.Conecta.PorClave.Should().ContainSingle();
        _t.Doc.Number.Should().Be("NOM1");
    }

    [Fact]
    public async Task Una_caida_se_reintenta_con_la_misma_clave_y_sin_duplicar()
    {
        _t.Conecta.AntesDeCrear.Enqueue(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        _t.Conecta.AntesDeCrear.Enqueue(() => throw new HttpRequestException(HttpRequestError.ConnectionError, "rehusada"));
        await _t.EnColaAsync();

        for (var i = 0; i < 3; i++) { await _t.ProcesarAsync(); _t.Avanzar(TimeSpan.FromHours(1)); }

        _t.Doc.Status.Should().Be(ElectronicPayrollDocumentStatus.Accepted);
        _t.Conecta.Claves.Should().HaveCount(3).And.OnlyContain(k => k == _t.Doc.IdempotencyKey);
        _t.P.D.Db.ElectronicPayrollTransmissions.OrderBy(x => x.Attempt).Select(x => x.Outcome).Should()
            .Equal(TransmissionOutcome.TransportError, TransmissionOutcome.ServiceError, TransmissionOutcome.Accepted);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public async Task Un_error_por_corregir_devuelve_el_documento_con_su_motivo(HttpStatusCode codigo)
    {
        _t.Conecta.AntesDeCrear.Enqueue(() => ConectaDeNomina.Problema(codigo, new { title = "No procede.", detail = "Falta el prefijo.", ruleIds = new[] { "NIE001" } }));
        await _t.EnColaAsync();
        var primera = _t.Doc.IdempotencyKey;

        await _t.ProcesarAsync();

        var d = _t.Doc;
        d.Status.Should().Be(ElectronicPayrollDocumentStatus.Generated);
        d.TransmitRequestedAt.Should().BeNull("vuelve a manos de la responsable");
        d.TranslatedErrorsJson.Should().Contain("Falta el prefijo.").And.Contain("NIE001");
        (await _t.P.FilaDelMesAsync(_t.P.Ana)).Issues.Should().Contain(i => i.Message == "Falta el prefijo.");
        (await ElectronicPayrollQueue.DueAsync(_t.P.D.Db, _t.Ahora.AddDays(1), 50, default)).Should().BeEmpty("no se reintenta solo");

        (await _t.TransmitirAsync()).Value.Queued.Should().Be(1);
        await _t.ProcesarAsync();
        _t.Doc.Status.Should().Be(ElectronicPayrollDocumentStatus.Accepted);
        _t.Doc.IdempotencyKey.Should().NotBe(primera);
        _t.Conecta.PorClave.Should().ContainSingle();
    }

    [Fact]
    public async Task Con_una_entrega_sin_respuesta_un_400_no_libera_el_documento()
    {
        _t.Conecta.DespuesDeCrear.Enqueue(new TaskCanceledException("tiempo agotado"));
        await _t.EnColaAsync();
        await _t.ProcesarAsync();
        _t.Conecta.AntesDeCrear.Enqueue(() => ConectaDeNomina.Problema(HttpStatusCode.BadRequest, new { title = "Validación." }));

        _t.Avanzar(TimeSpan.FromMinutes(1));
        await _t.ProcesarAsync();
        _t.Doc.TransmitRequestedAt.Should().NotBeNull("el 400 se responde antes de buscar la clave: el documento puede existir");

        _t.Avanzar(TimeSpan.FromHours(1));
        await _t.ProcesarAsync();
        _t.Doc.Status.Should().Be(ElectronicPayrollDocumentStatus.Accepted);
        _t.Conecta.PorClave.Should().ContainSingle();
    }

    [Fact]
    public async Task No_es_aceptado_sin_la_respuesta_de_la_DIAN_y_el_PDF_puede_llegar_despues()
    {
        _t.Conecta.SinArchivo.UnionWith(["dian-response", "pdf"]);
        await _t.EnColaAsync();
        (await _t.ProcesarAsync()).Status.Should().Be(ElectronicPayrollDocumentStatus.InProcess);
        _t.Doc.Cune.Should().NotBeNull();

        _t.Conecta.SinArchivo.Remove("dian-response");
        _t.Avanzar(TimeSpan.FromMinutes(1));
        (await _t.ProcesarAsync()).Status.Should().Be(ElectronicPayrollDocumentStatus.Accepted);
        _t.Doc.GraphicPdfAttachmentPublicId.Should().BeNull();
        _t.Doc.NextAttemptAt.Should().NotBeNull("se vuelve a pedir el PDF");

        _t.Conecta.SinArchivo.Clear();
        _t.Avanzar(TimeSpan.FromMinutes(1));
        await _t.ProcesarAsync();
        _t.Doc.GraphicPdfAttachmentPublicId.Should().NotBeNull();
        _t.Doc.NextAttemptAt.Should().BeNull();
        _t.Conecta.Entregas.Should().ContainSingle("con el identificador guardado se consulta, no se reenvía");
        _t.P.Subidas.Should().HaveCount(3, "cada archivo se guarda una vez");
    }

    [Fact]
    public async Task Un_rechazado_se_conserva_y_se_genera_otro_con_clave_y_numero_nuevos()
    {
        _t.Conecta.EstadoFinal = "Rejected";
        _t.Conecta.MensajeDian = "Regla: motivo de prueba";
        await _t.EnColaAsync();
        await _t.ProcesarAsync();
        var rechazado = _t.Doc;
        rechazado.Status.Should().Be(ElectronicPayrollDocumentStatus.Rejected);
        rechazado.ApplicationResponseAttachmentPublicId.Should().NotBeNull();
        var fila = await _t.P.FilaDelMesAsync(_t.P.Ana);
        fila.State.Should().Be(ElectronicPayrollRowState.Rejected);
        fila.Issues.Should().Contain(i => i.Message.Contains("motivo de prueba"));

        _t.Conecta.EstadoFinal = "Accepted";
        await _t.EnColaAsync();
        await _t.ProcesarAsync();
        _t.Doc.PublicId.Should().NotBe(rechazado.PublicId);
        _t.Doc.Number.Should().Be("NOM2");
        _t.Conecta.Claves.Distinct().Should().HaveCount(2);
    }

    [Fact]
    public async Task Si_la_cooperativa_esta_en_otro_ambiente_no_se_entrega()
    {
        _t.Conecta.Ambiente = "Production";
        await _t.EnColaAsync();
        await _t.ProcesarAsync();
        _t.Conecta.Entregas.Should().BeEmpty();
        _t.Doc.TranslatedErrorsJson.Should().Contain("Production");
        _t.Doc.TransmitRequestedAt.Should().BeNull();
    }

    [Fact]
    public async Task Sin_credencial_espera_y_sigue_en_la_cola()
    {
        _t.Credenciales.ResolverAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<CredencialesDeCanal>("X", "No hay credencial."));
        await _t.EnColaAsync();
        await _t.ProcesarAsync();
        _t.Conecta.Entregas.Should().BeEmpty();
        _t.Doc.NextAttemptAt.Should().NotBeNull();
        _t.Doc.TranslatedErrorsJson.Should().Contain("No hay credencial.");
    }

    [Fact]
    public async Task Agotados_los_intentos_espera_a_una_persona_y_reintentar_conserva_la_clave()
    {
        await _t.EnColaAsync();
        var clave = _t.Doc.IdempotencyKey;
        for (var i = 0; i < ProcessElectronicPayrollCommandHandler.MaxAttempts; i++)
        {
            _t.Conecta.AntesDeCrear.Enqueue(() => new HttpResponseMessage(HttpStatusCode.BadGateway));
            await _t.ProcesarAsync();
            _t.Avanzar(TimeSpan.FromHours(1));
        }
        _t.Doc.DeadAt.Should().NotBeNull();
        (await _t.P.FilaDelMesAsync(_t.P.Ana)).State.Should().Be(ElectronicPayrollRowState.Stuck);
        (await _t.ProcesarAsync()).Attempted.Should().BeFalse();

        (await _t.ReintentarAsync()).IsSuccess.Should().BeTrue();
        (await _t.ProcesarAsync()).Status.Should().Be(ElectronicPayrollDocumentStatus.Accepted);
        _t.Doc.IdempotencyKey.Should().Be(clave);
        _t.Conecta.PorClave.Should().ContainSingle();
    }

    [Fact]
    public async Task Otra_replica_con_la_fila_tomada_no_deja_hacer_otro_intento()
    {
        await _t.EnColaAsync();
        _t.Doc.LeaseUntil = _t.Ahora.AddMinutes(1);
        _t.P.D.Db.SaveChanges();
        (await _t.ProcesarAsync()).Attempted.Should().BeFalse();
        _t.Conecta.Entregas.Should().BeEmpty();

        _t.Avanzar(TimeSpan.FromMinutes(2));
        (await _t.ProcesarAsync()).Attempted.Should().BeTrue("el arrendamiento venció");
    }

    [Fact]
    public async Task Transmitir_se_niega_si_esta_apagada_incompleta_o_si_la_nomina_cambio()
    {
        await _t.P.GenerarAsync();
        var s = _t.P.D.Db.ElectronicPayrollSettings.Single();
        s.IsEnabled = false; _t.P.D.Db.SaveChanges();
        (await _t.TransmitirAsync()).Error.Should().Be(ElectronicPayrollErrors.NotEnabled);
        s.IsEnabled = true; s.AdjustmentPrefix = null; _t.P.D.Db.SaveChanges();
        (await _t.TransmitirAsync()).Error.Message.Should().Contain("prefijo de notas");
        s.AdjustmentPrefix = "NAJ"; s.ServiceEndpointKey = "OTRO"; _t.P.D.Db.SaveChanges();
        (await _t.TransmitirAsync()).Error.Code.Should().Be("Payroll.ElectronicPayroll.EndpointUnknown");
        s.ServiceEndpointKey = "QA";
        _t.P.Fila(_t.P.Diciembre, _t.P.Ana).Lines.First(l => l.ConceptCode == "SALARIO").Amount += 1_000m;
        _t.P.D.Db.SaveChanges();
        var r = (await _t.TransmitirAsync()).Value;
        r.Queued.Should().Be(0);
        r.NotQueued.Single().Reason.Should().Contain("genere el mes de nuevo");
    }

    [Fact]
    public async Task Pedirlo_dos_veces_no_lo_pone_dos_veces()
    {
        await _t.EnColaAsync();
        (await _t.TransmitirAsync()).Value.Should().BeEquivalentTo(new { Queued = 0 });
        await _t.ProcesarAsync();
        (await _t.TransmitirAsync()).Value.Queued.Should().Be(0);
        _t.Conecta.Entregas.Should().ContainSingle();
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task El_procesador_solo_trabaja_con_el_arrendamiento_de_la_cooperativa(bool concedido, int entregas)
    {
        await _t.EnColaAsync();
        var arrendamientos = Substitute.For<IArrendamientos>();
        arrendamientos.ArrendarAsync(NombresDeArrendamiento.NominaElectronica, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(concedido);
        arrendamientos.RenovarAsync(NombresDeArrendamiento.NominaElectronica, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(true);
        _t.P.Sender.Send(Arg.Any<ProcessElectronicPayrollCommand>(), Arg.Any<CancellationToken>()).Returns(async _ => Result.Success(await _t.ProcesarAsync()));
        var cooperativa = new TenantDirectoryEntry(1, Guid.NewGuid(), "Prueba", "prueba");
        var directorio = Substitute.For<ITenantDirectory>();
        directorio.ListActiveAsync(Arg.Any<CancellationToken>()).Returns([cooperativa]);
        await using var servicios = new ServiceCollection().AddSingleton(arrendamientos).AddSingleton(directorio).AddSingleton(_t.P.Sender)
            .AddSingleton<IApplicationDbContext>(_t.P.D.Db).BuildServiceProvider();
        var ejecutor = Substitute.For<IEjecutorEnCooperativa>();
        ejecutor.EjecutarAsync(cooperativa, Arg.Any<Actor>(), Arg.Any<string>(), Arg.Any<Func<IServiceProvider, CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async ci => { await ci.Arg<Func<IServiceProvider, CancellationToken, Task>>()(servicios, default); return ResultadoEnCooperativa.Ejecutada; });

        using var procesador = new ProcesadorDeNominaElectronica(servicios.GetRequiredService<IServiceScopeFactory>(), ejecutor, _t.P.D.Clock,
            Options.Create(new ElectronicInvoicingOptions()), NullLogger<ProcesadorDeNominaElectronica>.Instance);
        await procesador.CorrerUnaPasadaAsync(default);

        _t.Conecta.Entregas.Should().HaveCount(entregas);
        await arrendamientos.Received(entregas).SoltarAsync(NombresDeArrendamiento.NominaElectronica, Arg.Any<CancellationToken>());
    }
}
