using Carter;
using IngenIA365ERP.API.Endpoints.Common;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Core.Associates.Commands.RegisterAssociate;
using IngenIA365ERP.Application.Core.Associates.Commands.RegisterAssociateWithPerson;
using IngenIA365ERP.Application.Core.Associates.Commands.RejoinAssociate;
using IngenIA365ERP.Application.Core.Associates.Commands.SaveAssociateWithPerson;
using IngenIA365ERP.Application.Core.Associates.Commands.UpdateAssociate;
using IngenIA365ERP.Application.Core.Associates.Imports;
using IngenIA365ERP.Application.Core.Associates.Queries;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Core;

public class AssociatesEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/core/associates")
            .WithTags("Associates")
            .RequireAuthorization();

        group.MapGet("/", async ([AsParameters] ListAssociatesQuery query, ISender sender) =>
        {
            var result = await sender.Send(query);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.BadRequest(result.Error);
        }).WithName("ListAssociates").RequirePermission("Core.Associates.View");

        group.MapGet("/{id:guid}", async (Guid id, ISender sender) =>
        {
            var result = await sender.Send(new GetAssociateByIdQuery(id));
            return result.IsSuccess ? Results.Ok(result.Value) : Results.NotFound(result.Error);
        }).WithName("GetAssociateById").RequirePermission("Core.Associates.View");

        // GET asociado por PersonId — util cuando ya tienes la persona y quieres
        // saber si tiene rol asociado.
        group.MapGet("/by-person/{personId:guid}", async (Guid personId, ISender sender) =>
        {
            var result = await sender.Send(new GetAssociateByPersonIdQuery(personId));
            return result.IsSuccess ? Results.Ok(result.Value) : Results.NotFound(result.Error);
        }).WithName("GetAssociateByPersonId").RequirePermission("Core.Associates.View");

        group.MapPost("/", async (RegisterAssociateCommand command, ISender sender) =>
        {
            var result = await sender.Send(command);
            return result.IsSuccess
                ? Results.Created($"/api/core/associates/{result.Value}", result.Value)
                : Results.BadRequest(result.Error);
        }).WithName("RegisterAssociate").RequirePermission("Core.Associates.Create");

        // Feature 008 (US2): persona nueva y asociado en un solo paso, atómico. Exige crear el
        // asociado Y la persona (dos RequirePermission encadenados = AND); con uno solo, 404.
        group.MapPost("/with-person", async (RegisterAssociateWithPersonCommand command, ISender sender) =>
        {
            var result = await sender.Send(command);
            // Éxito: 201 con la ubicación del asociado. Fallo: el Result tal cual, para que
            // ErrorEnvelopeFilter lo traduzca al envelope canónico (422 con código).
            return result.IsSuccess
                ? (object)Results.Created($"/api/core/associates/{result.Value.AssociatePublicId}", result.Value)
                : result;
        }).WithName("RegisterAssociateWithPerson")
          .AddEndpointFilter<ErrorEnvelopeFilter>()
          .RequirePermission("Core.Associates.Create")
          .RequirePermission("Core.People.Create");

        group.MapPut("/{id:guid}", async (Guid id, UpdateAssociateCommand command, ISender sender) =>
        {
            if (command.PublicId != id) command = command with { PublicId = id };
            var result = await sender.Send(command);
            return result.IsSuccess ? Results.NoContent() : Results.BadRequest(result.Error);
        }).WithName("UpdateAssociate").RequirePermission("Core.Associates.Update");

        // Feature 029 (HU1, HU4): la ficha guarda la afiliación y, si vino, la corrección de la persona en un paso. La ruta exige el
        // permiso del rol; el de la persona (Core.People.Update) lo comprueba el handler sólo si hay corrección.
        group.MapPut("/{id:guid}/with-person", async (Guid id, UpdateAssociateWithPersonCommand command, ISender sender) =>
        {
            command = command with
            {
                AssociatePublicId = id,
                Associate = command.Associate is null ? null! : command.Associate with { PublicId = id },
            };
            var result = await sender.Send(command);
            return result.IsSuccess ? (object)Results.NoContent() : result;
        }).WithName("UpdateAssociateWithPerson")
          .AddEndpointFilter<ErrorEnvelopeFilter>()
          .RequirePermission("Core.Associates.Update");

        // 2026-12-09 (pedido del dueño): el reingreso de un retirado, con fecha y motivo. Deja la ficha vigente con su fecha de reingreso, conserva
        // la de retiro y, en la misma transacción, la Cartera desiste el retiro sin liquidar y levanta el bloqueo por retiro. Sólo el administrador.
        group.MapPost("/{id:guid}/rejoin", async (Guid id, RejoinAssociateRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new RejoinAssociateCommand(id, body.RejoinDate, body.Reason ?? string.Empty)
                {
                    AssociateVersion = body.Version,
                    OperationKey = http.ClaveDeOperacion(),
                }, ct))
            .WithName("RejoinAssociate")
            .ConClaveDeOperacion()
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Core.Associates.Rejoin");

        group.MapPost("/for-person", async (RegisterAssociateForPersonCommand command, ISender sender) =>
        {
            var result = await sender.Send(command);
            return result.IsSuccess ? (object)Results.Created($"/api/core/associates/{result.Value}", result.Value) : result;
        }).WithName("RegisterAssociateForPerson")
          .AddEndpointFilter<ErrorEnvelopeFilter>()
          .RequirePermission("Core.Associates.Create");

        // Feature 016 (US3): GET /api/core/associates/template.xlsx y POST /api/core/associates/import?mode=review|apply, con la
        // mecánica común de plantillas (Core.Associates.View para descargar, Core.Associates.Create para importar; actualizar un
        // asociado existente exige además Core.Associates.Update, que comprueba el handler).
        group.MapPlantillaDePlataformaConExistentes(PlantillaDeAsociados.Clave, "Core_Associates",
            (modo, archivo, motivo, existentes, clave) => new ImportAssociatesCommand(modo, archivo, motivo, existentes) { OperationKey = clave });
    }

    /// <summary>El cuerpo del reingreso: la fecha, el motivo y la versión de la ficha que se leyó (2026-12-09).</summary>
    public sealed record RejoinAssociateRequest(DateOnly RejoinDate, string? Reason, string? Version);
}
