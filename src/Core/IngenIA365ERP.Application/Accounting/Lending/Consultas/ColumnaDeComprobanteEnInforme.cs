using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;

namespace IngenIA365ERP.Application.Accounting.Lending.Consultas;

/// <summary>
/// Feature 039 (B2, pedido del dueño del 2026-12-21): la columna «Comprobante» en el Excel de los movimientos de un crédito. El informe es de Cartera, que no
/// conoce Contabilidad: ya trae en su columna oculta el mensaje de cada movimiento y aquí, desde Contabilidad, se le agrega el comprobante con la misma
/// consulta de la pantalla (<see cref="GetMovementVouchersQuery"/>). La API junta las dos.
/// </summary>
public static class ColumnaDeComprobanteEnInforme
{
    public const string Nombre = "Comprobante";

    /// <summary>La tabla con la columna, puesta después de <paramref name="despuesDe"/>. <paramref name="claveDelMensaje"/>: la columna oculta con el mensaje.</summary>
    public static async Task<Result<TablaExportable>> AgregarAsync(TablaExportable tabla, string claveDelMensaje, string despuesDe, ISender sender, CancellationToken ct)
    {
        var columnas = tabla.Columnas.ToList();
        var mensaje = columnas.FindIndex(c => c.Clave == claveDelMensaje);
        var lugar = columnas.FindIndex(c => c.Nombre == despuesDe) + 1;
        if (mensaje < 0 || lugar == 0) throw new InvalidOperationException($"El informe «{tabla.Titulo}» no tiene las columnas «{claveDelMensaje}» y «{despuesDe}».");

        static Guid? Id(FilaExportable f, int i) => Guid.TryParse(f.Valores[i] as string, out var id) ? id : null;
        var porMensaje = new Dictionary<Guid, MovementVoucherDto>();
        foreach (var grupo in tabla.Filas.Select(f => Id(f, mensaje)).OfType<Guid>().Distinct().Chunk(GetMovementVouchersQuery.MaximoDeMensajes))
        {
            var r = await sender.Send(new GetMovementVouchersQuery(grupo), ct);
            if (r.IsFailure) return Result.Failure<TablaExportable>(r.Error);
            foreach (var c in r.Value) porMensaje[c.MessagePublicId] = c;
        }

        columnas.Insert(lugar, new ColumnaExportable(Nombre));
        FilaExportable Con(FilaExportable f, string? texto)
        {
            var valores = f.Valores.ToList();
            valores.Insert(lugar, texto);
            return f with { Valores = valores };
        }
        return Result.Success(tabla with
        {
            Columnas = columnas,
            Filas = tabla.Filas.Select(f => Con(f, Texto(Id(f, mensaje) is { } id ? porMensaje.GetValueOrDefault(id) : null))).ToList(),
            Totales = tabla.Totales is { } t ? Con(t, null) : null,
            Notas = [.. tabla.Notas, "Comprobante: «Pendiente», Contabilidad todavía no lo registra; «No aplica», ese movimiento no lleva comprobante."],
        });
    }

    /// <summary>Lo mismo que dice la columna de la pantalla.</summary>
    public static string Texto(MovementVoucherDto? c) => c?.State switch
    {
        MovementVoucherState.Posted => c.Number + (c.DocumentStatus == DocumentStatus.Reversed ? " (anulado)" : string.Empty),
        MovementVoucherState.Pending => c.Reason == "Rejected" ? "Pendiente (rechazado)" : "Pendiente",
        _ => "No aplica",
    };
}
