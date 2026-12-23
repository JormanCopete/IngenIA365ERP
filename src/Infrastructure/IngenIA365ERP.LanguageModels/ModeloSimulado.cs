using System.Runtime.CompilerServices;
using System.Text.Json;
using IngenIA365ERP.Application.Assistant.Modelo;
using IngenIA365ERP.Domain.Assistant;

namespace IngenIA365ERP.LanguageModels;

/// <summary>
/// Un modelo de mentira para desarrollo y QA sin llave (feature 041): recorre el camino real —pide una herramienta, lee su resultado y contesta
/// en pedazos— sin llamar a nadie. Dice siempre que es una respuesta de prueba, para que nadie la tome por buena.
/// </summary>
public sealed class ModeloSimulado : IModeloDeLenguaje
{
    public bool Disponible => true;

    public async IAsyncEnumerable<EventoDelModelo> ResponderAsync(PeticionAlModelo peticion, [EnumeratorCancellation] CancellationToken ct)
    {
        var ultimo = peticion.Turnos[^1];
        var resultado = ultimo.Bloques.OfType<BloqueDeResultado>().LastOrDefault();
        if (resultado is null)
        {
            var pregunta = ultimo.Bloques.OfType<BloqueDeTexto>().LastOrDefault()?.Texto ?? string.Empty;
            var lee = peticion.Herramientas.Any(h => h.Nombre == "leer_pantalla_actual")
                      && (pregunta.Contains("explica", StringComparison.OrdinalIgnoreCase) || pregunta.Contains("explíq", StringComparison.OrdinalIgnoreCase) || pregunta.Contains("explícame", StringComparison.OrdinalIgnoreCase));
            var bloque = lee
                ? new BloqueDeHerramienta("sim_1", "leer_pantalla_actual", "{}")
                : new BloqueDeHerramienta("sim_1", "buscar_guias", JsonSerializer.Serialize(new { consulta = pregunta }));
            yield return new RespuestaDelModelo([bloque], MotivoDeParada.PideHerramienta, new ConsumoDelModelo(400, 0, 8000, 40));
            yield break;
        }
        // Después de buscar abre la primera guía, como haría el modelo: así la respuesta trae su fuente.
        if (resultado.Id == "sim_1" && resultado.Contenido.IndexOf(" | ", StringComparison.Ordinal) is > 0 and < 100 && peticion.Turnos[^2].Bloques.OfType<BloqueDeHerramienta>().Any(h => h.Nombre == "buscar_guias"))
        {
            var id = resultado.Contenido[..resultado.Contenido.IndexOf(" | ", StringComparison.Ordinal)].Trim();
            yield return new RespuestaDelModelo([new BloqueDeHerramienta("sim_2", "abrir_guia", JsonSerializer.Serialize(new { id }))], MotivoDeParada.PideHerramienta, new ConsumoDelModelo(700, 0, 8000, 30));
            yield break;
        }

        var texto = "**Respuesta de prueba** (el asistente está en modo simulado, sin modelo).\n\nEsto es lo que habría leído para contestar:\n\n"
                    + (resultado.Contenido.Length <= 900 ? resultado.Contenido : resultado.Contenido[..900] + "…");
        foreach (var pedazo in texto.Chunk(24))
        {
            await Task.Delay(15, ct);
            yield return new PedazoDeTexto(new string(pedazo));
        }
        yield return new RespuestaDelModelo([new BloqueDeTexto(texto)], MotivoDeParada.Terminado, new ConsumoDelModelo(1200, 0, 8000, 220));
    }
}

/// <summary>Sin proveedor configurado: el asistente lo dice y el resto del ERP sigue igual.</summary>
public sealed class ModeloSinConfigurar : IModeloDeLenguaje
{
    public bool Disponible => false;

    public IAsyncEnumerable<EventoDelModelo> ResponderAsync(PeticionAlModelo peticion, CancellationToken ct) =>
        throw new ModeloNoDisponibleException("SinConfigurar", "El asistente no tiene un modelo configurado en este ambiente.");
}
