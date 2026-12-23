using FluentValidation;
using IngenIA365ERP.Application.Channel.Common;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Channel;
using IngenIA365ERP.Domain.Enums.Channel;
using IngenIA365ERP.Domain.Platform;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Channel.Options;

/// <summary>Una opción en la pantalla de la empresa. <see cref="Missing"/> dice qué falta y <see cref="IsVisible"/> si el asociado la ve hoy.</summary>
public sealed record ChannelOptionDto(
    string? Code,
    Guid? PublicId,
    ChannelOptionKind Kind,
    string Name,
    string? CustomName,
    string? DefaultName,
    string Icon,
    string? Description,
    string? Url,
    string? Content,
    bool IsEnabled,
    bool QuickAccess,
    bool IsAvailable,
    string? Missing,
    bool IsVisible);

/// <summary>Las opciones de Cuenta365 de la empresa, en el orden del menú: las del catálogo y las propias (feature 039, FR-014, FR-016).</summary>
public sealed record GetChannelOptionsQuery : IRequest<Result<IReadOnlyList<ChannelOptionDto>>>;

public sealed class GetChannelOptionsQueryHandler(IApplicationDbContext db, IAdminDbContext admin, ICurrentTenantService cooperativa)
    : IRequestHandler<GetChannelOptionsQuery, Result<IReadOnlyList<ChannelOptionDto>>>
{
    public async Task<Result<IReadOnlyList<ChannelOptionDto>>> Handle(GetChannelOptionsQuery request, CancellationToken ct) =>
        Result.Success(await OpcionesDeLaEmpresa.LeerAsync(db, admin, cooperativa, ct));
}

internal static class OpcionesDeLaEmpresa
{
    public static async Task<IReadOnlyList<ChannelOptionDto>> LeerAsync(IApplicationDbContext db, IAdminDbContext admin, ICurrentTenantService cooperativa, CancellationToken ct) =>
        (await ResolverAsync(db, admin, cooperativa, ct)).Select(o =>
        {
            var catalogo = o.Tipo == ChannelOptionKind.System ? CatalogoDeOpciones.Buscar(o.Codigo) : null;
            return new ChannelOptionDto(catalogo?.Codigo, o.PublicId, o.Tipo, o.Nombre, o.NombrePropio, catalogo?.Nombre, o.Icono, o.Descripcion,
                o.Url, o.Contenido, o.Encendida, o.AccesoRapido, o.Disponible, o.Falta, o.SeVe);
        }).ToList();

    public static async Task<List<OpcionResuelta>> ResolverAsync(IApplicationDbContext db, IAdminDbContext admin, ICurrentTenantService cooperativa, CancellationToken ct)
    {
        var tenant = Guid.TryParse(cooperativa.TenantId, out var id) ? id : Guid.Empty;
        var disponibilidad = await admin.ChannelOptionAvailability.AsNoTracking().Where(d => d.TenantId == tenant).ToListAsync(ct);
        return OpcionesDelCanal.Resolver(await db.ChannelOptions.AsNoTracking().ToListAsync(ct), disponibilidad, await OpcionesDelCanal.FaltantesAsync(db, ct));
    }
}

/// <summary>Una opción como la dejó la empresa. Del catálogo lleva <see cref="Code"/>; una propia que ya existe, su <see cref="PublicId"/>.</summary>
public sealed record OpcionDeLaEmpresa(string? Code, Guid? PublicId, ChannelOptionKind Kind, string? Name, string? Icon, string? Url, string? Content,
    bool IsEnabled, bool QuickAccess);

