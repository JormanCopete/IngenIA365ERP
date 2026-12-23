using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Calendar;
using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Common.Calendar;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// Los documentos soporte semanales que siguen en borrador cuando ya llegó el último día hábil de su semana (feature 039, D2; Res. 167/2021): avisa a
/// quien confirma, una alerta por documento, y no bloquea nada. Confirmarlo o descartarlo la atiende. (nuevo)
/// </summary>
public sealed class RevisionDeSoportesSemanales(IApplicationDbContext db, IDateTimeService reloj, ICalendarioHabil calendarios, IAlertas alertas)
{
    public static string ClaveDeLaAlerta(Guid documento) => $"SoporteSemanal:{documento:D}";

    /// <summary>Una pasada: cuántas alertas levantó o repitió.</summary>
    public async Task<int> RevisarAsync(CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var abiertos = await db.ServiceInvoices.AsNoTracking().Include(f => f.Supplier).Include(f => f.Branch)
            .Where(f => f.Kind == ServiceInvoiceKind.SupportDocument && f.Status == ServiceInvoiceStatus.Draft && f.PeriodFrom != null).ToListAsync(ct);
        if (abiertos.Count == 0) return 0;

        var desde = abiertos.Min(f => f.PeriodFrom!.Value);
        var calendario = await calendarios.ObtenerAsync(desde, abiertos.Max(f => f.PeriodFrom!.Value).AddDays(6), DiasDeDescanso.SabadoYDomingo, ct: ct);
        var levantadas = 0;
        foreach (var f in abiertos)
        {
            var limite = UltimoHabil(calendario, f.PeriodFrom!.Value);
            if (hoy < limite) continue;
            var proveedor = ConstructorDeFactura.NombreDe(f.Supplier!);
            var r = await alertas.LevantarAsync(new AlertaALevantar(TiposDeAlerta.SoporteSemanalSinConfirmar, $"Documento soporte semanal de {proveedor} sin confirmar",
                $"El documento soporte de {proveedor} de la semana del {f.PeriodFrom:dd/MM/yyyy} sigue en borrador; debe emitirse a más tardar el {limite:dd/MM/yyyy}. Confírmelo en Contabilidad > Facturas de servicios.",
                "ServiceInvoice", f.PublicId, DedupKey: ClaveDeLaAlerta(f.PublicId), ScopeBranchPublicId: f.Branch?.PublicId), ct);
            if (r.IsSuccess) levantadas++;
        }
        return levantadas;
    }

    /// <summary>El último día hábil de la semana que empieza en <paramref name="lunes"/>; el viernes si toda la semana es festiva.</summary>
    public static DateOnly UltimoHabil(CalendarioHabil calendario, DateOnly lunes)
    {
        for (var dia = lunes.AddDays(6); dia >= lunes; dia = dia.AddDays(-1))
            if (calendario.EsHabil(dia)) return dia;
        return lunes.AddDays(4);
    }
}

/// <summary>La tarea diaria de las facturas de servicios (feature 039, D2), antes de la jornada. Repetirla sólo suma la ocurrencia de la misma alerta. (nuevo)</summary>
public sealed class TareaDeFacturasDeServicios : ITareaProgramada
{
    public static readonly TimeOnly HoraDeInicio = new(6, 0);

    public string Nombre => "contabilidad.facturas-de-servicios";

    public bool DebeCorrer(DateTimeOffset ahoraLocal, DateTimeOffset? ultimaCorrida) =>
        TimeOnly.FromTimeSpan(ahoraLocal.TimeOfDay) >= HoraDeInicio
        && (ultimaCorrida is null || DateOnly.FromDateTime(ultimaCorrida.Value.DateTime) < DateOnly.FromDateTime(ahoraLocal.DateTime));

    public async Task EjecutarAsync(IServiceProvider servicios, CancellationToken ct)
    {
        await servicios.GetRequiredService<RevisionDeSoportesSemanales>().RevisarAsync(ct);
        await servicios.GetRequiredService<RevisionDeRadianDeServicios>().RevisarAsync(ct);
    }
}
