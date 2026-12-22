using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Lending;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Integration;

/// <summary>
/// La implementación de <see cref="IBusquedaDeObligaciones"/> en Cartera y Captaciones (feature 015, decisión del dueño del 2026-10-24 sobre T0113): busca el número
/// exacto (sin espacios, sin distinguir mayúsculas) entre los créditos (<c>LND_Loans.Number</c>, deudor) y las cuentas de captación y aportes
/// (<c>LND_MemberAccounts.Number</c>, titular), vivos, y devuelve la persona dueña. Sólo lee. (nuevo)
/// </summary>
public sealed class BusquedaDeObligaciones(IApplicationDbContext db) : IBusquedaDeObligaciones
{
    public const int LargoMaximo = 40;

    public async Task<IReadOnlyList<ObligacionEncontradaDto>> PorNumeroAsync(BusquedaPorNumero busqueda, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(busqueda);
        var numero = (busqueda.Number ?? string.Empty).Trim().ToUpperInvariant();
        if (busqueda.SinSeparadores) numero = SinSeparadores(numero);
        if (numero.Length == 0 || numero.Length > LargoMaximo) return [];
        var porNumero = busqueda.SinSeparadores ? await SinSeparadoresAsync(numero, ct) : await ExactoAsync(numero, ct);
        return porNumero.Count > 0 || !busqueda.TambienPorReferencia ? porNumero : await PorReferenciaAsync(numero, ct);
    }

    /// <summary>
    /// 2026-12-21 (feature 039, B1): los créditos vigentes que tienen ese texto como una parte completa de su referencia. La base trae los que lo contienen y
    /// aquí se compara parte por parte, para que «45» no encuentre «045».
    /// </summary>
    private async Task<IReadOnlyList<ObligacionEncontradaDto>> PorReferenciaAsync(string texto, CancellationToken ct)
    {
        var candidatos = await (from l in db.Loans.AsNoTracking()
                                join p in db.People.AsNoTracking().IgnoreQueryFilters() on l.DebtorPersonId equals p.Id
                                where !l.IsDeleted && l.Status == LoanStatus.Active && l.DisplayReference != null && l.DisplayReference.ToUpper().Contains(texto)
                                select new
                                {
                                    l.DisplayReference,
                                    Encontrada = new ObligacionEncontradaDto(ClaseDeObligacionEncontrada.Loan, l.PublicId, l.Number, p.PublicId,
                                        (p.FirstName + " " + p.LastName).Trim(), p.TaxId, l.Status.ToString()),
                                }).ToListAsync(ct);
        return candidatos.Where(c => ReferenciaParaMostrar.Contiene(c.DisplayReference, texto)).Select(c => c.Encontrada).ToList();
    }

    private static string SinSeparadores(string numero) =>
        numero.Replace(" ", string.Empty).Replace("-", string.Empty).Replace(".", string.Empty).Replace("/", string.Empty).Replace("_", string.Empty);

    private async Task<IReadOnlyList<ObligacionEncontradaDto>> SinSeparadoresAsync(string numero, CancellationToken ct)
    {
        var creditos = await (from l in db.Loans.AsNoTracking()
                              join p in db.People.AsNoTracking().IgnoreQueryFilters() on l.DebtorPersonId equals p.Id
                              where !l.IsDeleted && l.Number.ToUpper().Replace(" ", "").Replace("-", "").Replace(".", "").Replace("/", "").Replace("_", "") == numero
                              select new ObligacionEncontradaDto(ClaseDeObligacionEncontrada.Loan, l.PublicId, l.Number, p.PublicId,
                                  (p.FirstName + " " + p.LastName).Trim(), p.TaxId, l.Status.ToString())).ToListAsync(ct);
        var cuentas = await (from a in db.MemberAccounts.AsNoTracking()
                             join p in db.People.AsNoTracking().IgnoreQueryFilters() on a.HolderPersonId equals p.Id
                             where !a.IsDeleted && a.Number.ToUpper().Replace(" ", "").Replace("-", "").Replace(".", "").Replace("/", "").Replace("_", "") == numero
                             select new ObligacionEncontradaDto(ClaseDeObligacionEncontrada.Account, a.PublicId, a.Number, p.PublicId,
                                 (p.FirstName + " " + p.LastName).Trim(), p.TaxId, a.Status.ToString())).ToListAsync(ct);
        return [.. creditos, .. cuentas];
    }

    private async Task<IReadOnlyList<ObligacionEncontradaDto>> ExactoAsync(string numero, CancellationToken ct)
    {

        var creditos = await (from l in db.Loans.AsNoTracking()
                              join p in db.People.AsNoTracking().IgnoreQueryFilters() on l.DebtorPersonId equals p.Id
                              where !l.IsDeleted && l.Number.ToUpper() == numero
                              select new ObligacionEncontradaDto(ClaseDeObligacionEncontrada.Loan, l.PublicId, l.Number, p.PublicId,
                                  (p.FirstName + " " + p.LastName).Trim(), p.TaxId, l.Status.ToString())).ToListAsync(ct);
        var cuentas = await (from a in db.MemberAccounts.AsNoTracking()
                             join p in db.People.AsNoTracking().IgnoreQueryFilters() on a.HolderPersonId equals p.Id
                             where !a.IsDeleted && a.Number.ToUpper() == numero
                             select new ObligacionEncontradaDto(ClaseDeObligacionEncontrada.Account, a.PublicId, a.Number, p.PublicId,
                                 (p.FirstName + " " + p.LastName).Trim(), p.TaxId, a.Status.ToString())).ToListAsync(ct);
        return [.. creditos, .. cuentas];
    }
}
