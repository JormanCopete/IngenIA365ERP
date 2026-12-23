using System.Runtime.CompilerServices;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Helpers;
using Anthropic.Models.Messages;
using IngenIA365ERP.Application.Assistant.Modelo;
using IngenIA365ERP.Domain.Assistant;
using Microsoft.Extensions.Options;

namespace IngenIA365ERP.LanguageModels;

/// <summary>
/// El adaptador al proveedor del modelo (feature 041, plan §3.2). Una llamada en flujo por vuelta, con las instrucciones fijas en la caché del
/// proveedor. El modelo piensa por su cuenta; lo que pensó se le devuelve sin tocar dentro de la misma respuesta y no se muestra ni se guarda.
/// </summary>
public sealed class ModeloClaude(IOptions<OpcionesDelModelo> opciones) : IModeloDeLenguaje
{
    private readonly AnthropicClient _cliente = new()
    {
        ApiKey = opciones.Value.LlaveDelProveedor, MaxRetries = 2, Timeout = TimeSpan.FromSeconds(opciones.Value.SegundosDeEspera),
    };

    public bool Disponible => true;

    public async IAsyncEnumerable<EventoDelModelo> ResponderAsync(PeticionAlModelo peticion, [EnumeratorCancellation] CancellationToken ct)
    {
        var agregador = new MessageContentAggregator();
        await using var flujo = _cliente.Messages.CreateStreaming(Traducir(peticion), ct).CollectAsync(agregador).GetAsyncEnumerator(ct);
        while (true)
        {
            string? pedazo = null;
            try
            {
                if (!await flujo.MoveNextAsync()) break;
                if (flujo.Current.TryPickContentBlockDelta(out var cambio) && cambio.Delta.TryPickText(out var texto)) pedazo = texto.Text;
            }
            catch (Exception ex) when (EsDelProveedor(ex, ct))
            {
                throw new ModeloNoDisponibleException(ex.GetType().Name, "El proveedor del modelo no respondió.", ex);
            }
            if (!string.IsNullOrEmpty(pedazo)) yield return new PedazoDeTexto(pedazo);
        }

        Message mensaje;
        try { mensaje = agregador.Message(); }
        catch (AnthropicException ex) { throw new ModeloNoDisponibleException("RespuestaIncompleta", "La respuesta del modelo llegó incompleta.", ex); }
        yield return new RespuestaDelModelo(mensaje.Content.Select(Traducir).ToList(), Motivo(mensaje.StopReason?.Raw()), new ConsumoDelModelo(
            (int)mensaje.Usage.InputTokens, (int)(mensaje.Usage.CacheCreationInputTokens ?? 0), (int)(mensaje.Usage.CacheReadInputTokens ?? 0),
            (int)mensaje.Usage.OutputTokens));
    }

    private static bool EsDelProveedor(Exception ex, CancellationToken ct) =>
        ex is AnthropicException or HttpRequestException or IOException || (ex is OperationCanceledException && !ct.IsCancellationRequested);

    private static MotivoDeParada Motivo(string? motivo) => motivo switch
    {
        "end_turn" or "stop_sequence" => MotivoDeParada.Terminado,
        "tool_use" => MotivoDeParada.PideHerramienta,
        "max_tokens" or "model_context_window_exceeded" => MotivoDeParada.LimiteDeSalida,
        "refusal" => MotivoDeParada.Negativa,
        _ => MotivoDeParada.Otro,
    };

    private MessageCreateParams Traducir(PeticionAlModelo p) => new()
    {
        Model = p.Modelo,
        MaxTokens = p.MaximoDeSalida,
        System = new List<TextBlockParam>
        {
            // La marca de caché cubre las herramientas y estas instrucciones; lo del usuario va después y no la invalida.
            new() { Text = p.InstruccionesFijas, CacheControl = new CacheControlEphemeral() },
            new() { Text = p.Usuario },
        },
        Tools = p.Herramientas.Select(Traducir).ToList(),
        Messages = p.Turnos.Select(Traducir).ToList(),
        OutputConfig = new OutputConfig
        {
            Effort = opciones.Value.Esfuerzo.ToLowerInvariant() switch { "low" => Effort.Low, "high" => Effort.High, _ => Effort.Medium },
        },
    };

    private static MessageParam Traducir(TurnoDelModelo t)
    {
        List<ContentBlockParam> bloques = t.Bloques.Select(Traducir).ToList();
        return t.Papel == PapelDelTurno.Usuario ? new UserMessageParam { Content = bloques } : new AssistantMessageParam { Content = bloques };
    }

    private static ToolUnion Traducir(HerramientaDelModelo h)
    {
        var esquema = JsonSerializer.Deserialize<JsonElement>(h.EsquemaJson);
        return new Tool
        {
            Name = h.Nombre,
            Description = h.Descripcion,
            InputSchema = new InputSchema
            {
                Properties = esquema.TryGetProperty("properties", out var propiedades)
                    ? propiedades.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.Clone()) : new Dictionary<string, JsonElement>(),
                Required = esquema.TryGetProperty("required", out var requeridas) ? requeridas.EnumerateArray().Select(x => x.GetString()!).ToList() : [],
            },
        };
    }

    private static ContentBlockParam Traducir(BloqueDelModelo b) => b switch
    {
        BloqueDeTexto t => new TextBlockParam { Text = t.Texto },
        BloqueDeHerramienta h => new ToolUseBlockParam
        {
            ID = h.Id, Name = h.Nombre, Input = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(h.EntradaJson) ?? [],
        },
        BloqueDeResultado r => new ToolResultBlockParam { ToolUseID = r.Id, Content = r.Contenido, IsError = r.EsError },
        BloqueOpaco o => new ContentBlockParam(JsonSerializer.Deserialize<JsonElement>(o.Json)),
        _ => throw new NotSupportedException(b.GetType().Name),
    };

    private static BloqueDelModelo Traducir(ContentBlock b)
    {
        if (b.TryPickText(out var texto)) return new BloqueDeTexto(texto.Text);
        if (b.TryPickToolUse(out var uso)) return new BloqueDeHerramienta(uso.ID, uso.Name, JsonSerializer.Serialize(uso.Input));
        return new BloqueOpaco(b.Json.GetRawText());
    }
}
