using IngenIA365ERP.Application.Common.Integration.Payroll;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Payroll.Calculation;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Payroll.LegalParameters;

/// <summary>Implementación de <see cref="IParametrosLegalesPorAnio"/> sobre los parámetros legales de Nómina.</summary>
public sealed class ParametrosLegalesPorAnio(IApplicationDbContext db) : IParametrosLegalesPorAnio
{
    private static readonly string[] Codigos = [LegalParameterCodes.Smmlv, LegalParameterCodes.TransportAllowance];

    public async Task<ParametrosLegalesDelAnio> LeerAsync(int anio, CancellationToken ct = default)
    {
        var (inicio, fin) = (new DateTime(anio - 1, 1, 1), new DateTime(anio, 12, 31));
        var vigencias = await db.PayrollLegalParameters.AsNoTracking()
            .Where(p => !p.IsDeleted && Codigos.Contains(p.Code) && p.Value != null && p.ValidFrom >= inicio && p.ValidFrom <= fin)
            .Select(p => new { p.Code, p.Value, p.ValidFrom, p.Source }).ToListAsync(ct);

        ValorLegalDelAnio De(string codigo)
        {
            var anterior = vigencias.Where(v => v.Code == codigo && v.ValidFrom.Year == anio - 1).MaxBy(v => v.ValidFrom);
            var nuevo = vigencias.Where(v => v.Code == codigo && v.ValidFrom.Year == anio).MinBy(v => v.ValidFrom);
            return new(anterior?.Value, nuevo?.Value, nuevo?.Source);
        }
        return new(De(LegalParameterCodes.Smmlv), De(LegalParameterCodes.TransportAllowance));
    }
}
