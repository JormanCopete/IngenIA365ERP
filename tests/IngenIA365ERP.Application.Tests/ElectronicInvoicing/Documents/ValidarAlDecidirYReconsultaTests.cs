using FluentAssertions;
using IngenIA365ERP.Application.Common.Mensajeria;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.ElectronicInvoicing.Channels;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace IngenIA365ERP.Application.Tests.ElectronicInvoicing.Documents;

/// <summary>
/// 2026-12-12: el documento queda validado en cuanto la DIAN decide —con el código único y el QR— y el seguimiento baja después los archivos
/// (XML firmado, AttachedDocument, respuesta de validación); y la consulta tras «en proceso» ya no espera a que venza la estampa de la cola.
/// </summary>
public class ValidarAlDecidirYReconsultaTests
{
    private readonly EscenarioDeEmision _s = new();

    private async Task<ElectronicDocument> RecargarAsync(ElectronicDocument d)
    {
        _s.E.Db.DescartarCambios();
        return await _s.E.Db.ElectronicDocuments.Include(x => x.Versions).SingleAsync(x => x.Id == d.Id);
    }

    private static ResultadoDeCanal ValidadoSinArchivos(string? qr = "NumFac: SETP990000123\nQRCode: https://catalogo/qr") =>
        new ResultadoDeCanal(ChannelOutcome.Validated, new string('c', 96), "CUFE", qr, null, null, [], [], "track-9", "Accepted", "00", 30)
        {
            RespuestaPorDescargar = true,
        };

    private static ResultadoDeCanal Archivo(TipoDeArtefacto tipo, string? qr = null) =>
        new(ChannelOutcome.Validated, new string('c', 96), null, qr, null, null, [], [new ArtefactoDelCanal(tipo, $"{tipo}.xml", "application/xml", [1, 2, 3])],
            "track-9", null, null, 5);

    private static ResultadoDeCanal NoEsta() => ResultadoDeCanal.Sin(ChannelOutcome.NotFound, 3);

    // --------------------------------------------------------------------------------------- validado al decidir --

    [Fact]
    public async Task Con_codigo_y_QR_queda_validado_sin_la_respuesta_y_agenda_el_seguimiento()
    {
        var d = await _s.FacturaAsync();
        _s.Canal.Emisiones.Enqueue(ValidadoSinArchivos());

        var r = await _s.Emitir().Handle(new EmitElectronicDocumentCommand(d.PublicId), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : "");
        var x = await RecargarAsync(d);
        x.Status.Should().Be(ElectronicDocumentStatus.Validated);
        x.UniqueCode.Should().HaveLength(96);
        x.QrContent.Should().StartWith("NumFac: SETP990000123");
        x.ValidatedAt.Should().NotBeNull();
        x.FollowUpDueAt.Should().Be(_s.Ahora, "los archivos los baja el seguimiento, en seguida");
        (await _s.E.Db.ElectronicDocumentTransmissions.AnyAsync(t => t.ElectronicDocumentId == d.Id && t.ApplicationResponseAttachmentPublicId != null))
            .Should().BeFalse();
    }

    [Fact]
    public async Task Sin_QR_no_se_da_por_validado_aunque_el_canal_lo_marque_por_descargar()
    {
        var d = await _s.FacturaAsync();
        _s.Canal.Emisiones.Enqueue(ValidadoSinArchivos(qr: null));

        await _s.Emitir().Handle(new EmitElectronicDocumentCommand(d.PublicId), default);

        (await RecargarAsync(d)).Status.Should().Be(ElectronicDocumentStatus.Sent, "sin QR no hay representación que entregar");
    }

    [Fact]
    public async Task Sin_respuesta_ni_marca_de_descarga_sigue_quedando_enviado()
    {
        var d = await _s.FacturaAsync();
        _s.Canal.Emisiones.Enqueue(CanalGuionado.Respuesta(ChannelOutcome.Validated, respuestaDeValidacion: false));

        await _s.Emitir().Handle(new EmitElectronicDocumentCommand(d.PublicId), default);

        (await RecargarAsync(d)).Status.Should().Be(ElectronicDocumentStatus.Sent);
    }

