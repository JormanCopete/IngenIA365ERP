namespace IngenIA365ERP.Domain.ElectronicInvoicing;

/// <summary>
/// Lo mínimo que la numeración fiscal necesita de un documento, sea del módulo que sea (feature 039, D2): saber si ya tiene número y dárselo. Lo
/// implementan el documento comercial de Inventario y el documento soporte de Contabilidad; así los dos numeran con el mismo <c>NumeradorFiscal</c>, la
/// misma fila de resolución y el mismo cerrojo. (nuevo)
/// </summary>
public interface IDocumentoConNumeroFiscal
{
    Guid PublicId { get; }

    bool TieneNumeroFiscal { get; }

    /// <summary>Sólo lo llama <c>NumeradorFiscal</c>.</summary>
    void AsignarNumeroFiscal(string prefijo, long consecutivo);
}
