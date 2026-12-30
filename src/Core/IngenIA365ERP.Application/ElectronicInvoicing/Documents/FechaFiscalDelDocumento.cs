using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;

namespace IngenIA365ERP.Application.ElectronicInvoicing.Documents;

/// <summary>
/// La fecha con que el documento va a la DIAN (2026-12-30). La DIAN exige que la fecha de emisión sea la de la firma: lo que se corrige otro
/// día sale con la fecha de ese día y el mismo número. La operación comercial —su fecha, su caja y su contabilidad— no cambia: la fecha
/// fiscal vive en <see cref="ElectronicDocument.IssuedAt"/> y de ahí la toma toda reconstrucción posterior.
/// </summary>
public static class FechaFiscalDelDocumento
{
    /// <summary>
    /// La entrada con la fecha fiscal vigente. Compara días, no instantes: lo que no se corrigió da los mismos bytes. Sólo adelanta: el
    /// reemplazo del caso b se confirma después del original y conserva la suya.
    /// </summary>
    public static EntradaDeDocumentoElectronico Aplicar(EntradaDeDocumentoElectronico entrada, ElectronicDocument documento)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        ArgumentNullException.ThrowIfNull(documento);
        return documento.IssueDate > Dia(entrada.ConfirmedAtUtc) ? entrada with { ConfirmedAtUtc = documento.IssuedAt } : entrada;
    }

    /// <summary>
    /// Al corregir un rechazo: si el documento es de un día anterior, su fecha fiscal pasa a ser la de ahora. Lo numerado o declarado en
    /// contingencia conserva la suya, que es la del papel o la del evento. Nulo = no cambia. No toca el documento: lo hace <see cref="Fijar"/>.
    /// </summary>
    public static DateTime? AlCorregir(ElectronicDocument documento, DateTime ahoraUtc)
    {
        ArgumentNullException.ThrowIfNull(documento);
        // Sin fracciones de segundo: la base las recorta y el canónico reconstruido tiene que dar los mismos bytes.
        var ahora = DateTime.SpecifyKind(ahoraUtc.AddTicks(-(ahoraUtc.Ticks % TimeSpan.TicksPerSecond)), DateTimeKind.Utc);
        return documento.ContingencyType is not null || documento.IssueDate >= Dia(ahora) ? null : ahora;
    }

    /// <summary>Deja en el documento la fecha fiscal de <see cref="AlCorregir"/>.</summary>
    public static void Fijar(ElectronicDocument documento, DateTime emitidoUtc)
    {
        ArgumentNullException.ThrowIfNull(documento);
        documento.IssuedAt = emitidoUtc;
        documento.IssueDate = Dia(emitidoUtc);
    }

    private static DateOnly Dia(DateTime utc) =>
        DateOnly.FromDateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToOffset(IDateTimeService.DesfaseColombia).DateTime);
}
