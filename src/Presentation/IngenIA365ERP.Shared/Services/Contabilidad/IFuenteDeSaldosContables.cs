using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// 2026-12-09 (feature 035, entrega E; pedido del dueño: «reutiliza los mismos componentes para que el funcionamiento sea homogéneo»): de dónde leen los
/// componentes del comprobante —la fila de saldos, los terceros con saldo (F7) y los documentos cruce (F8)— los saldos contabilizados de una línea. De fábrica
/// es <see cref="ContabilidadClient"/>, con el permiso de digitar comprobantes; las notas de ajuste de cartera pasan
/// <see cref="ContabilidadClient.FuenteEn"/> con su ruta, que manda las mismas consultas con el permiso de las notas. (nuevo)
/// </summary>
public interface IFuenteDeSaldosContables
{
    Task<InvitationApiResult<SaldosDeLaLineaDto>> SaldosDeLaLineaAsync(Guid cuenta, DateOnly fecha, Guid? persona, string? tipoCruce, string? numeroCruce,
        Guid? centro, CancellationToken ct = default);

    Task<InvitationApiResult<PaginaDto<TerceroConSaldoDto>>> TercerosConSaldoAsync(Guid cuenta, DateOnly fecha, string? buscar, int pagina, int tamano = 10,
        CancellationToken ct = default);

    Task<InvitationApiResult<IReadOnlyList<DocumentoCruceConSaldoDto>>> DocumentosCruceConSaldoAsync(Guid cuenta, Guid persona, DateOnly fecha, bool soloAbiertos,
        int cuantos = 10, CancellationToken ct = default);
}
