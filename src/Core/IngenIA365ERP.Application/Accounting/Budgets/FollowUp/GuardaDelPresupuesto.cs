using IngenIA365ERP.Application.Accounting.Budgets.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets.FollowUp;

/// <summary>
/// Quién puede cambiar y aprobar el presupuesto (feature 042, D-03 y D-04). Con los dos parámetros apagados no limita nada: todo funciona como siempre.
/// Toda escritura pasa por <see cref="RevisarAsync"/>, que además dice si un cambio sobre lo aprobado queda en borrador: cuando hace falta otra
/// persona, un cambio con motivo no puede aprobarse solo. (nuevo)
/// </summary>
public sealed class GuardaDelPresupuesto(IApplicationDbContext db, ICurrentUserService user, ConfiguracionDePresupuesto configuracion)
{
    /// <summary>
    /// El error si quien opera no puede hacer este cambio; si puede, <c>true</c> cuando la versión nueva debe quedar en borrador. Sólo mira lo que de
    /// verdad cambia: reemplazar una fila por otra igual no es tocarla.
    /// </summary>
    public async Task<Result<bool>> RevisarAsync(ArmadoDePresupuesto.Vigente? vigente, IEnumerable<BudgetLine> retirar, IEnumerable<BudgetLine> agregar, CancellationToken ct)
    {
        if (vigente?.Presupuesto.SubmittedAt is not null) return Result.Failure<bool>(FollowUpErrors.Submitted);
        var reglas = await configuracion.LeerAsync(ct);
        if (reglas.IsFailure) return Result.Failure<bool>(reglas.Error);
        if (reglas.Value.UsaResponsables)
        {
            var mias = await MiasAsync(ct);
            if (mias.Count > 0)
            {
                var neto = new Dictionary<(int Cuenta, int? Sucursal, int? Centro, byte Mes), decimal>();
                void Sumar(BudgetLine l, decimal signo) { var k = (l.AccountId, l.BranchId, l.CostCenterId, l.Month); neto[k] = neto.GetValueOrDefault(k) + signo * l.Amount; }
                foreach (var l in retirar) Sumar(l, -1m);
                foreach (var l in agregar) Sumar(l, 1m);
                var tocadas = neto.Where(x => x.Value != 0m).Select(x => (x.Key.Cuenta, x.Key.Sucursal, x.Key.Centro)).Distinct().ToList();
                var ids = tocadas.Select(t => t.Cuenta).Distinct().ToList();
                var codigos = await db.ChartOfAccounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Code, ct);
                var ajena = tocadas.Where(t => !mias.Any(m => EsSuya(m, codigos.GetValueOrDefault(t.Cuenta) ?? string.Empty, t.Sucursal, t.Centro)))
                    .Select(t => codigos.GetValueOrDefault(t.Cuenta)).Order(StringComparer.Ordinal).FirstOrDefault();
                if (ajena is not null) return Result.Failure<bool>(FollowUpErrors.NotYours(ajena));
            }
        }
        return Result.Success(reglas.Value.UsaResponsables || reglas.Value.ExigeOtroAprobador);
    }

    /// <summary>El error si no se puede aprobar todavía o si no puede hacerlo esta persona.</summary>
    public async Task<Error?> RevisarAprobacionAsync(ArmadoDePresupuesto.Vigente vigente, CancellationToken ct)
    {
        var reglas = await configuracion.LeerAsync(ct);
        if (reglas.IsFailure) return reglas.Error;
        var p = vigente.Presupuesto;
        if (reglas.Value.UsaResponsables && p.SubmittedAt is null) return FollowUpErrors.NotSubmitted;
        if (!reglas.Value.ExigeOtroAprobador) return null;
        var elaboraron = vigente.Lineas.Select(l => l.CreatedBy).Append(p.CreatedBy).Append(p.UpdatedBy).Append(p.SubmittedBy);
        // Sin saber quién opera no se puede afirmar que sea otra persona.
        return string.IsNullOrWhiteSpace(user.UserName) || elaboraron.Any(x => string.Equals(x, user.UserName, StringComparison.OrdinalIgnoreCase)) ? FollowUpErrors.SamePerson : null;
    }

    /// <summary>Las áreas de quien opera; vacío: no es responsable de un área y trabaja sobre todo.</summary>
    public async Task<IReadOnlyList<BudgetOwner>> MiasAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserName)) return [];
        var correo = user.UserName.Trim().ToLower();
        return await db.BudgetOwners.AsNoTracking().Where(o => !o.IsDeleted && o.UserEmail.ToLower() == correo).ToListAsync(ct);
    }

    public static bool EsSuya(BudgetOwner o, string codigo, int? sucursal, int? centro) =>
        codigo.StartsWith(o.AccountPrefix, StringComparison.Ordinal) && (o.BranchId is null || o.BranchId == sucursal) && (o.CostCenterId is null || o.CostCenterId == centro);
}

public static class FollowUpErrors
{
    public static readonly Error Submitted = new("Accounting.Budget.Submitted", "El presupuesto está enviado para aprobación: espere a que lo aprueben, o pida que se lo devuelvan para cambiarlo.");
    public static readonly Error AlreadySubmitted = new("Accounting.Budget.AlreadySubmitted", "El presupuesto ya estaba enviado para aprobación.");
    public static readonly Error NotSubmitted = new("Accounting.Budget.NotSubmitted", "El presupuesto todavía no se ha enviado para aprobación.");
    public static readonly Error Empty = new("Accounting.Budget.Empty", "El presupuesto no tiene ningún valor: no hay nada que enviar.");
    public static readonly Error SamePerson = new("Accounting.Budget.SamePerson", "Usted elaboró o envió este presupuesto: lo tiene que aprobar otra persona.");
    public static readonly Error OwnersDisabled = new("Accounting.Budget.OwnersDisabled", "Esta empresa no usa responsables por área: el presupuesto se aprueba sin enviarlo.");
    public static readonly Error OwnerNotFound = new("Accounting.BudgetOwner.NotFound", "Ese responsable ya no existe: actualice la lista.");
    public static readonly Error OwnerDuplicate = new("Accounting.BudgetOwner.Duplicate", "Esa persona ya es responsable de esas mismas cuentas, sucursal y centro.");
    public static readonly Error NoteNotFound = new("Accounting.BudgetNote.NotFound", "Esa explicación ya no existe.");
    public static readonly Error ViewNotFound = new("Accounting.ReportView.NotFound", "Esa vista guardada ya no existe.");
    public static readonly Error ViewNotYours = new("Accounting.ReportView.NotYours", "Esa vista la guardó otra persona: guarde una propia.");

    public static Error NotYours(string cuenta) => new ErrorConDatos("Accounting.Budget.NotYours",
        $"La cuenta {cuenta} no está entre las que usted tiene a cargo: sólo puede cambiar las suyas.", new { accountCode = cuenta });

    public static Error PrefixUnknown(string prefijo) => new("Accounting.BudgetOwner.PrefixUnknown", $"No hay ninguna cuenta que empiece por {prefijo}.");
}
