using FluentValidation;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Core.People.Services;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Documents;

// La lista de comprobantes (feature 009, US3, FR-030, FR-035) y, desde el 2026-12-02 (pedido del dueño), sus filtros de búsqueda precisa
// —tercero, cuenta, descripción, usuario, valor, sucursal, documento cruce, rango de números y clase—, el orden por cualquier columna y la
// exportación a Excel con los mismos filtros. La lista y el Excel salen del mismo filtro (ListaDeComprobantes.Filtrar): no pueden diferir.

/// <summary>
/// Lista paginada con filtros; con alcance de sucursal sólo se ven comprobantes con alguna línea en las sucursales permitidas (FR-035).
/// <paramref name="Number"/> solo es el número exacto; con <paramref name="NumberTo"/> es el rango. <paramref name="SortBy"/> es una de
/// <see cref="ListaDeComprobantes.Ordenes"/>; sin él, lo más reciente primero.
/// </summary>
public sealed record ListDocumentsQuery(
    DateOnly? From = null,
    DateOnly? To = null,
    string? VoucherType = null,
    string? Status = null,
    string? Origin = null,
    long? Number = null,
    int Page = 1,
    int PageSize = 50,
    Guid? Person = null,
    string? Account = null,
    string? Text = null,
    string? User = null,
    decimal? AmountFrom = null,
    decimal? AmountTo = null,
    Guid? Branch = null,
    string? CrossDocument = null,
    long? NumberTo = null,
    string? Kind = null,
    string? SortBy = null,
    bool SortDescending = false) : IRequest<Result<PagedList<ComprobanteResumenDto>>>;

public sealed class ListDocumentsQueryValidator : AbstractValidator<ListDocumentsQuery>
{
    public ListDocumentsQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 500);
        RuleFor(x => x.Status).Must(s => s is null || Enum.TryParse<DocumentStatus>(s, true, out _)).WithMessage("Estado desconocido (Draft, Posted, Reversed).");
        RuleFor(x => x.Origin).Must(o => string.IsNullOrWhiteSpace(o) || ModuloContable.EsValido(o.ToUpperInvariant())).WithMessage("Módulo desconocido.");
        RuleFor(x => x.Kind).Must(k => string.IsNullOrWhiteSpace(k) || Enum.TryParse<DocumentKind>(k, true, out _))
            .WithMessage("Clase desconocida (Regular, Opening, Closing, Reversal).");
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.From <= x.To).WithMessage("«Desde» no puede ser posterior a «hasta».");
        RuleFor(x => x).Must(x => x.AmountFrom is null || x.AmountTo is null || x.AmountFrom <= x.AmountTo).WithMessage("El valor «desde» no puede ser mayor que «hasta».");
        RuleFor(x => x).Must(x => x.Number is null || x.NumberTo is null || x.Number <= x.NumberTo).WithMessage("El número «desde» no puede ser mayor que «hasta».");
        RuleFor(x => x.SortBy).Must(o => string.IsNullOrWhiteSpace(o) || ListaDeComprobantes.Ordenes.Contains(o.Trim()))
            .WithMessage($"Orden desconocido. Admite: {string.Join(", ", ListaDeComprobantes.Ordenes)}.");
        RuleFor(x => x.Text).MaximumLength(200);
        RuleFor(x => x.User).MaximumLength(100);
        RuleFor(x => x.Account).MaximumLength(20);
        RuleFor(x => x.CrossDocument).MaximumLength(30);
    }
}

public sealed class ListDocumentsQueryHandler(IApplicationDbContext db, IUserBranchScope scope) : IRequestHandler<ListDocumentsQuery, Result<PagedList<ComprobanteResumenDto>>>
{
    public async Task<Result<PagedList<ComprobanteResumenDto>>> Handle(ListDocumentsQuery request, CancellationToken ct)
    {
        var q = await ListaDeComprobantes.FiltrarAsync(db, scope, request, ct);
        var total = await q.CountAsync(ct);
        var items = await ListaDeComprobantes.LeerAsync(db, ListaDeComprobantes.Ordenar(q, request.SortBy, request.SortDescending)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize), ct);
        return Result.Success(new PagedList<ComprobanteResumenDto>(items, total, request.Page, request.PageSize));
    }
}

/// <summary>
/// 2026-12-02 (pedido del dueño): la lista filtrada en Excel, hasta <see cref="ListaDeComprobantes.MaximoParaExportar"/> comprobantes, en el
/// orden de la pantalla y con todas sus columnas.
/// </summary>
public sealed record ExportDocumentListQuery(ListDocumentsQuery Filtros) : IRequest<Result<TablaExportable>>;

