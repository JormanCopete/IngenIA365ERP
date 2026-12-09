using IngenIA365ERP.Application.Common.Models;

namespace IngenIA365ERP.Application.Common.Integration.Lending;

/// <summary>
/// Lo que el reingreso de un asociado (Asociados › Registro, pestaña Afiliación; decisión del dueño del 2026-12-09) le pide a la Cartera, en la
/// misma unidad de trabajo del reingreso y sin guardar: quien llama hace el único <c>SaveChangesAsync</c> dentro de su transacción. Asociados no
/// escribe tablas <c>LND_</c>: sólo este puerto.
/// <list type="bullet">
/// <item>el retiro de asociado <b>radicado o aprobado sin liquidar</b> queda desistido con el motivo del reingreso;</item>
/// <item>uno <b>liquidado o por rehacer</b> impide el reingreso (<c>Lending.MembershipWithdrawal.SettledBlocksRejoin</c>) hasta que se pague;</item>
/// <item>los bloqueos del deudor <b>por retiro</b> (<c>AssociateWithdrawal</c>) se levantan en el momento: hasta esta fecha sólo los levantaba el ciclo
/// diario y, mientras tanto, el reingresado seguía sin poder pedir crédito ni comprar a crédito;</item>
/// <item>la cuenta de aportes no se toca: la respuesta sólo dice si tiene una viva, para avisar que hay que abrirla.</item>
/// </list>
/// Sin transacción en curso responde <c>Lending.Contract.TransactionRequired</c>. (nuevo)
/// </summary>
public interface IReingresoEnCartera
{
    Task<Result<ReingresoEnCarteraDto>> ReingresarAsync(SolicitudDeReingresoEnCartera solicitud, CancellationToken ct);
}

/// <summary>El reingreso: la persona, la fecha y el motivo (el que queda en el desistimiento y en el levantamiento). (nuevo)</summary>
public sealed record SolicitudDeReingresoEnCartera(Guid PersonPublicId, DateOnly RejoinDate, string Reason);

/// <summary>
/// Lo que hizo la Cartera: el número del retiro que desistió (nulo si no había uno vivo), cuántos bloqueos por retiro levantó y si la persona tiene
/// una cuenta de aportes viva (no cerrada). (nuevo)
/// </summary>
public sealed record ReingresoEnCarteraDto(string? DesistedWithdrawalNumber, int LiftedBlocks, bool HasActiveContributionAccount);
