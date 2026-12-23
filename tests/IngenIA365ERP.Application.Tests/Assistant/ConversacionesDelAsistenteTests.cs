using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Assistant.Common;
using IngenIA365ERP.Application.Assistant.Conversaciones;
using IngenIA365ERP.Application.Assistant.Orquestacion;
using IngenIA365ERP.Application.Assistant.Uso;
using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Assistant;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Entities.Assistant;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Parameters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static IngenIA365ERP.Application.Tests.Assistant.ModeloDePrueba;

namespace IngenIA365ERP.Application.Tests.Assistant;

/// <summary>Feature 041: preguntar, guardar, topar, borrar y depurar (FR-003, FR-060 a FR-064, FR-072 a FR-074, FR-082).</summary>
public class ConversacionesDelAsistenteTests
{
    private static readonly DateTime Ahora = new(2026, 12, 22, 15, 0, 0, DateTimeKind.Utc);
    private const int Yo = 7;

    private readonly string _base = Guid.NewGuid().ToString();
    private readonly TestApplicationDbContext _db;
    private readonly TestAdminDbContext _admin = TestAdminDbContext.Create();
    private readonly Dictionary<string, object> _cache = [];
    private int _usuario = Yo;

    public ConversacionesDelAsistenteTests()
    {
        _db = TestDbContextFactory.Create(_base);
        _admin.AssistantModelRates.Add(new AssistantModelRate
        {
            Model = new AssistantTenantSetting().Model, ValidFrom = new DateOnly(2026, 1, 1), InputPerMillion = 1000m, OutputPerMillion = 0m, LongRequestFactor = 1m,
        });
        _admin.SaveChanges();
        Parametro(ParametrosDelAsistente.Encendido, "true");
    }

    private void Parametro(string clave, string valor)
    {
        _db.ParameterVersions.Add(new ParameterVersion
        {
            Module = ParametrosDelAsistente.Modulo, Key = clave, ScopeKind = ParameterScopeKind.None, Value = valor, ValidFrom = new DateOnly(2026, 1, 1), Reason = "prueba", CreatedBy = "prueba",
        });
        _db.SaveChanges();
    }

    private sealed class Piezas
    {
        public required LectorDeSituacionDelAsistente Situacion { get; init; }
        public required AnswerQuestionStreamHandler Responder { get; init; }
        public required IActorActual Actor { get; init; }
        public required IDateTimeService Reloj { get; init; }
        public required ConsolidadorDeUso Consolidador { get; init; }
        public required MemoriaCorta Memoria { get; init; }
    }

    private Piezas Armar(ModeloDePrueba modelo, decimal? topeGlobal = null)
    {
        var reloj = Substitute.For<IDateTimeService>();
        reloj.UtcNow.Returns(Ahora);
        reloj.HoyLocal.Returns(new DateOnly(2026, 12, 22));
        var actor = Substitute.For<IActorActual>();
        actor.ObtenerAsync(Arg.Any<CancellationToken>()).Returns(_ => new Actor(ActorKind.Person, _usuario, Guid.NewGuid(), null, "Quien pregunta", null, default, "", null, null));
        var permisos = Substitute.For<ICurrentUserPermissions>();
        permisos.ListAsync(Arg.Any<CancellationToken>()).Returns([PermisosDelAsistente.Use, PermisosDelAsistente.ReadData, "Receipts.View"]);
        var cache = new CacheEnMemoria(_cache);
        var situacion = new LectorDeSituacionDelAsistente(_db, _admin, CooperativaDePrueba.Actual, actor, permisos, new LectorDeParametros(_db), modelo, cache, reloj,
            new LimitesDeLaPlataforma { TopeGlobalMensualUsd = topeGlobal });
        var orquestador = new OrquestadorDelAsistente(modelo, new InstruccionesDelAsistente(Conocimiento),
            new HerramientasDelAsistente(Conocimiento, new LecturasDePrueba(new(403, null, "no"))), Conocimiento, new VerificadorDeEnlaces(Conocimiento),
            NullLogger<OrquestadorDelAsistente>.Instance);
        var consolidador = new ConsolidadorDeUso(_db, _admin, CooperativaDePrueba.Actual, NullLogger<ConsolidadorDeUso>.Instance);
        var memoria = new MemoriaCorta(cache);
        return new Piezas
        {
            Situacion = situacion, Actor = actor, Reloj = reloj, Consolidador = consolidador, Memoria = memoria,
            Responder = new AnswerQuestionStreamHandler(_db, _admin, situacion, orquestador, Conocimiento, memoria, consolidador, permisos, reloj,
                new ServiceCollection().BuildServiceProvider(), NullLogger<AnswerQuestionStreamHandler>.Instance),
        };
    }

    private async Task<Guid> EmpezarAsync(Piezas p) =>
        (await new StartConversationCommandHandler(_db, p.Situacion, p.Reloj).Handle(new StartConversationCommand { OperationKey = Guid.NewGuid() }, default)).Value.ConversationPublicId;