public sealed class ExportDocumentListQueryValidator : AbstractValidator<ExportDocumentListQuery>
{
    // Los mismos filtros que la lista. No hay un validador genérico compartido: AddValidatorsFromAssembly registra una definición genérica
    // abierta como IValidator y la API no arranca (PDN, 2026-12-03).
    public ExportDocumentListQueryValidator() => RuleFor(x => x.Filtros).NotNull().SetValidator(new ListDocumentsQueryValidator());
}

public sealed class ExportDocumentListQueryHandler(IApplicationDbContext db, IUserBranchScope scope) : IRequestHandler<ExportDocumentListQuery, Result<TablaExportable>>
{
    public async Task<Result<TablaExportable>> Handle(ExportDocumentListQuery request, CancellationToken ct)
    {
        var f = request.Filtros;
        var q = await ListaDeComprobantes.FiltrarAsync(db, scope, f, ct);
        var total = await q.CountAsync(ct);
        var items = await ListaDeComprobantes.LeerAsync(db, ListaDeComprobantes.Ordenar(q, f.SortBy, f.SortDescending).Take(ListaDeComprobantes.MaximoParaExportar), ct);

        var columnas = new List<ColumnaExportable>
        {
            new("Comprobante"), new("Tipo"), new("Número", TipoDeColumna.Entero), new("Fecha", TipoDeColumna.Fecha), new("Descripción"), new("Tercero"),
            new("Origen"), new("Estado"), new("Clase"), new("Débitos", TipoDeColumna.MontoContable), new("Créditos", TipoDeColumna.MontoContable), new("Líneas", TipoDeColumna.Entero),
            new("Registró"), new("Registrado el"), new("Contabilizó"), new("Contabilizado el"), new("Reversión"),
        };
        var filas = items.Select(d => new FilaExportable(
        [
            d.Number is { } n ? $"{d.VoucherTypeCode}-{n}" : $"{d.VoucherTypeCode} (borrador)", d.VoucherTypeName, d.Number, d.Date, d.Description, d.ThirdParty,
            ModuloContable.Nombre(d.OriginModule), ListaDeComprobantes.Estado(d.Status), ListaDeComprobantes.Clase(d.Kind), d.TotalDebit, d.TotalCredit, d.Lines,
            d.RegisteredBy, d.RegisteredAt?.ToLocalTime().ToString("dd/MM/yyyy HH:mm"), d.PostedBy, d.PostedAt?.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
            d.ReversalReference,
        ])).ToList();
        var totales = new FilaExportable(["Totales", $"{items.Count} comprobantes", null, null, null, null, null, null, null, items.Sum(d => d.TotalDebit),
            items.Sum(d => d.TotalCredit), items.Sum(d => d.Lines), null, null, null, null, null], Resaltada: true);
        var notas = new List<string>();
        if (total > items.Count) notas.Add($"Se exportaron los primeros {items.Count} de {total} comprobantes: acote los filtros para ver el resto.");
        var periodo = f.From is null && f.To is null ? "Todas las fechas" : $"{f.From:dd/MM/yyyy} – {f.To:dd/MM/yyyy}";
        return Result.Success(new TablaExportable("Comprobantes", periodo, columnas, filas, totales, notas));
    }
}

/// <summary>El filtro, el orden y la lectura de la lista de comprobantes, comunes a la pantalla y al Excel.</summary>
public static class ListaDeComprobantes
{
    public const int MaximoParaExportar = 20_000;

    public const string PorComprobante = "voucher";
    public const string PorFecha = "date";
    public const string PorDescripcion = "description";
    public const string PorOrigen = "origin";
    public const string PorEstado = "status";
    public const string PorDebitos = "debit";
    public const string PorCreditos = "credit";
    public const string PorRegistro = "registeredBy";
    public const string PorContabilizo = "postedBy";
    public const string PorRegistradoEl = "registeredAt";
    public const string PorContabilizadoEl = "postedAt";
    public const string PorLineas = "lines";
    public const string PorTipo = "type";

