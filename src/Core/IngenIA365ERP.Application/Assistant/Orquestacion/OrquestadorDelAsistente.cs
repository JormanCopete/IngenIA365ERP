using System.Diagnostics;
using System.Text;
using IngenIA365ERP.Application.Assistant.Conocimiento;
using IngenIA365ERP.Application.Assistant.Modelo;
using IngenIA365ERP.Domain.Assistant;
using IngenIA365ERP.Domain.Entities.Assistant;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.Assistant.Orquestacion;

/// <summary>Un turno anterior de la conversación, con los nombres reales; se oculta otra vez al enviarlo.</summary>
public sealed record TurnoAnterior(AssistantRole Papel, string Texto);

/// <summary>Cómo terminó una respuesta: lo que se muestra, lo que se guarda y lo que costó.</summary>
public sealed record RespuestaArmada(string Texto, AssistantStopReason Motivo, bool Dudosa, ConsumoDelModelo Consumo, decimal CostoUsd, int DuracionMs, int? PrimerTextoMs);

/// <summary>
/// El bucle con el modelo (feature 041, plan §3.1): arma la petición, ejecuta las herramientas que pide, oculta y repone identidades, verifica
/// cifras y enlaces. No guarda nada: eso es de quien lo llama.
/// </summary>
public sealed class OrquestadorDelAsistente(
    IModeloDeLenguaje modelo, InstruccionesDelAsistente instrucciones, HerramientasDelAsistente herramientas, BaseDeConocimiento conocimiento,
    VerificadorDeEnlaces enlaces, ILogger<OrquestadorDelAsistente> logger)
{
    public const int MaximoDeVueltas = 6;
    public const int MaximoDeSalida = 4_000;
    private const int LargoDeTurnoAnterior = 3_000;

    private const string SinRespuesta = "No pude armar una respuesta para esa pregunta. Pruebe con otras palabras o abra el manual en «¿Cómo se hace?».";
    private const string Negativa = "No puedo ayudar con esa pregunta. Le ayudo con el uso del sistema y con los informes que usted puede ver.";

    public async Task<RespuestaArmada> ResponderAsync(
        string pregunta, IReadOnlyList<TurnoAnterior> anteriores, TrabajoDeRespuesta trabajo, string nombreDelModelo, TarifaDelModelo tarifa, DateOnly hoy,
        Func<EventoDelAsistente, ValueTask> emitir, CancellationToken ct)
    {
        var reloj = Stopwatch.StartNew();
        int? primerTexto = null;
        var consumo = default(ConsumoDelModelo);
        var costo = 0m;
        var motivo = AssistantStopReason.Failed;
        var texto = new StringBuilder();

        var turnos = Historial(anteriores, trabajo.Enmascarador);
        var oculta = trabajo.Enmascarador.EnTexto(pregunta);
        turnos.Add(TurnoDelModelo.Usuario(oculta));
        trabajo.Leido.AddRange(turnos.SelectMany(t => t.Bloques.OfType<BloqueDeTexto>()).Select(b => b.Texto));
        var peticion = new PeticionAlModelo(nombreDelModelo, instrucciones.Texto, ContextoDelUsuario.Armar(conocimiento, hoy, trabajo),
            instrucciones.Herramientas(trabajo.Nivel), turnos, MaximoDeSalida);
        trabajo.Leido.Add(peticion.Usuario);

        try
        {
            for (var vuelta = 1; vuelta <= MaximoDeVueltas; vuelta++)
            {
                if (texto.Length > 0) await emitir(new EventoTexto(string.Empty, Reinicia: true));
                texto.Clear();
                var reponedor = new ReponedorEnFlujo(trabajo.Enmascarador);
                RespuestaDelModelo? respuesta = null;
                await foreach (var evento in modelo.ResponderAsync(peticion with { Turnos = turnos }, ct))
                {
                    if (evento is PedazoDeTexto pedazo)
                    {
                        primerTexto ??= (int)reloj.ElapsedMilliseconds;
                        texto.Append(pedazo.Texto);
                        if (reponedor.Agregar(pedazo.Texto) is { Length: > 0 } visible) await emitir(new EventoTexto(visible));
                    }
                    else if (evento is RespuestaDelModelo completa)
                    {
                        respuesta = completa;
                    }
                }
                if (reponedor.Terminar() is { Length: > 0 } resto) await emitir(new EventoTexto(resto));
                if (respuesta is null) break;
                consumo += respuesta.Consumo;
                // El tramo largo de la tarifa se juzga por petición: el costo se suma llamada a llamada.
                costo += tarifa.Costo(respuesta.Consumo);

                var pedidos = respuesta.Bloques.OfType<BloqueDeHerramienta>().ToList();
                if (respuesta.Motivo != MotivoDeParada.PideHerramienta || pedidos.Count == 0)
                {
                    motivo = respuesta.Motivo switch
                    {
                        MotivoDeParada.Negativa => AssistantStopReason.Refused,
                        MotivoDeParada.LimiteDeSalida => AssistantStopReason.MaxTokens,
                        _ => AssistantStopReason.Completed,
                    };
                    break;
                }

                turnos.Add(new TurnoDelModelo(PapelDelTurno.Asistente, respuesta.Bloques));
                var resultados = new List<BloqueDelModelo>();
                foreach (var pedido in pedidos)
                {
                    await emitir(new EventoEstado(HerramientasDelAsistente.EstadoDe(pedido.Nombre)));
                    var fuentes = trabajo.Fuentes.Count;
                    resultados.Add(await herramientas.EjecutarAsync(pedido, trabajo, ct));
                    foreach (var fuente in trabajo.Fuentes.Skip(fuentes).ToList()) await emitir(new EventoFuente(fuente));
                }
                if (vuelta == MaximoDeVueltas - 1) resultados.Add(new BloqueDeTexto("No consulte más: responda ahora con lo que ya leyó."));
                turnos.Add(new TurnoDelModelo(PapelDelTurno.Usuario, resultados));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            motivo = AssistantStopReason.Cancelled;
        }
        catch (ModeloNoDisponibleException ex)
        {
            logger.LogWarning(ex, "[Asistente.ModeloFallo] {Codigo}", ex.Codigo);
            motivo = AssistantStopReason.Failed;
        }

        // Las cifras se comprueban antes de reponer las identidades: un documento real no es una cifra del informe.
        var crudo = texto.ToString().Trim();
        var dudosa = VerificadorDeCifras.SinRespaldo(crudo, trabajo.Leido).Count > 0;
        var final = enlaces.Limpiar(trabajo.Enmascarador.Reponer(crudo), trabajo.Permisos);
        if (motivo == AssistantStopReason.Refused) final = Negativa;
        else if (final.Length == 0 && motivo is AssistantStopReason.Completed or AssistantStopReason.MaxTokens) final = SinRespuesta;
        else if (motivo == AssistantStopReason.Failed && consumo.Salida > 0 && final.Length == 0) (final, motivo) = (SinRespuesta, AssistantStopReason.Completed);
        return new RespuestaArmada(final, motivo, dudosa, consumo, costo, (int)reloj.ElapsedMilliseconds, primerTexto);
    }

    private static List<TurnoDelModelo> Historial(IReadOnlyList<TurnoAnterior> anteriores, EnmascaradorDeIdentidades enmascarador)
    {
        // La API pide que empiece el usuario y que los papeles alternen: una pregunta sin respuesta se descarta.
        var turnos = new List<TurnoDelModelo>();
        for (var i = 0; i + 1 < anteriores.Count; i++)
        {
            if (anteriores[i].Papel != AssistantRole.User || anteriores[i + 1].Papel != AssistantRole.Assistant) continue;
            var respuesta = enmascarador.EnTexto(anteriores[i + 1].Texto);
            var pregunta = enmascarador.EnTexto(anteriores[i].Texto);
            if (string.IsNullOrWhiteSpace(respuesta) || string.IsNullOrWhiteSpace(pregunta)) continue;
            turnos.Add(TurnoDelModelo.Usuario(Recortar(pregunta)));
            turnos.Add(TurnoDelModelo.Asistente(Recortar(respuesta)));
            i++;
        }
        return turnos;
    }

    private static string Recortar(string s) => s.Length <= LargoDeTurnoAnterior ? s : s[..LargoDeTurnoAnterior] + "…";
}