    // ----------------------------------------------------------------------------- el seguimiento baja los archivos --

    private SeguimientoDelDocumento Seguimiento(int reintentos = 0) => new(_s.E.Db, new ArrendamientoEnMemoria(_s.E.Db), _s.Artefactos(), _s.Esperas,
        new TopeDeIntentos(_s.E.Lector(), _s.E.Reloj), _s.Alertas, _s.E.Reloj, NullLogger<SeguimientoDelDocumento>.Instance,
        pendientesDelCanal: new ArtefactosPendientesDelCanal(_s.E.Db,
            new DescargaDelCanal(_s.E.Db, new RegistroDeCanales(_s.Canal), _s.E.Credenciales, _s.E.Tenant), _s.Artefactos(), _s.Actor, _s.E.Reloj,
            NullLogger<ArtefactosPendientesDelCanal>.Instance) { Reintentos = reintentos, Pausa = TimeSpan.Zero });

    private async Task<ElectronicDocument> ValidadaSinArchivosAsync()
    {
        var d = await _s.FacturaAsync();
        _s.Canal.Emisiones.Enqueue(ValidadoSinArchivos());
        await _s.Emitir().Handle(new EmitElectronicDocumentCommand(d.PublicId), default);
        return await RecargarAsync(d);
    }

    [Fact]
    public async Task El_seguimiento_baja_el_XML_el_AttachedDocument_y_la_respuesta_y_deja_la_respuesta_en_un_intento_de_descarga()
    {
        var d = await ValidadaSinArchivosAsync();
        _s.Canal.Descargas.Enqueue(Archivo(TipoDeArtefacto.XmlFirmado, qr: "QR del XML"));
        _s.Canal.Descargas.Enqueue(Archivo(TipoDeArtefacto.AttachedDocument));
        _s.Canal.Descargas.Enqueue(Archivo(TipoDeArtefacto.ApplicationResponse));

        var r = await Seguimiento().CompletarAsync(d.PublicId, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : "");
        r.Value.Hecho.Should().BeTrue(r.Value.Detalle);
        var x = await RecargarAsync(d);
        x.Versions.Single().SignedXmlAttachmentPublicId.Should().NotBeNull();
        x.Versions.Single().AttachedDocumentAttachmentPublicId.Should().NotBeNull();
        x.QrContent.Should().StartWith("NumFac:", "el QR que ya traía no se reemplaza");
        var descarga = await _s.E.Db.ElectronicDocumentTransmissions.SingleAsync(t => t.ElectronicDocumentId == d.Id
            && t.Operation == TransmissionOperation.Download);
        descarga.ApplicationResponseAttachmentPublicId.Should().NotBeNull();
        descarga.AttemptNumber.Should().Be(2);
        descarga.ExternalReference.Should().Be("track-9");
        x.FollowUpDueAt.Should().BeNull();
        _s.Canal.Llamadas.Select(l => l.Operacion).Should().ContainInOrder(
            "Descargar:XmlFirmado", "Descargar:AttachedDocument", "Descargar:ApplicationResponse");

        _s.Adelantar();
        x.FollowUpDueAt = _s.Ahora;
        await _s.E.Db.SaveChangesAsync();
        (await Seguimiento().CompletarAsync(d.PublicId, default)).Value.Hecho.Should().BeTrue();
        _s.Canal.Llamadas.Count(l => l.Operacion.StartsWith("Descargar", StringComparison.Ordinal)).Should().Be(3, "lo que ya bajó no se vuelve a pedir");
    }

