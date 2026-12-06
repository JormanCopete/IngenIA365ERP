using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Domain.Entities.Integration.Transactions;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Accounting;

public sealed partial class EmisionDeRecaudo
{
    /// <summary>La clase del documento de origen de los hechos de las notas de ajuste de cartera (feature 035).</summary>
    public const string ClaseNotaDeAjuste = "AdjustmentNote";

    /// <summary>El tipo del documento de origen de esos hechos.</summary>
    public const string TipoNotaDeAjuste = "AJ";

    /// <summary>
    /// 2026-12-04 (feature 035): <c>SaldoAFavorAjustado</c>. Crear: débito <c>PuenteDeAjustes</c>, crédito <c>SaldoAFavorDePagadores</c> (o el <c>ConceptoVario</c>
    /// del anticipo); usar, al revés; la anulación de cada uno, su espejo. Tercero la persona y cruce el número de la nota en el puente; en el saldo, el documento
    /// de origen del saldo (como al resolverlo). Sin guardar. (nuevo)
    /// </summary>
    /// <param name="forma"><c>Created</c>, <c>Used</c>, <c>CreateVoided</c> o <c>UseVoided</c>.</param>
    public async Task<IntegrationMessage> SaldoAFavorAjustadoAsync(PayerCreditBalance saldo, Guid movimiento, string forma, decimal valor, string? conceptoCodigo,
        Guid nota, string numeroDeNota, DateOnly fecha, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(saldo);
        var dim = await DimensionesDeOficinaAsync(saldo.BranchId, ct);
        var persona = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => p.Id == saldo.PersonId).Select(p => p.PublicId).FirstAsync(ct);
        // El puente se debita al crear (y al anular un uso) y se acredita al usar (y al anular una creación).
        var debitaElPuente = forma is "Created" or "UseVoided";
        var rolDelSaldo = conceptoCodigo is null ? RolesDeRecaudo.SaldoAFavorDePagadores : RolesDeRecaudo.ConceptoVario;
        var dimDelSaldo = conceptoCodigo is null ? dim : dim with { MiscConceptCode = conceptoCodigo };
        var contenido = new SaldoAFavorAjustadoV1
        {
            CreditBalancePublicId = saldo.PublicId, PersonPublicId = persona, MiscConceptCode = conceptoCodigo, Form = forma, Amount = valor, NotePublicId = nota,
            NoteNumber = numeroDeNota, ValueDate = fecha, RegisteredBy = await UsuarioAsync(ct),
            Lines =
            [
                Linea(RolesDeRecaudo.PuenteDeAjustes, debitaElPuente ? RolesDeRecaudo.Debito : RolesDeRecaudo.Credito, valor, dim, persona, numeroDeNota),
                Linea(rolDelSaldo, debitaElPuente ? RolesDeRecaudo.Credito : RolesDeRecaudo.Debito, valor, dimDelSaldo, persona,
                    saldo.OriginDocumentNumber ?? numeroDeNota),
            ],
        };
        return await EmitirAsync(contenido, movimiento, ClaseNotaDeAjuste, TipoNotaDeAjuste, numeroDeNota, fecha, saldo.BranchId, persona, ct);
    }
}
