using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Engine;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Replay;
using MediatR;

namespace IngenIA365ERP.Application.Lending.Reports.Vistas;

/// <summary>
/// La vista <c>advance-installments</c> (2026-11-29, pedido del dueño para la revisión de la implantación; el «Informe general de cuotas anticipadas»):
/// las cuotas pagadas por adelantado, crédito por crédito. Dos estados, que se eligen con el filtro propio <c>status</c>:
/// <list type="bullet">
/// <item><c>Pending</c>: el anticipo que el crédito guarda al final del rango (<c>to</c>, hoy si no viene), por cuota —y el anticipo general, sin cuota—,
/// con el valor de la cuota y lo que le falta para quedar cubierta. Es el pasivo con el deudor que se aplicará en cada vencimiento.</item>
/// <item><c>Applied</c>: los anticipos que se aplicaron a su cuota en su vencimiento dentro del rango (<c>from</c>–<c>to</c>), con lo que cubrieron y lo que
/// sobró y pasó al anticipo general.</item>
/// </list>
/// Vacío: los dos, cada uno en su sección. Sale de la misma reconstrucción que el estado de cuenta (<see cref="CarteraAlCorte"/>), así que el total por
/// aplicar es la parte de anticipos de la columna «A favor del asociado» del resumen de saldos. El descuento por pago anticipado lo concede la caja y se ve
/// en el recibo de Recaudo, no aquí: Cartera recibe la cuota completa. Trae datos del deudor. (nuevo)
/// </summary>
public sealed record AdvanceInstallmentsReportQuery(FiltrosDeInformeDeCartera Filtros, string? Status) : IRequest<Result<TablaExportable>>;