    private Task<Result<PreguntaRecibida>> RecibirAsync(Piezas p, Guid conversacion, string texto) =>
        new AskAssistantCommandHandler(_db, p.Situacion, p.Reloj).Handle(new AskAssistantCommand(conversacion, texto, "/recaudo/recibos?x=1"), default);

    private static async Task<List<EventoDelAsistente>> ResponderAsync(Piezas p, Guid conversacion, PreguntaRecibida recibida, string texto)
    {
        var eventos = new List<EventoDelAsistente>();
        await foreach (var e in p.Responder.Handle(new AnswerQuestionStream(conversacion, recibida.MessagePublicId, texto, new PantallaDelUsuario("/recaudo/recibos", null, null, null),
            recibida.Level, recibida.Aviso), default)) eventos.Add(e);
        return eventos;
    }

    private async Task<(Guid Conversacion, EventoFin Fin)> PreguntarAsync(Piezas p, string texto = "¿Cómo anulo?", Guid? conversacion = null)
    {
        var id = conversacion ?? await EmpezarAsync(p);
        var recibida = await RecibirAsync(p, id, texto);
        recibida.IsSuccess.Should().BeTrue();
        return (id, (await ResponderAsync(p, id, recibida.Value, texto)).OfType<EventoFin>().Single());
    }

    [Fact]
    public async Task Guarda_la_pregunta_la_respuesta_y_su_costo()
    {
        var p = Armar(new ModeloDePrueba(Dice("Pulse Anular.")));
        var (id, fin) = await PreguntarAsync(p);
        fin.Texto.Should().Be("Pulse Anular.");
        var c = (await new GetConversationQueryHandler(_db, p.Actor).Handle(new GetConversationQuery(id), default)).Value;
        c.Titulo.Should().Be("¿Cómo anulo?");
        c.Mensajes.Select(m => m.Texto).Should().Equal("¿Cómo anulo?", "Pulse Anular.");
        var respuesta = await _db.AssistantMessages.SingleAsync(m => m.Role == AssistantRole.Assistant);
        respuesta.CostUsd.Should().Be(1m);
        respuesta.ScreenRoute.Should().Be("/recaudo/recibos");
        (await _admin.AssistantUsage.SingleAsync()).Should().Match<AssistantUsage>(u => u.Questions == 1 && u.Users == 1 && u.CostUsd == 1m);
    }

    [Fact]
    public async Task Repetir_la_misma_pregunta_no_vuelve_a_llamar_al_modelo()
    {
        var modelo = new ModeloDePrueba(Dice("Pulse Anular."));
        var p = Armar(modelo);
        var id = await EmpezarAsync(p);
        var recibida = (await RecibirAsync(p, id, "¿Cómo?")).Value;
        await ResponderAsync(p, id, recibida, "¿Cómo?");
        (await ResponderAsync(p, id, recibida, "¿Cómo?")).Should().ContainSingle().Which.Should().BeOfType<EventoFin>().Which.Texto.Should().Be("Pulse Anular.");
        modelo.Recibidas.Should().ContainSingle();
    }

    [Fact]
    public async Task Apagado_o_sin_modelo_no_recibe_preguntas()
    {
        var p = Armar(new ModeloDePrueba(Dice("x")));
        var id = await EmpezarAsync(p);
        (await RecibirAsync(Armar(new ModeloDePrueba(Dice("x")) { Disponible = false }), id, "a")).Error.Code.Should().Be("Assistant.Unavailable");
        _db.ParameterVersions.RemoveRange(_db.ParameterVersions);
        await _db.SaveChangesAsync();
        (await RecibirAsync(Armar(new ModeloDePrueba(Dice("x"))), id, "a")).Error.Code.Should().Be("Assistant.Off");
    }

    [Fact]
    public async Task Al_tope_del_mes_guia_y_no_lee_o_se_detiene()
    {
        Parametro(ParametrosDelAsistente.TopeMensualUsd, "1");
        var p = Armar(new ModeloDePrueba(Dice("x")));
        var (id, _) = await PreguntarAsync(p);
        var recibida = (await RecibirAsync(p, id, "otra")).Value;
        recibida.Level.Should().Be(1);
        recibida.Aviso.Should().NotBeNull();
        Parametro(ParametrosDelAsistente.AlLlegarAlTope, ParametrosDelAsistente.Detener);
        (await RecibirAsync(Armar(new ModeloDePrueba(Dice("x"))), id, "otra")).Error.Code.Should().Be("Assistant.Limit.Monthly");
    }

    [Fact]
    public async Task El_tope_por_dia_es_de_cada_usuario_y_el_global_de_todos()
    {
        Parametro(ParametrosDelAsistente.PreguntasPorUsuarioAlDia, "1");
        var p = Armar(new ModeloDePrueba(Dice("x")));
        var (id, _) = await PreguntarAsync(p);
        (await RecibirAsync(p, id, "otra")).Error.Code.Should().Be("Assistant.Limit.Daily");
        _usuario = 8;
        await PreguntarAsync(p);
        _usuario = 9;
        var conTope = Armar(new ModeloDePrueba(Dice("x")), topeGlobal: 2m);
        (await RecibirAsync(conTope, await EmpezarAsync(conTope), "a")).Error.Code.Should().Be("Assistant.Limit.Platform");
    }