    [Fact]
    public async Task Sin_QR_guardado_lo_toma_del_XML_firmado()
    {
        var d = await ValidadaSinArchivosAsync();
        d.QrContent = null;
        await _s.E.Db.SaveChangesAsync();
        _s.Canal.Descargas.Enqueue(Archivo(TipoDeArtefacto.XmlFirmado, qr: "QR del XML"));
        _s.Canal.Descargas.Enqueue(Archivo(TipoDeArtefacto.AttachedDocument));
        _s.Canal.Descargas.Enqueue(Archivo(TipoDeArtefacto.ApplicationResponse));

        (await Seguimiento().CompletarAsync(d.PublicId, default)).Value.Hecho.Should().BeTrue();

        (await RecargarAsync(d)).QrContent.Should().Be("QR del XML");
    }

    [Fact]
    public async Task Si_el_proveedor_todavia_no_los_entrega_pregunta_otra_vez_y_si_siguen_sin_estar_queda_pendiente()
    {
        var d = await ValidadaSinArchivosAsync();
        _s.Canal.Descargas.Enqueue(NoEsta());
        _s.Canal.Descargas.Enqueue(NoEsta());

        var r = await Seguimiento(reintentos: 1).CompletarAsync(d.PublicId, default);

        r.Value.Hecho.Should().BeFalse();
        r.Value.Detalle.Should().Contain("XML firmado");
        _s.Canal.Llamadas.Count(l => l.Operacion == "Descargar:XmlFirmado").Should().Be(2);
        var x = await RecargarAsync(d);
        x.FollowUpAttempts.Should().Be(1);
        x.FollowUpDueAt.Should().Be(_s.Ahora + _s.Esperas.Tras(1));
        (await _s.E.Db.ElectronicDocumentTransmissions.AnyAsync(t => t.Operation == TransmissionOperation.Download)).Should().BeFalse();
    }