public sealed class AdvanceInstallmentsReportQueryHandler(
    IApplicationDbContext db,
    IAlcanceDeCartera alcanceDeLaPeticion,
    CargadorDeReconstruccion cargador,
    IDateTimeService reloj) : IRequestHandler<AdvanceInstallmentsReportQuery, Result<TablaExportable>>
{
    public const string Titulo = "Cuotas anticipadas";
    public const string PorAplicar = "Pending";
    public const string Aplicadas = "Applied";
    public const string Todas = "All";

    public static readonly VistaDeInformeDeCartera Vista = VistaDeInformeDeCartera.ConDatosDelDeudor("advance-installments", Titulo,
        "Cuotas pagadas por adelantado: el anticipo por aplicar al final del rango, cuota por cuota (y el anticipo general), y los anticipos que se aplicaron "
        + "a su cuota dentro del rango.", "cuotas-anticipadas", ["from", "to", "branch", "line", "modality"], ["status"]);

    public static readonly IReadOnlyList<ColumnaExportable> Columnas =
    [
        new("Tipo de documento"), new("Documento"), new("Nombre completo"),
        new("Línea"), new("Nombre de la línea"), new("Crédito"), new("Clase (modalidad)"), new("Oficina"),
        new("Estado"), new("Cuota", TipoDeColumna.Entero), new("Vencimiento", TipoDeColumna.Fecha), new("Valor de la cuota", TipoDeColumna.Moneda),
        new("Anticipo", TipoDeColumna.Moneda), new("Falta para cubrirla", TipoDeColumna.Moneda), new("Fecha del anticipo", TipoDeColumna.Fecha),
        new("Fecha de aplicación", TipoDeColumna.Fecha), new("Pasó al anticipo general", TipoDeColumna.Moneda),
        new("_credito", Clave: "_credito"), new("_persona", Clave: "_persona"),
    ];

    private const int ColAnticipo = 12;
    private const int ColFalta = 13;
    private const int ColLiberado = 16;

    public async Task<Result<TablaExportable>> Handle(AdvanceInstallmentsReportQuery request, CancellationToken ct)
    {
        var estado = FiltrosDeInformeDeCartera.Elegir("status", request.Status, [Todas, PorAplicar, Aplicadas], Todas);
        if (estado.IsFailure) return Result.Failure<TablaExportable>(estado.Error);
        var f = request.Filtros;
        var hoy = reloj.HoyLocal;
        var rango = f.ValidarRango(hoy);
        if (rango.IsFailure) return Result.Failure<TablaExportable>(rango.Error);
        var desde = f.Desde(hoy);
        var hasta = f.Hasta(hoy);
        var ambito = await AmbitoDeInformeDeCartera.LeerAsync(db, alcanceDeLaPeticion, f, ct);
        var creditos = await CarteraAlCorte.LeerAsync(db, cargador, ambito, hasta, ct);

        var seccionPorAplicar = $"Por aplicar al {hasta:yyyy-MM-dd}";
        var seccionAplicadas = $"Aplicadas del {desde:yyyy-MM-dd} al {hasta:yyyy-MM-dd}";
        var porAplicar = new List<FilaExportable>();
        var aplicadas = new List<FilaExportable>();
        foreach (var c in creditos.OrderBy(c => c.LineaCodigo, StringComparer.Ordinal).ThenBy(c => c.Credito.Number, StringComparer.Ordinal))
        {
            if (c.Estado is not { } e) continue;
            var plan = (e.Plan?.Cuotas ?? []).ToDictionary(p => p.Numero);
            var cuotas = e.Cuotas.ToDictionary(q => q.Numero);
            decimal? ValorDeLaCuota(int numero) =>
                plan.TryGetValue(numero, out var p) ? p.Total + e.InteresFueraDelPlan.GetValueOrDefault(numero) : null;
            DateOnly? Vencimiento(int numero) =>
                cuotas.TryGetValue(numero, out var q) ? q.Vencimiento : plan.TryGetValue(numero, out var p) ? p.Vencimiento : null;
            DateOnly? FechaDelAnticipo(int? cuota, DateOnly limite) => e.Libro.Movimientos
                .Where(m => m.Concepto == LoanConcept.Advance && m.Cuota == cuota && m.Monto > 0m && m.Dia <= limite)
                .Select(m => (DateOnly?)m.Dia).Max();
            object?[] Comunes() =>
            [
                c.Deudor.TipoDeDocumento, c.Deudor.Documento, c.Deudor.Nombre, c.LineaCodigo, c.LineaNombre, c.Credito.Number,
                c.Posicion?.ModalityCode ?? string.Empty, c.Oficina,
            ];
            FilaExportable Fila(object?[] propios, string seccion, bool resaltada = false) =>
                new([.. Comunes(), .. propios, c.Credito.PublicId.ToString(), c.Deudor.PublicId.ToString()], seccion, resaltada);

            if (estado.Value is Todas or PorAplicar)
            {
                foreach (var s in e.Saldos.Where(s => s.Concepto == LoanConcept.Advance && s.Valor > 0m)
                             .OrderBy(s => s.Cuota is null).ThenBy(s => s.Cuota))
                {
                    if (s.Cuota is { } n)
                    {
                        var valor = ValorDeLaCuota(n);
                        var falta = valor is { } v ? Math.Max(0m, v - s.Valor) : (decimal?)null;
                        porAplicar.Add(Fila(
                        [
                            falta is > 0m ? "Anticipo parcial" : "Cuota cubierta", n, Vencimiento(n), valor, s.Valor, falta, FechaDelAnticipo(n, hasta),
                            null, null,
                        ], seccionPorAplicar, resaltada: falta is > 0m));
                    }
                    else
                    {
                        porAplicar.Add(Fila(["Anticipo general", null, null, null, s.Valor, null, FechaDelAnticipo(null, hasta), null, null], seccionPorAplicar));
                    }
                }
            }

            if (estado.Value is Todas or Aplicadas)
            {
                foreach (var a in e.AnticiposAplicados.Where(a => a.Fecha >= desde && a.Fecha <= hasta).OrderBy(a => a.Fecha).ThenBy(a => a.Cuota))
                {
                    var aplicado = a.Lineas.Sum(l => l.Monto);
                    var valor = ValorDeLaCuota(a.Cuota);
                    aplicadas.Add(Fila(
                    [
                        a.Cubierta ? "Aplicada: cuota cubierta" : "Aplicada: parcial", a.Cuota, Vencimiento(a.Cuota), valor, aplicado,
                        a.Cubierta || valor is null ? 0m : Math.Max(0m, valor.Value - aplicado), FechaDelAnticipo(a.Cuota, a.Fecha), a.Fecha,
                        a.Liberado,
                    ], seccionAplicadas, resaltada: !a.Cubierta));
                }
            }
        }

        var filas = porAplicar.Concat(aplicadas).ToList();
        static decimal Suma(IEnumerable<FilaExportable> filas, int i) => filas.Sum(r => r.Valores[i] as decimal? ?? 0m);
        // Con los dos estados, el total es el de lo que está por aplicar (el saldo del pasivo); lo aplicado va en una nota: sumarlos no dice nada.
        var base_ = estado.Value == Aplicadas ? aplicadas : porAplicar;
        var totales = new FilaExportable(Enumerable.Range(0, Columnas.Count).Select<int, object?>(i => i switch
        {
            0 => estado.Value == Todas ? "Total por aplicar" : "Total",
            9 => base_.Count,
            ColAnticipo or ColFalta or ColLiberado => Suma(base_, i),
            _ => null,
        }).ToList(), Resaltada: true);

        var notas = new List<string>
        {
            "Por aplicar: el anticipo que guarda cada crédito al final del rango, del estado de cuenta recalculado a esa fecha. Se aplica solo a su cuota el día del "
            + "vencimiento (primero el de la cuota, después el general) y no rebaja intereses. «Anticipo general» es el que no está atado a una cuota.",
            "Valor de la cuota: el del plan (con el interés que la cuota traía de la carga). Falta para cubrirla: lo que el anticipo no alcanza a cubrir.",
            "Aplicadas: cada anticipo aplicado a su cuota dentro del rango; lo que sobró de la cuota pasó al anticipo general. Un crédito que ya no está vivo al "
            + "final del rango no aparece.",
            "El descuento por pago anticipado lo concede la caja y se ve en el recibo de Recaudo: a Cartera llega la cuota completa.",
        };
        if (estado.Value == Todas)
            notas.Add($"Aplicadas en el rango: {aplicadas.Count} cuota(s) por {Suma(aplicadas, ColAnticipo):N0}.");
        if (CarteraAlCorte.NotaDeErrores(creditos) is { } errores) notas.Add(errores + " Esos créditos no aparecen en este informe.");
        var titulo = estado.Value switch { PorAplicar => "por aplicar", Aplicadas => "aplicadas", _ => "por aplicar y aplicadas" };
        return Result.Success(new TablaExportable(Titulo,
            $"Del {desde:yyyy-MM-dd} al {hasta:yyyy-MM-dd} · {titulo} · {filas.Count} fila(s) · {ambito.Descripcion()}", Columnas, filas, totales, notas));
    }
}
