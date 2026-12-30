using System.Diagnostics;
using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Payroll.ElectronicPayroll;
using IngenIA365ERP.ElectronicInvoicing.Channels;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IngenIA365ERP.ElectronicInvoicing.Processor;

/// <summary>
/// La cola de la nómina electrónica: por cada cooperativa activa toma el arrendamiento <c>payroll.electronic</c> y manda
/// <see cref="ProcessElectronicPayrollCommand"/> por cada documento que la responsable pidió transmitir y ya le toca. No decide nada ni
/// escribe por su cuenta. Mismo patrón y mismos tiempos (<c>ElectronicInvoicing:Processor</c>) que
/// <see cref="ProcesadorDeDocumentosElectronicos"/>; sin aviso por la mensajería, porque aquí nadie espera la respuesta en una caja.
/// </summary>
public sealed class ProcesadorDeNominaElectronica(
    IServiceScopeFactory ambitos, IEjecutorEnCooperativa ejecutor, IDateTimeService reloj, IOptions<ElectronicInvoicingOptions> opciones,
    ILogger<ProcesadorDeNominaElectronica> logger, Func<bool>? baseLista = null) : BackgroundService
{
    private static readonly string Origen = Actor.OrigenDeTarea(NombresDeArrendamiento.NominaElectronica);

    private OpcionesDelProcesador Opciones => opciones.Value.Processor;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var ciclo = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, Opciones.IntervalSeconds)));
        try
        {
            while (await ciclo.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await CorrerUnaPasadaAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "[NominaElectronica.PasadaFallida] La pasada falló; se reintenta en la siguiente.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // El proceso termina.
        }
    }

    /// <summary>Una pasada por las cooperativas activas. La usan el ciclo y las pruebas.</summary>
    public async Task CorrerUnaPasadaAsync(CancellationToken ct)
    {
        if (baseLista?.Invoke() == false) return;
        IReadOnlyList<TenantDirectoryEntry> cooperativas;
        await using (var ambito = ambitos.CreateAsyncScope())
            cooperativas = await ambito.ServiceProvider.GetRequiredService<ITenantDirectory>().ListActiveAsync(ct);

        foreach (var cooperativa in cooperativas)
        {
            try
            {
                await CorrerEnAsync(cooperativa, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "[NominaElectronica.CooperativaFallida] {Cooperativa} ({TenantPublicId}) falló; siguen las demás.", cooperativa.Name, cooperativa.PublicId);
            }
        }
    }

    private async Task CorrerEnAsync(TenantDirectoryEntry cooperativa, CancellationToken ct)
    {
        // Primero se mira si hay algo: casi siempre no hay, y así no se escribe un arrendamiento por pasada.
        IReadOnlyList<Guid> documentos = [];
        await EnAsync(cooperativa, async (s, c) => documentos = await ElectronicPayrollQueue.DueAsync(s.GetRequiredService<IApplicationDbContext>(), reloj.UtcNow, Opciones.BatchSize, c), ct);
        if (documentos.Count == 0) return;

        var ttl = TimeSpan.FromSeconds(Math.Max(10, Opciones.LeaseTtlSeconds));
        var tomado = false;
        await EnAsync(cooperativa, async (s, c) => tomado = await s.GetRequiredService<IArrendamientos>().ArrendarAsync(NombresDeArrendamiento.NominaElectronica, ttl, c), ct);
        if (!tomado) return;

        var cronometro = Stopwatch.StartNew();
        try
        {
            foreach (var documento in documentos)
            {
                if (cronometro.Elapsed >= TimeSpan.FromSeconds(Math.Max(1, Opciones.BudgetSeconds))) return;
                var sigue = false;
                await EnAsync(cooperativa, async (s, c) => sigue = await s.GetRequiredService<IArrendamientos>().RenovarAsync(NombresDeArrendamiento.NominaElectronica, ttl, c), ct);
                if (!sigue) return;
                await UnoAsync(cooperativa, documento, ct);
            }
        }
        finally
        {
            await EnAsync(cooperativa, (s, _) => s.GetRequiredService<IArrendamientos>().SoltarAsync(NombresDeArrendamiento.NominaElectronica, CancellationToken.None), CancellationToken.None);
        }
    }

    private async Task UnoAsync(TenantDirectoryEntry cooperativa, Guid documento, CancellationToken ct)
    {
        try
        {
            await EnAsync(cooperativa, async (s, c) =>
            {
                var r = await s.GetRequiredService<ISender>().Send(new ProcessElectronicPayrollCommand(documento), c);
                if (r.IsFailure)
                    logger.LogWarning("[NominaElectronica.IntentoNoHecho] {Cooperativa} {Documento}: {Codigo}", cooperativa.Name, documento, r.Error.Code);
                else if (r.Value.Attempted)
                    logger.LogInformation("[NominaElectronica.Intento] {Cooperativa} {Documento} → {Estado}", cooperativa.Name, documento, r.Value.Status);
            }, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "[NominaElectronica.DocumentoFallido] {Cooperativa} {Documento}: lo retoma otra pasada al vencer su arrendamiento.", cooperativa.Name, documento);
        }
    }

    private Task<ResultadoEnCooperativa> EnAsync(TenantDirectoryEntry cooperativa, Func<IServiceProvider, CancellationToken, Task> trabajo, CancellationToken ct) =>
        ejecutor.EjecutarAsync(cooperativa, Actor.ProcesoDeIntegracion(Origen), Origen, trabajo, ct);
}