    public static readonly IReadOnlySet<string> Ordenes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        PorComprobante, PorFecha, PorDescripcion, PorOrigen, PorEstado, PorDebitos, PorCreditos, PorRegistro, PorContabilizo, PorRegistradoEl,
        PorContabilizadoEl, PorLineas, PorTipo,
    };

    public static async Task<IQueryable<AccountingDocument>> FiltrarAsync(IApplicationDbContext db, IUserBranchScope scope, ListDocumentsQuery f, CancellationToken ct)
    {
        var q = db.AccountingDocuments.AsNoTracking().Where(d => !d.IsDeleted);
        if (f.From is { } desde) q = q.Where(d => d.Date >= desde);
        if (f.To is { } hasta) q = q.Where(d => d.Date <= hasta);
        if (!string.IsNullOrWhiteSpace(f.VoucherType)) { var tipo = f.VoucherType.Trim().ToUpperInvariant(); q = q.Where(d => d.VoucherType!.Code == tipo); }
        if (!string.IsNullOrWhiteSpace(f.Status)) { var estado = Enum.Parse<DocumentStatus>(f.Status, true); q = q.Where(d => d.Status == estado); }
        if (!string.IsNullOrWhiteSpace(f.Origin)) { var origen = f.Origin.Trim().ToUpperInvariant(); q = q.Where(d => d.OriginModule == origen); }
        if (!string.IsNullOrWhiteSpace(f.Kind)) { var clase = Enum.Parse<DocumentKind>(f.Kind, true); q = q.Where(d => d.Kind == clase); }
        if (f.Number is { } numero)
            q = f.NumberTo is { } numeroHasta ? q.Where(d => d.Number >= numero && d.Number <= numeroHasta) : q.Where(d => d.Number == numero);
        else if (f.NumberTo is { } soloHasta) q = q.Where(d => d.Number <= soloHasta);
        if (f.AmountFrom is { } minimo) q = q.Where(d => d.TotalDebit >= minimo);
        if (f.AmountTo is { } maximo) q = q.Where(d => d.TotalDebit <= maximo);
        if (!string.IsNullOrWhiteSpace(f.Text))
        {
            var texto = f.Text.Trim().ToLower();
            q = q.Where(d => d.Description.ToLower().Contains(texto) || d.Lines.Any(l => !l.IsDeleted && l.Description != null && l.Description.ToLower().Contains(texto)));
        }
        if (await new IngenIA365ERP.Application.Common.Identidad.ClavesDeUsuario(db).FormasSiEsUsuarioAsync(f.User, ct) is { } formas)
        {
            // El usuario elegido, por todas sus formas guardadas: correo, usuario del documento o el nombre de antes (decisión del 2026-12-20).
            q = q.Where(d => formas.Contains(d.RegisteredBy.ToLower()) || (d.PostedBy != null && formas.Contains(d.PostedBy.ToLower())));
        }
        else if (!string.IsNullOrWhiteSpace(f.User))
        {
            var usuario = f.User.Trim().ToLower();
            q = q.Where(d => d.RegisteredBy.ToLower().Contains(usuario) || (d.PostedBy != null && d.PostedBy.ToLower().Contains(usuario)));
        }
        if (f.Person is { } personaPublica)
        {
            var persona = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => p.PublicId == personaPublica).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct) ?? -1;
            q = q.Where(d => d.Lines.Any(l => !l.IsDeleted && l.PersonId == persona));
        }
        if (!string.IsNullOrWhiteSpace(f.Account))
        {
            var cuenta = f.Account.Trim();
            q = q.Where(d => d.Lines.Any(l => !l.IsDeleted && l.Account!.Code.StartsWith(cuenta)));
        }
        if (f.Branch is { } sucursalPublica)
        {
            var sucursal = await db.Branches.AsNoTracking().Where(b => b.PublicId == sucursalPublica).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct) ?? -1;
            q = q.Where(d => d.Lines.Any(l => !l.IsDeleted && l.BranchId == sucursal));
        }
        if (!string.IsNullOrWhiteSpace(f.CrossDocument))
        {
            var cruce = f.CrossDocument.Trim();
            q = q.Where(d => d.Lines.Any(l => !l.IsDeleted && l.CrossDocumentNumber == cruce));
        }

        var alcance = await scope.ObtenerAsync(ct);
        if (alcance.Restringido)
        {
            var sucursales = alcance.Sucursales.ToList();
            q = q.Where(d => d.Lines.Any(l => !l.IsDeleted && sucursales.Contains(l.BranchId)));
        }
        return q;
    }

    /// <summary>El orden pedido, con el número y el Id como desempate para que la paginación sea estable.</summary>
    public static IQueryable<AccountingDocument> Ordenar(IQueryable<AccountingDocument> q, string? por, bool descendente)
    {
        var clave = (por ?? string.Empty).Trim();
        if (clave.Length == 0) return q.OrderByDescending(d => d.Date).ThenByDescending(d => d.Number).ThenByDescending(d => d.Id);
        IOrderedQueryable<AccountingDocument> o = clave.ToLowerInvariant() switch
        {
            "voucher" => descendente ? q.OrderByDescending(d => d.VoucherType!.Code).ThenByDescending(d => d.Number) : q.OrderBy(d => d.VoucherType!.Code).ThenBy(d => d.Number),
            "type" => descendente ? q.OrderByDescending(d => d.VoucherType!.Name) : q.OrderBy(d => d.VoucherType!.Name),
            "description" => descendente ? q.OrderByDescending(d => d.Description) : q.OrderBy(d => d.Description),
            "origin" => descendente ? q.OrderByDescending(d => d.OriginModule) : q.OrderBy(d => d.OriginModule),
            "status" => descendente ? q.OrderByDescending(d => d.Status) : q.OrderBy(d => d.Status),
            "debit" => descendente ? q.OrderByDescending(d => d.TotalDebit) : q.OrderBy(d => d.TotalDebit),
            "credit" => descendente ? q.OrderByDescending(d => d.TotalCredit) : q.OrderBy(d => d.TotalCredit),
            "registeredby" => descendente ? q.OrderByDescending(d => d.RegisteredBy) : q.OrderBy(d => d.RegisteredBy),
            "postedby" => descendente ? q.OrderByDescending(d => d.PostedBy) : q.OrderBy(d => d.PostedBy),
            "registeredat" => descendente ? q.OrderByDescending(d => d.CreatedAt) : q.OrderBy(d => d.CreatedAt),
            "postedat" => descendente ? q.OrderByDescending(d => d.PostedAt) : q.OrderBy(d => d.PostedAt),
            "lines" => descendente ? q.OrderByDescending(d => d.Lines.Count(l => !l.IsDeleted)) : q.OrderBy(d => d.Lines.Count(l => !l.IsDeleted)),
            _ => descendente ? q.OrderByDescending(d => d.Date) : q.OrderBy(d => d.Date),
        };
        return descendente ? o.ThenByDescending(d => d.Number).ThenByDescending(d => d.Id) : o.ThenBy(d => d.Number).ThenBy(d => d.Id);
    }

    /// <summary>Las filas, con el tercero de cada comprobante (su nombre si es uno solo, «N terceros» si son varios) y la referencia de la reversión.</summary>
    public static async Task<List<ComprobanteResumenDto>> LeerAsync(IApplicationDbContext db, IQueryable<AccountingDocument> q, CancellationToken ct)
    {
        var filas = await q.Select(d => new
            {
                d.Id, d.PublicId, Tipo = d.VoucherType!.Code, TipoNombre = d.VoucherType!.Name, d.Number, d.Date, d.Description, d.Status, d.Kind, d.OriginModule,
                d.TotalDebit, d.TotalCredit, d.RegisteredBy, d.PostedBy, d.PostedAt, d.CreatedAt, Lineas = d.Lines.Count(l => !l.IsDeleted),
                Reversa = d.ReversesDocument == null ? null : d.ReversesDocument.VoucherType!.Code + "-" + d.ReversesDocument.Number,
                ReversadoPor = d.ReversedByDocument == null ? null : d.ReversedByDocument.VoucherType!.Code + "-" + d.ReversedByDocument.Number,
            })
            .ToListAsync(ct);
        var ids = filas.Select(f => f.Id).ToList();
        var personas = ids.Count == 0 ? [] : await db.JournalEntries.AsNoTracking()
            .Where(l => ids.Contains(l.DocumentId) && !l.IsDeleted && l.PersonId != null)
            .Select(l => new { l.DocumentId, PersonId = l.PersonId!.Value }).Distinct().ToListAsync(ct);
        var porDocumento = personas.GroupBy(p => p.DocumentId).ToDictionary(g => g.Key, g => g.Select(x => x.PersonId).ToList());
        var unicas = porDocumento.Values.Where(v => v.Count == 1).Select(v => v[0]).Distinct().ToList();
        var nombres = unicas.Count == 0 ? [] : (await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => unicas.Contains(p.Id))
                .Select(p => new { p.Id, p.TaxId, p.FirstName, p.OtherNames, p.LastName, p.SecondLastName, p.BusinessName }).ToListAsync(ct))
            .ToDictionary(p => p.Id, p => $"{p.TaxId} {PersonFactory.NombreVisible(p.FirstName, p.OtherNames, p.LastName, p.SecondLastName, p.BusinessName)}");

        string? Tercero(long documento) => porDocumento.TryGetValue(documento, out var lista)
            ? lista.Count == 1 ? nombres.GetValueOrDefault(lista[0]) : $"{lista.Count} terceros"
            : null;

        return filas.Select(d => new ComprobanteResumenDto(d.PublicId, d.Tipo, d.Number, d.Date, d.Description, d.Status.ToString(), d.Kind.ToString(), d.OriginModule,
                d.TotalDebit, d.TotalCredit, d.RegisteredBy, d.PostedBy, d.PostedAt, d.Lineas, d.TipoNombre, d.CreatedAt, Tercero(d.Id),
                d.ReversadoPor is { } por ? $"Reversado por {por}" : d.Reversa is { } a ? $"Reversa a {a}" : null))
            .ToList();
    }

    public static string Estado(string s) => s switch { "Draft" => "Borrador", "Posted" => "Contabilizado", "Reversed" => "Reversado", _ => s };

    public static string Clase(string s) => s switch { "Regular" => "Normal", "Opening" => "Apertura", "Closing" => "Cierre", "Reversal" => "Reversión", _ => s };
}