/// <summary>
/// Guarda la lista entera, en el orden del menú (feature 039, FR-014, FR-017, FR-019). Es una sola operación porque el orden y los accesos
/// rápidos sólo tienen sentido juntos. Una propia que no viene en la lista se retira (baja lógica). El cambio queda auditado con el antes y
/// el después.
/// </summary>
public sealed record SaveChannelOptionsCommand(IReadOnlyList<OpcionDeLaEmpresa> Options) : IRequest<Result<IReadOnlyList<ChannelOptionDto>>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class SaveChannelOptionsCommandValidator : AbstractValidator<SaveChannelOptionsCommand>
{
    public SaveChannelOptionsCommandValidator()
    {
        RuleFor(x => x.Options).NotEmpty().WithMessage("Mande la lista de opciones.");
        RuleFor(x => x.Options)
            .Must(o => o.Count(x => x.IsEnabled && x.QuickAccess) <= CatalogoDeOpciones.MaximoDeAccesosRapidos)
            .When(x => x.Options is not null)
            .WithMessage($"La barra de la app admite hasta {CatalogoDeOpciones.MaximoDeAccesosRapidos} accesos rápidos.");
        RuleFor(x => x.Options)
            .Must(o => o.Count(x => x.Kind != ChannelOptionKind.System) <= OpcionPropia.MaximoPorLista)
            .When(x => x.Options is not null)
            .WithMessage($"Se pueden tener hasta {OpcionPropia.MaximoPorLista} enlaces y páginas propias.");
        RuleForEach(x => x.Options).ChildRules(o =>
        {
            o.RuleFor(x => x.Kind).IsInEnum().WithMessage("El tipo de opción no es válido.");
            o.RuleFor(x => x.Code).NotEmpty().When(x => x.Kind == ChannelOptionKind.System).WithMessage("Falta el código de una opción del catálogo.");
            o.RuleFor(x => x.Code).Empty().When(x => x.Kind != ChannelOptionKind.System).WithMessage("Un enlace o una página propia no lleva código.");
            o.RuleFor(x => x.Name).MaximumLength(OpcionPropia.MaximoDelNombre).WithMessage($"El nombre admite hasta {OpcionPropia.MaximoDelNombre} caracteres.");
            o.RuleFor(x => x.Icon).Must(IconosDeOpciones.Existe).When(x => !string.IsNullOrWhiteSpace(x.Icon)).WithMessage("Elija un ícono de la lista.");
            ReglasDeOpcionPropia.Aplicar(o, x => x.Kind, x => x.Name, x => x.Url, x => x.Content);
        });
    }
}

/// <summary>Las reglas del enlace y de la página, iguales para la empresa y para la plataforma.</summary>
internal static class ReglasDeOpcionPropia
{
    public static void Aplicar<T>(AbstractValidator<T> v, Func<T, ChannelOptionKind> tipo, System.Linq.Expressions.Expression<Func<T, string?>> nombre,
        System.Linq.Expressions.Expression<Func<T, string?>> url, System.Linq.Expressions.Expression<Func<T, string?>> contenido)
    {
        v.RuleFor(nombre).NotEmpty().When(x => tipo(x) != ChannelOptionKind.System).WithMessage("Escriba el nombre del enlace o de la página.");
        v.RuleFor(url).Must(OpcionPropia.EnlaceValido).When(x => tipo(x) == ChannelOptionKind.Link)
            .WithMessage("El enlace va completo y con https (por ejemplo, https://www.ejemplo.com).");
        v.RuleFor(url).Empty().When(x => tipo(x) != ChannelOptionKind.Link).WithMessage("Sólo un enlace lleva dirección.");
        v.RuleFor(contenido).NotEmpty().When(x => tipo(x) == ChannelOptionKind.Page).WithMessage("Escriba el contenido de la página.")
            .MaximumLength(OpcionPropia.MaximoDelContenido).WithMessage($"La página admite hasta {OpcionPropia.MaximoDelContenido:N0} caracteres.");
        v.RuleFor(contenido).Empty().When(x => tipo(x) != ChannelOptionKind.Page).WithMessage("Sólo una página lleva contenido.");
    }
}

