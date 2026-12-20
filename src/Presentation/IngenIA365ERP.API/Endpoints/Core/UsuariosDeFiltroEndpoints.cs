using Carter;
using IngenIA365ERP.Application.Common.Identidad;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Core;

/// <summary>
/// El selector común de usuario de los filtros (decisión del dueño del 2026-12-20): cada usuario de la cooperativa con su nombre y apellido
/// (<c>texto</c>) y su clave (<c>clave</c>: el correo; sin correo, el usuario del documento), que es lo que guardan las columnas de «quién» y
/// lo que los filtros buscan. Lo lee cualquier usuario con sesión, como los demás catálogos de Core.
/// </summary>
public sealed class UsuariosDeFiltroEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/core/user-filter-options", async (bool? includeInactive, ISender sender, CancellationToken ct) =>
            {
                var r = await sender.Send(new UsuariosParaFiltroQuery(includeInactive ?? true), ct);
                return r.IsSuccess ? Results.Ok(r.Value) : Results.BadRequest(r.Error);
            })
            .WithTags("Users")
            .WithName("UserFilterOptions")
            .RequireAuthorization();
    }
}
