using System.Runtime.CompilerServices;
using System.Text.Json;
using IngenIA365ERP.Application.Assistant.Conocimiento;
using IngenIA365ERP.Application.Assistant.Lecturas;
using IngenIA365ERP.Application.Assistant.Modelo;
using IngenIA365ERP.Domain.Assistant;

namespace IngenIA365ERP.Application.Tests.Assistant;

/// <summary>Un modelo que contesta lo que la prueba le dice, vuelta por vuelta, y guarda lo que se le envió.</summary>
internal sealed class ModeloDePrueba(params Func<PeticionAlModelo, IEnumerable<EventoDelModelo>>[] vueltas) : IModeloDeLenguaje
{
    public static readonly ConsumoDelModelo Consumo = new(1_000, 0, 0, 100);

    public List<PeticionAlModelo> Recibidas { get; } = [];
    public bool Disponible { get; init; } = true;

    /// <summary>Todo lo variable que salió hacia el proveedor.</summary>
    public string Enviado => string.Join("\n", Recibidas.SelectMany(p => p.Turnos.SelectMany(t => t.Bloques).Select(b => b switch
    {
        BloqueDeTexto t => t.Texto, BloqueDeResultado r => r.Contenido, BloqueDeHerramienta h => h.EntradaJson, _ => string.Empty,
    }).Append(p.Usuario)));

    public async IAsyncEnumerable<EventoDelModelo> ResponderAsync(PeticionAlModelo peticion, [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Yield();
        var vuelta = vueltas[Math.Min(Recibidas.Count, vueltas.Length - 1)];
        Recibidas.Add(peticion with { Turnos = [.. peticion.Turnos] });
        foreach (var e in vuelta(peticion))
        {
            ct.ThrowIfCancellationRequested();
            yield return e;
        }
    }

    public static Func<PeticionAlModelo, IEnumerable<EventoDelModelo>> Dice(string texto, MotivoDeParada motivo = MotivoDeParada.Terminado) => _ =>
        [.. texto.Chunk(7).Select(p => new PedazoDeTexto(new string(p))), new RespuestaDelModelo([new BloqueDeTexto(texto)], motivo, Consumo)];

    public static Func<PeticionAlModelo, IEnumerable<EventoDelModelo>> Pide(string herramienta, object entrada) => _ =>
        [new RespuestaDelModelo([new BloqueDeHerramienta("t1", herramienta, JsonSerializer.Serialize(entrada))], MotivoDeParada.PideHerramienta, Consumo)];

    public static readonly BaseDeConocimiento Conocimiento = new(new ContenidoDelConocimiento(
        [
            new("anular-recibo", "Anular un recibo de caja", "Recaudo", "/recaudo/recibos", "Cómo se anula un recibo.", "1. Abra el recibo.\n2. Pulse Anular.", ["anular", "recibo"]),
            new("cerrar-mes", "Cerrar el mes", "Contabilidad", "/contabilidad/cierres", "El cierre mensual.", "1. Abra Cierres.", ["cierre"]),
        ],
        [
            new("Recaudo › Recibos", "/recaudo/recibos", ["Receipts.View"], []),
            new("Contabilidad › Cierres", "/contabilidad/cierres", ["Accounting.Close"], []),
            new("Contabilidad › Comprobantes anulados", "/contabilidad/comprobantes?estado=anulados", [], ["Accounting.View", "Accounting.Post"]),
        ]));

    /// <summary>El sobre de una tabla de informe, como la escribe la API.</summary>
    public static JsonElement Tabla(object tabla) => JsonSerializer.SerializeToElement(tabla, new JsonSerializerOptions(JsonSerializerDefaults.Web));
}

internal sealed class LecturasDePrueba(ResultadoDeLectura resultado) : IEjecutorDeLecturasDelUsuario
{
    public List<(string Clave, IReadOnlyDictionary<string, string> Filtros)> Hechas { get; } = [];

    public Task<ResultadoDeLectura> LeerAsync(LecturaDelAsistente lectura, IReadOnlyDictionary<string, string> filtros, CancellationToken ct)
    {
        Hechas.Add((lectura.Clave, filtros));
        return Task.FromResult(resultado);
    }

    public Task<ResultadoDeLectura> LeerParametroAsync(string modulo, string clave, CancellationToken ct)
    {
        Hechas.Add(($"{modulo}:{clave}", new Dictionary<string, string>()));
        return Task.FromResult(resultado);
    }
}
