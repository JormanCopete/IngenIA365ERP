using FluentValidation;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Impresos;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Common.Text;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Reports.AuxiliarPorUsuario;

/// <summary>Una opción de una lista de la pantalla: el valor que viaja y el texto que se lee. (nuevo)</summary>
public sealed record OpcionDelAuxiliarDto(string Valor, string Texto);

/// <summary>Las listas de la pantalla del auxiliar y el tope del rango de la cooperativa. (nuevo)</summary>
public sealed record OpcionesDelAuxiliarDto(IReadOnlyList<OpcionDelAuxiliarDto> Modulos, IReadOnlyList<OpcionDelAuxiliarDto> Usuarios, int MesesMaximos);

/// <summary>
/// Feature 037: los módulos que contabilizan y los usuarios que registraron comprobantes en el rango (con el alcance de sucursal de quien
/// consulta), para elegirlos de una lista en vez de escribirlos. Cada usuario sale una vez, con su nombre y apellido, y su valor es su clave
/// (el correo; sin correo, el usuario del documento): no viaja ningún Id interno (Principio VI). (nuevo)
/// </summary>
public sealed record UserModuleLedgerOptionsQuery(DateOnly? From, DateOnly? To) : IRequest<Result<OpcionesDelAuxiliarDto>>;

public sealed class UserModuleLedgerOptionsQueryValidator : AbstractValidator<UserModuleLedgerOptionsQuery>
{
    public UserModuleLedgerOptionsQueryValidator()
    {
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.To >= x.From)
            .WithMessage("La fecha final no puede ser anterior a la inicial.");
    }
}

public sealed class UserModuleLedgerOptionsQueryHandler(
    IApplicationDbContext db, IUserBranchScope alcance, IDateTimeService clock, IngenIA365ERP.Application.Common.Identidad.ClavesDeUsuario claves)
    : IRequestHandler<UserModuleLedgerOptionsQuery, Result<OpcionesDelAuxiliarDto>>
{
    /// <summary>Lo más de usuarios que se listan: los que más comprobantes registraron primero.</summary>
    public const int TopeDeUsuarios = 300;

    public async Task<Result<OpcionesDelAuxiliarDto>> Handle(UserModuleLedgerOptionsQuery request, CancellationToken ct)
    {
        var meses = await RangoDelAuxiliar.MesesAsync(db, ct);
        var modulos = ModuloContable.Codigos.Select(c => new OpcionDelAuxiliarDto(c, ModuloContable.Nombre(c))).ToList();

        var hoy = clock.HoyLocal;
        var hasta = request.To ?? hoy;
        var desde = request.From ?? hasta.AddMonths(-1);
        if (hasta < desde || hasta >= desde.AddMonths(Math.Max(meses, 1) + 1)) return Result.Success(new OpcionesDelAuxiliarDto(modulos, [], meses));

        var alcanceDeSucursal = await alcance.ObtenerAsync(ct);
        var q = db.AccountingDocuments.AsNoTracking()
            .Where(d => d.Date >= desde && d.Date <= hasta && d.Status != Domain.Enums.Accounting.DocumentStatus.Draft);
        if (alcanceDeSucursal.Restringido)
        {
            var permitidas = alcanceDeSucursal.Sucursales.ToList();
            q = q.Where(d => d.Lines.Any(l => permitidas.Contains(l.BranchId)));
        }
        var guardados = await q.Where(d => d.RegisteredBy != "")
            .GroupBy(d => d.RegisteredBy).Select(g => new { Usuario = g.Key, Cuantos = g.Count() })
            .OrderByDescending(g => g.Cuantos).Take(TopeDeUsuarios).ToListAsync(ct);

        // Un usuario es uno solo aunque sus comprobantes guarden textos distintos (correo, usuario del documento o el nombre de antes del
        // 2026-12-20): se lee con su nombre y apellido y viaja su clave, que el informe expande a todas sus formas (decisión del dueño).
        var deUsuario = await claves.ResolverAsync(guardados.Select(g => g.Usuario), ct);
        var lista = deUsuario.Values.DistinctBy(u => u.Clave, StringComparer.OrdinalIgnoreCase)
            .Select(u => new OpcionDelAuxiliarDto(u.Clave, u.Texto))
            .OrderBy(o => o.Texto, StringComparer.Create(FormatoDelProducto.Cultura, true))
            .ToList();
        return Result.Success(new OpcionesDelAuxiliarDto(modulos, lista, meses));
    }
}