    [Fact]
    public async Task Una_conversacion_ajena_no_se_ve_ni_se_usa_ni_se_borra()
    {
        var p = Armar(new ModeloDePrueba(Dice("x")));
        var (id, fin) = await PreguntarAsync(p);
        _usuario = 8;
        (await RecibirAsync(p, id, "a")).Error.Code.Should().Be("Assistant.Conversation.NotFound");
        (await new GetConversationQueryHandler(_db, p.Actor).Handle(new GetConversationQuery(id), default)).IsFailure.Should().BeTrue();
        (await new ListConversationsQueryHandler(_db, p.Actor).Handle(new ListConversationsQuery(), default)).Value.Should().BeEmpty();
        (await new DeleteConversationCommandHandler(_db, p.Actor, CooperativaDePrueba.Actual, p.Memoria, p.Reloj).Handle(new DeleteConversationCommand(id), default)).IsFailure.Should().BeTrue();
        (await new RateAnswerCommandHandler(_db, p.Actor).Handle(new RateAnswerCommand(fin.MensajePublicId!.Value, true, null), default)).IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Sin_guardar_texto_la_base_queda_sin_texto_y_se_puede_repreguntar()
    {
        Parametro(ParametrosDelAsistente.GuardarTexto, "false");
        var modelo = new ModeloDePrueba(Dice("Pulse Anular."));
        var p = Armar(modelo);
        var (id, _) = await PreguntarAsync(p, "¿Cómo anulo?");
        (await _db.AssistantMessages.AllAsync(m => m.Text == null)).Should().BeTrue();
        (await _db.AssistantConversations.SingleAsync()).Title.Should().BeNull();
        await PreguntarAsync(p, "¿y después?", id);
        modelo.Recibidas[^1].Turnos.Should().HaveCount(3, "el hilo vive en la memoria corta");
    }

    [Fact]
    public async Task Borrar_vacia_el_texto_y_conserva_el_gasto()
    {
        var p = Armar(new ModeloDePrueba(Dice("x")));
        var (id, fin) = await PreguntarAsync(p);
        await new RateAnswerCommandHandler(_db, p.Actor).Handle(new RateAnswerCommand(fin.MensajePublicId!.Value, false, "faltó un paso"), default);
        (await new DeleteConversationCommandHandler(_db, p.Actor, CooperativaDePrueba.Actual, p.Memoria, p.Reloj).Handle(new DeleteConversationCommand(id), default)).IsSuccess.Should().BeTrue();
        (await _db.AssistantConversations.CountAsync()).Should().Be(0);
        (await _db.AssistantMessages.IgnoreQueryFilters().AllAsync(m => m.Text == null)).Should().BeTrue();
        (await _db.AssistantFeedback.IgnoreQueryFilters().SingleAsync()).Comment.Should().BeNull();
        (await LectorDeSituacionDelAsistente.GastoDelMesAsync(_db, new DateOnly(2026, 12, 22), default)).Should().Be(1m);
    }

    [Fact]
    public async Task Al_vencer_la_retencion_se_vacia_el_texto_y_quedan_las_cifras()
    {
        var vieja = AssistantConversation.Nueva(Yo, Ahora.AddDays(-91));
        _db.AssistantMessages.Add(AssistantMessage.Pregunta(vieja, "vieja", "vieja", "/x", 1, Ahora.AddDays(-91)));
        await _db.SaveChangesAsync();
        var p = Armar(new ModeloDePrueba(Dice("x")));
        await PreguntarAsync(p, "nueva");
        (await new MaintainAssistantCommandHandler(_db, new LectorDeParametros(_db), p.Consolidador, p.Reloj).Handle(new MaintainAssistantCommand(), default))
            .Value.ConversacionesDepuradas.Should().Be(1);
        (await _db.AssistantMessages.Where(m => m.Text != null).Select(m => m.Text).ToListAsync()).Should().BeEquivalentTo("nueva", "x");
    }

    [Fact]
    public void El_texto_no_sale_al_serializar_el_comando()
    {
        var json = JsonSerializer.Serialize(new AskAssistantCommand(Guid.NewGuid(), "mi secreto", "/x"));
        json.Should().NotContain("secreto").And.Contain("huella");
    }

    private sealed class CacheEnMemoria(Dictionary<string, object> datos) : ICacheService
    {
        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) => Task.FromResult(datos.TryGetValue(key, out var v) ? (T?)v : default);
        public Task SetAsync<T>(string key, T value, TimeSpan? expiration = null, CancellationToken cancellationToken = default) { datos[key] = value!; return Task.CompletedTask; }
        public Task RemoveAsync(string key, CancellationToken cancellationToken = default) { datos.Remove(key); return Task.CompletedTask; }
        public Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