public sealed class SaveChannelOptionsCommandHandler(IApplicationDbContext db, IAdminDbContext admin, ICurrentTenantService cooperativa,
    IDateTimeService reloj, ICurrentUserService usuario, AuditoriaDelCanal auditoria)
    : IRequestHandler<SaveChannelOptionsCommand, Result<IReadOnlyList<ChannelOptionDto>>>
{
    public async Task<Result<IReadOnlyList<ChannelOptionDto>>> Handle(SaveChannelOptionsCommand r, CancellationToken ct)
    {
        var antes = await OpcionesDeLaEmpresa.ResolverAsync(db, admin, cooperativa, ct);
        var actuales = antes.ToDictionary(o => o.Codigo, StringComparer.Ordinal);
        var guardadas = await db.ChannelOptions.ToListAsync(ct);
        var vistas = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < r.Options.Count; i++)
        {
            var o = r.Options[i];
            ChannelOption fila;
            if (o.Kind == ChannelOptionKind.System)
            {
                var catalogo = CatalogoDeOpciones.Buscar(o.Code);
                if (catalogo is null) return Falla(ErroresDeOpciones.Desconocida, $"«{o.Code}» no es una opción de la app.");
                // Lo que ya estaba encendido se queda como estaba: si la plataforma la vuelve a dar, aparece sin que nadie haga nada.
                if (o.IsEnabled && actuales[catalogo.Codigo] is { Disponible: false, Encendida: false })
                    return Falla(ErroresDeOpciones.NoDisponible, $"«{catalogo.Nombre}» no está disponible en el plan de la empresa.");
                fila = guardadas.FirstOrDefault(g => g.Code == catalogo.Codigo) ?? Nueva(new ChannelOption { Code = catalogo.Codigo });
                if (!vistas.Add(catalogo.Codigo)) return Falla(ErroresDeOpciones.Repetida, $"«{catalogo.Nombre}» viene dos veces en la lista.");
                fila.Name = Texto(o.Name) is { } n && n != catalogo.Nombre ? n : null;
                fila.Icon = Texto(o.Icon) is { } ic && ic != catalogo.Icono ? ic : null;
            }
            else
            {
                if (o.PublicId is { } id)
                {
                    var existente = guardadas.FirstOrDefault(g => g.Code is null && g.PublicId == id);
                    if (existente is null) return Falla(ErroresDeOpciones.NoExiste, "Un enlace o una página de la lista ya no existe. Actualice y repita el cambio.");
                    if (!vistas.Add(OpcionPropia.Codigo(id))) return Falla(ErroresDeOpciones.Repetida, $"«{o.Name}» viene dos veces en la lista.");
                    fila = existente;
                }
                else
                {
                    fila = Nueva(new ChannelOption());
                    vistas.Add(OpcionPropia.Codigo(fila.PublicId));
                }
                fila.Kind = o.Kind;
                fila.Name = Texto(o.Name);
                fila.Icon = Texto(o.Icon) ?? (o.Kind == ChannelOptionKind.Link ? "link" : "info");
                fila.Url = o.Kind == ChannelOptionKind.Link ? o.Url!.Trim() : null;
                fila.Content = o.Kind == ChannelOptionKind.Page ? o.Content!.Trim() : null;
            }
            fila.SortOrder = i + 1;
            fila.IsEnabled = o.IsEnabled;
            fila.QuickAccess = o.IsEnabled && o.QuickAccess;
        }

        foreach (var retirada in guardadas.Where(g => g.Code is null && !vistas.Contains(OpcionPropia.Codigo(g.PublicId))))
        {
            retirada.IsDeleted = true;
            retirada.DeletedAt = reloj.UtcNow;
            retirada.DeletedBy = usuario.UserName;
        }

        await db.SaveChangesAsync(ct);
        var despues = await OpcionesDeLaEmpresa.ResolverAsync(db, admin, cooperativa, ct);
        await auditoria.AgregarAsync(AuditoriaDelCanal.EventoOpcionesCambiadas, nameof(ChannelOption), null, Foto(antes, despues), Foto(despues, antes), ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(await OpcionesDeLaEmpresa.LeerAsync(db, admin, cooperativa, ct));

        ChannelOption Nueva(ChannelOption fila)
        {
            db.ChannelOptions.Add(fila);
            return fila;
        }

        static Result<IReadOnlyList<ChannelOptionDto>> Falla(string codigo, string mensaje) => Result.Failure<IReadOnlyList<ChannelOptionDto>>(codigo, mensaje);
    }

    /// <summary>Lo que se audita de un lado del cambio. El texto de una página va sólo si cambió: una página larga no se repite en cada cambio de orden.</summary>
    private static object Foto(IReadOnlyList<OpcionResuelta> lado, IReadOnlyList<OpcionResuelta> otro)
    {
        var delOtro = otro.ToDictionary(o => o.Codigo, StringComparer.Ordinal);
        return lado.Select((o, i) => new
        {
            order = i + 1,
            code = o.Codigo,
            name = o.Nombre,
            icon = o.Icono,
            enabled = o.Encendida,
            quick = o.AccesoRapido,
            url = o.Url,
            content = delOtro.TryGetValue(o.Codigo, out var x) && x.Contenido == o.Contenido ? null : o.Contenido,
        }).ToList();
    }

    private static string? Texto(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
