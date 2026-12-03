using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Mensajeria;
using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Application.Platform.Modules;
using IngenIA365ERP.Domain.Platform;
using IngenIA365ERP.Persistence.Initialization;
using MediatR;

namespace IngenIA365ERP.API.Integration;

/// <summary>
/// El barrido de las transacciones entrantes (feature 033, I2; plan §3.4). La cola <c>erp.integracion.entrada</c> despierta el trabajo al
/// recibirlo, pero <b>la verdad es la base</b>: cada <c>Integraciones:Procesador:IntervaloSegundos</c> (15) recorre las cooperativas con el módulo
/// <c>INT</c> encendido y procesa lo recibido o por reintentar con su espera cumplida, por <see cref="ProcessInboundTransactionCommand"/>, cada
/// una en su ámbito y con el actor «Proceso de integración». Sin broker, o con un aviso perdido, nada se queda: lo toma aquí. Dos réplicas no
/// procesan la misma: el arrendamiento es por fila. Mide pendientes, edad y detenidas por cooperativa. Desde I4 también confirma el aviso de
/// las facturadas y entrega los webhooks pendientes (<see cref="DeliverInboundWebhookCommand"/>). (nuevo)
/// </summary>
public sealed class BarridoDeEntradas(
    IServiceScopeFactory ambitos,
    IEjecutorEnCooperativa ejecutor,
    DatabaseReadiness baseDeDatos,
    IDateTimeService reloj,
    IConfiguration configuracion,
    IMedidorDeTrabajos medidor,
    ILogger<BarridoDeEntradas> logger) : BackgroundService
{
    public const string Seccion = "Integraciones:Procesador";
    private static readonly string Origen = Actor.OrigenDeTarea("integraciones.entrada");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalo = TimeSpan.FromSeconds(Math.Max(1, configuracion.GetValue($"{Seccion}:IntervaloSegundos", 15)));
        logger.LogInformation("BarridoDeEntradas iniciado: una pasada cada {Segundos} s.", intervalo.TotalSeconds);
        try
        {
            while (!baseDeDatos.IsReady) await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await CorrerUnaPasadaAsync(null, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "[Integracion.Entrada.PasadaFallida] Se reintenta en {Segundos} s.", intervalo.TotalSeconds);
                }
                await Task.Delay(intervalo, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Una pasada por todas las cooperativas, o sólo por una (las e2e, con el barrido apagado).</summary>
    public async Task CorrerUnaPasadaAsync(Guid? soloEsta, CancellationToken ct)
    {
        if (!baseDeDatos.IsReady) return;
        IReadOnlyList<TenantDirectoryEntry> cooperativas;
        await using (var ambito = ambitos.CreateAsyncScope())
        {
            var directorio = ambito.ServiceProvider.GetRequiredService<ITenantDirectory>();
            var modulos = ambito.ServiceProvider.GetRequiredService<IModulosHabilitados>();
            var activas = await directorio.ListActiveAsync(ct);
            var con = new List<TenantDirectoryEntry>();
            foreach (var c in activas.Where(c => soloEsta is null || c.PublicId == soloEsta))
                if (await modulos.EstaHabilitadoAsync(c.PublicId, ModulosHabilitables.IntegracionesEntrada, ct)) con.Add(c);
            cooperativas = con;
        }

        var tanda = Math.Max(1, configuracion.GetValue($"{Seccion}:Tanda", 20));
        foreach (var cooperativa in cooperativas)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                IReadOnlyList<Guid> pendientes = [];
                await ejecutor.EjecutarAsync(cooperativa, Actor.ProcesoDeIntegracion(Origen), Origen, async (s, c) =>
                {
                    var db = s.GetRequiredService<IApplicationDbContext>();
                    pendientes = await TransaccionesEntrantesPorProcesar.ElegiblesAsync(db, reloj.UtcNow, tanda, c);
                    var (cuantas, edad, detenidas) = await TransaccionesEntrantesPorProcesar.EstadoAsync(db, reloj.UtcNow, c);
                    medidor.Estado(TiposDeAviso.ColaEntrada, cooperativa.PublicId, cooperativa.Name, cuantas, edad, detenidas);
                }, ct);

                foreach (var transaccion in pendientes)
                {
                    try
                    {
                        await ejecutor.EjecutarAsync(cooperativa, Actor.ProcesoDeIntegracion(Origen), Origen,
                            (s, c) => s.GetRequiredService<ISender>().Send(new ProcessInboundTransactionCommand(transaccion), c), ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                    {
                        logger.LogError(ex, "[Integracion.Entrada.TransaccionFallida] {Cooperativa} {Transaccion}; siguen las demás.", cooperativa.Name, transaccion);
                    }
                }

                // I4: el aviso que ya se resolvió (avisado o rechazado) y los webhooks pendientes con la espera cumplida.
                IReadOnlyList<Guid> entregas = [];
                await ejecutor.EjecutarAsync(cooperativa, Actor.ProcesoDeIntegracion(Origen), Origen, async (s, c) =>
                {
                    await s.GetRequiredService<ISender>().Send(new ConfirmInboundNoticesCommand(tanda), c);
                    entregas = await ColaDeWebhooks.ElegiblesAsync(s.GetRequiredService<IApplicationDbContext>(), reloj.UtcNow, tanda, c);
                }, ct);
                foreach (var entrega in entregas)
                {
                    try
                    {
                        await ejecutor.EjecutarAsync(cooperativa, Actor.ProcesoDeIntegracion(Origen), Origen,
                            (s, c) => s.GetRequiredService<ISender>().Send(new DeliverInboundWebhookCommand(entrega), c), ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                    {
                        logger.LogError(ex, "[Integracion.Webhook.EntregaFallida] {Cooperativa} {Entrega}; siguen las demás.", cooperativa.Name, entrega);
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogError(ex, "[Integracion.Entrada.CooperativaFallida] {Cooperativa} ({TenantPublicId}); siguen las demás.",
                    cooperativa.Name, cooperativa.PublicId);
            }
        }
    }
}
