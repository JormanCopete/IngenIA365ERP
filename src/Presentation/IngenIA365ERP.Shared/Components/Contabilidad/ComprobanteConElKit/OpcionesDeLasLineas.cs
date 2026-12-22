using IngenIA365ERP.Shared.Components.Kit;

namespace IngenIA365ERP.Shared.Components.Contabilidad.ComprobanteConElKit;

/// <summary>
/// Lo que se ofrece en las listas de las líneas: una sola vez para todas. Es el mismo objeto mientras los catálogos no cambien: así una línea sabe, con
/// compararlo, que no tiene que volver a dibujarse.
/// </summary>
public sealed record OpcionesDeLasLineas(IReadOnlyList<OpcionDeLista<string?>> TiposDeCruce, IReadOnlyList<OpcionDeLista<Guid?>> Centros,
    IReadOnlyList<OpcionDeLista<Guid?>> Sucursales, bool BuscaEnVentana, bool PuedeCrearPersona,
    ColumnasDeLaGrilla Columnas);
