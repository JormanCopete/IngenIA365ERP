using IngenIA365ERP.Application.Common.Approvals;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Common.Security;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Domain.Approvals;
using IngenIA365ERP.Domain.Entities.Approvals;
using IngenIA365ERP.Domain.Enums.Adjustments;
using IngenIA365ERP.Domain.Enums.Approvals;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>
/// La fuente de aprobación de las notas de ajuste de cartera (feature 035, FR-010; <c>SourceType = AdjustmentNote</c>). La pide quien envía la nota revisada
/// (<see cref="SubmitAdjustmentNoteCommand"/>); la decide quien tiene <c>Lending.Adjustments.Approve</c> con un monto máximo suficiente
/// (<c>SEC_PermissionAmountLimits</c>; sin valor, sin límite), desde la pantalla de la nota o desde la bandeja. <b>Otra persona</b>: el motor compara usuarios y
/// aquí se comparan personas, salvo <c>Ajustes.UnaPersonaHaceTodo</c> (D1). La aprobación <b>aplica la nota en la misma transacción</b>: vuelve a revisar todas
/// las reglas, exige la misma huella y, si algo cambió o un contrato la rechaza, la decisión no queda. Rechazar o retirar la devuelve a borrador. (nuevo)
/// <para>
/// 2026-12-05: Recaudo (<see cref="IAjustesEnRecaudo"/>), las reglas y la aplicación de la nota se resuelven al aprobar, no en el constructor. El motor
/// recibe <b>todas</b> las fuentes (<see cref="VistaDeSolicitudes"/>) y el grafo de esos servicios vuelve a él (por <c>IContratoDeCuentas</c>): pedirlos aquí
/// cerraba un ciclo que el contenedor no detecta, porque pasa por fábricas, y la primera petición que construía el motor (una solicitud de crédito, un
/// borrador de venta) se quedaba colgada para siempre. Lo vigila <c>ElContenedorNoTieneCiclos</c>.
/// </para>
/// </summary>
public sealed class FuenteDeAprobacionDeAjustes(
    IApplicationDbContext db,
    IServiceProvider servicios,
    PersonasDeLosUsuarios personas,
    ILectorDeParametros lector,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj) : IFuenteDeAprobacion, IFuenteConAprobador
{
    public const string PermisoDeAprobar = "Lending.Adjustments.Approve";

    private int? _aprobador;
    private ApprovalMethod _metodo = ApprovalMethod.OwnSession;

    public string SourceType => ApprovalSourceTypes.AdjustmentNote;

    public async Task<Result> AlAprobarElNivelAsync(ApprovalRequest solicitud, int aprobadorUserId, ApprovalMethod metodo, bool esElUltimo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        var hoy = reloj.HoyLocal;
        if (!await ExcepcionesDeAutoaprobacion.AjustesPermitidaAsync(lector, hoy, ct)
            && await personas.AlgunaEsLaMismaAsync(aprobadorUserId, [solicitud.RequestedByUserId, solicitud.CreatedByUserId, .. solicitud.Excluidos()], ct))
            return Result.Failure(ErroresDeAjustes.Autoaprobacion());
        if (await LimitesDePermisoPorUsuario.DeAsync(db, aprobadorUserId, PermisoDeAprobar, hoy, ct) is { } maximo && solicitud.Amount > maximo)
            return Result.Failure(ErroresDeAprobaciones.ExcedeLimite(solicitud.Amount, maximo, solicitud.Currency, PermisoDeAprobar));
        _aprobador = aprobadorUserId;
        _metodo = metodo;
        return Result.Success();
    }

    public async Task<Result<EstadoDeFuenteDto>> AlAprobarAsync(ApprovalRequest solicitud, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        if (_aprobador is not { } aprobador) return Result.Failure<EstadoDeFuenteDto>(ErroresDeAjustes.SinUsuario());
        var nombre = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => u.Id == aprobador)
            .Select(u => u.Email ?? u.Username).FirstOrDefaultAsync(ct) ?? string.Empty;

        var recaudo = servicios.GetRequiredService<IAjustesEnRecaudo>();
        var reglas = servicios.GetRequiredService<ReglasDeLaNotaDeAjuste>();
        var aplicacion = servicios.GetRequiredService<AplicacionDeNotaDeAjuste>();
        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var carga = await CargaDeLaNota.LeerAsync(db, recaudo, solicitud.SourcePublicId, seguimiento: true, ct);
            if (carga is null) return Result.Failure<EstadoDeFuenteDto>(ErroresDeAjustes.Inexistente());
            var nota = carga.Nota;
            if (nota.Status != AdjustmentNoteStatus.PendingApproval || nota.ApprovalRequestPublicId != solicitud.PublicId)
                return Result.Failure<EstadoDeFuenteDto>(ErroresDeAjustes.EstadoInvalido(nota.Number, "aprobarla"));

            // Lo que se aprueba es lo que se revisó: la misma huella en la nota, en la solicitud y al recalcularla.
            var huella = ContenidoDeLaNota.Huella(nota, carga.Lineas);
            if (!string.Equals(huella, nota.ContentSha256, StringComparison.Ordinal)
                || !string.Equals(huella, solicitud.ContentSha256, StringComparison.OrdinalIgnoreCase))
                return Result.Failure<EstadoDeFuenteDto>(ErroresDeAjustes.VistaCambiada(nota.Number));

            // Todas las reglas otra vez, con los saldos de ahora (sin los permisos de quien aprueba: los miró la revisión de quien preparó).
            var revision = await reglas.RevisarAsync(carga, permisosDelActor: false, ensayar: false, ct);
            if (revision.Bloquea) return Result.Failure<EstadoDeFuenteDto>(ErroresDeAjustes.Invalida(revision.Bloqueantes));

            var tipo = await ReglasDeLaNotaDeAjuste.TipoDeComprobanteAsync(lector, nota.ValueDate, ct);
            var unSolo = await ReglasDeLaNotaDeAjuste.UnSoloComprobanteAsync(lector, nota.ValueDate, ct);
            var aplicada = await aplicacion.AplicarAsync(carga, tipo, unSolo, ct);
            if (aplicada.IsFailure) return Result.Failure<EstadoDeFuenteDto>(aplicada.Error);

            nota.Aplicar(aprobador, nombre, _metodo.ToString(), aplicada.Value.ComprobantePublicId, aplicada.Value.NumeroDeComprobante, reloj.UtcNow);
            await auditoria.EmitirNotaDeAjusteAsync(AuditEventTypes.LendingAdjustmentApplied, nota.PublicId, new
            {
                number = nota.Number,
                total = nota.TotalAmount,
                lines = nota.LineCount,
                voucher = nota.VoucherNumber,
                receipts = carga.Lineas.Where(l => l.ReceiptNumber is not null).Select(l => l.ReceiptNumber).Distinct().ToList(),
                approvedBy = nombre,
                method = _metodo.ToString(),
                contentSha256 = huella,
            }, ct);
            return Result.Success(new EstadoDeFuenteDto(nota.PublicId, SourceType, nota.Status.ToString(), nota.Number));
        }, ct);
    }

    public async Task<Result<EstadoDeFuenteDto>> AlDevolverAsync(ApprovalRequest solicitud, string motivo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        var nota = await db.AdjustmentNotes.FirstOrDefaultAsync(n => n.PublicId == solicitud.SourcePublicId && !n.IsDeleted, ct);
        if (nota is { Status: AdjustmentNoteStatus.PendingApproval } && nota.ApprovalRequestPublicId == solicitud.PublicId)
        {
            nota.DevolverABorrador(motivo);
            await auditoria.EmitirNotaDeAjusteAsync(AuditEventTypes.LendingAdjustmentReturned, nota.PublicId,
                new { number = nota.Number, reason = motivo }, ct);
        }
        return Result.Success(new EstadoDeFuenteDto(solicitud.SourcePublicId, SourceType, (nota?.Status ?? AdjustmentNoteStatus.Draft).ToString(),
            nota?.Number ?? solicitud.SourceLabel));
    }

    public Task<bool> EnAlcanceAsync(ApprovalRequest solicitud, AlcanceDeInventario alcance, CancellationToken ct) => Task.FromResult(true);

    public async Task<IReadOnlyDictionary<Guid, OrigenDeAprobacionDto>> DescribirAsync(IReadOnlyCollection<Guid> sourcePublicIds, CancellationToken ct)
    {
        var filas = await db.AdjustmentNotes.AsNoTracking().Where(n => sourcePublicIds.Contains(n.PublicId))
            .Select(n => new { n.PublicId, n.Number, n.ValueDate, n.Description, n.TotalAmount, n.LineCount })
            .ToListAsync(ct);
        return filas.ToDictionary(f => f.PublicId, f => new OrigenDeAprobacionDto(f.PublicId, SourceType, null, f.Number, f.ValueDate, null, null,
            $"Nota de ajuste de cartera {f.Number} del {f.ValueDate:yyyy-MM-dd}: {f.LineCount} líneas por {f.TotalAmount:N2}. {Recortar(f.Description, 160)}",
            $"/cartera/ajustes/{f.PublicId}"));
    }

    private static string Recortar(string texto, int largo) => texto.Length <= largo ? texto : texto[..largo] + "…";
}