    [Fact]
    public async Task A_un_validado_con_su_respuesta_no_le_falta_nada()
    {
        var d = await _s.FacturaAsync();
        _s.Canal.Emisiones.Enqueue(CanalGuionado.Respuesta(ChannelOutcome.Validated));
        await _s.Emitir().Handle(new EmitElectronicDocumentCommand(d.PublicId), default);

        (await Seguimiento().CompletarAsync(d.PublicId, default)).Value.Hecho.Should().BeTrue();

        _s.Canal.Llamadas.Should().NotContain(l => l.Operacion.StartsWith("Descargar", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------------------ la consulta tras «en proceso» --

    private static ResultadoDeCanal EnProceso() => ResultadoDeCanal.Sin(ChannelOutcome.InProcess, 8000) with { ExternalReference = "track-9" };

    private (IntentoAnteElCanal Intento, TareasTrasElCommit TrasElCommit) IntentoConPublicacion(ICanalDeEmisionElectronica canal)
    {
        var tras = new TareasTrasElCommit();
        var publicacion = new PublicacionDeAvisos(_s.E.Db, new ColaNula(), _s.E.Tenant, _s.E.Reloj, tras);
        var intento = new IntentoAnteElCanal(_s.E.Db, new RegistroDeCanales(canal), _s.E.Credenciales, _s.E.Tenant, _s.E.Reloj, _s.Actor,
            new ArrendamientoEnMemoria(_s.E.Db), _s.Esperas, _s.Artefactos(), _s.Contingencias(), _s.Alertas, NullLogger<IntentoAnteElCanal>.Instance,
            _s.Fallas, publicacion: publicacion);
        return (intento, tras);
    }

    [Fact]
    public async Task El_intento_suelta_la_estampa_de_la_cola_para_que_el_barrido_vuelva_a_avisar_al_vencer_la_pausa()
    {
        var d = await _s.FacturaAsync();
        d.EnqueuedAt = _s.Ahora;
        await _s.E.Db.SaveChangesAsync();
        _s.Canal.Emisiones.Enqueue(EnProceso());

        await new EmitElectronicDocumentCommandHandler(IntentoConPublicacion(_s.Canal).Intento).Handle(new EmitElectronicDocumentCommand(d.PublicId), default);

        var x = await RecargarAsync(d);
        x.Status.Should().Be(ElectronicDocumentStatus.Sent);
        x.EnqueuedAt.Should().BeNull("si quedara, el barrido no volvería a avisar hasta Mensajeria:RepublicarTrasSegundos (120 s)");
        x.NextAttemptAt.Should().Be(_s.Ahora + TimeSpan.FromSeconds(15));
    }

    [Fact]
    public async Task Si_la_pausa_ya_paso_mientras_se_esperaba_al_canal_se_vuelve_a_avisar_de_una()
    {
        var d = await _s.FacturaAsync();
        _s.Canal.Emisiones.Enqueue(EnProceso());
        var (intento, tras) = IntentoConPublicacion(new CanalQueTarda(_s.Canal, () => _s.Ahora = _s.Ahora.AddSeconds(16)));

        await new EmitElectronicDocumentCommandHandler(intento).Handle(new EmitElectronicDocumentCommand(d.PublicId), default);

        tras.HayPendientes.Should().BeTrue("la consulta va en seguida, no al próximo barrido");
    }

    [Fact]
    public async Task Si_la_pausa_no_ha_pasado_no_se_avisa_y_queda_para_el_barrido()
    {
        var d = await _s.FacturaAsync();
        _s.Canal.Emisiones.Enqueue(EnProceso());
        var (intento, tras) = IntentoConPublicacion(new CanalQueTarda(_s.Canal, () => _s.Ahora = _s.Ahora.AddSeconds(8)));

        await new EmitElectronicDocumentCommandHandler(intento).Handle(new EmitElectronicDocumentCommand(d.PublicId), default);

        tras.HayPendientes.Should().BeFalse();
    }

    /// <summary>El canal guionado, con el reloj que avanza mientras «espera» la decisión.</summary>
    private sealed class CanalQueTarda(CanalGuionado canal, Action alEmitir) : ICanalDeEmisionElectronica
    {
        public string ChannelCode => canal.ChannelCode;
        public CapacidadesDelCanal Capacidades => canal.Capacidades;

        public Task<ResultadoDeCanal> EmitirAsync(Application.ElectronicInvoicing.Canonical.DocumentoElectronicoCanonico documento, ContextoDeCanal contexto,
            CancellationToken ct)
        {
            alEmitir();
            return canal.EmitirAsync(documento, contexto, ct);
        }

        public Task<ResultadoDeCanal> ConsultarEstadoAsync(ReferenciaDeEnvio referencia, ContextoDeCanal contexto, CancellationToken ct) =>
            canal.ConsultarEstadoAsync(referencia, contexto, ct);

        public Task<ResultadoDeCanal> EmitirEventoAsync(Application.ElectronicInvoicing.Canonical.EventoRadianCanonico evento, ContextoDeCanal contexto,
            CancellationToken ct) => canal.EmitirEventoAsync(evento, contexto, ct);

        public Task<ResultadoDeCanal> DescargarArtefactoAsync(ReferenciaDeEnvio referencia, TipoDeArtefacto tipo, ContextoDeCanal contexto, CancellationToken ct) =>
            canal.DescargarArtefactoAsync(referencia, tipo, contexto, ct);

        public Task<ResultadoDeCanal> ProbarAsync(ContextoDeCanal contexto, CancellationToken ct) => canal.ProbarAsync(contexto, ct);

        public Task<ResultadoDeCanal> ConsultarRangosAsync(ContextoDeCanal contexto, CancellationToken ct) => canal.ConsultarRangosAsync(contexto, ct);

        public Task<ResultadoDeCanal> ConsultarAdquirenteAsync(string tipoDeIdentificacionDian, string numero, ContextoDeCanal contexto, CancellationToken ct) =>
            canal.ConsultarAdquirenteAsync(tipoDeIdentificacionDian, numero, contexto, ct);
    }
}
