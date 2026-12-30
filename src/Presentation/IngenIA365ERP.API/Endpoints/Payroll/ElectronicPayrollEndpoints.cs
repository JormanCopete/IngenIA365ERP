using Carter;
using IngenIA365ERP.API.Endpoints.Attachments;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Payroll.ElectronicPayroll;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Payroll;

/// <summary>
/// Feature 010 (US6, contracts/api.md §8.0): la nómina electrónica por IngenIA Conecta. Permiso por tramo: ver, generar (también las notas de
/// ajuste), transmitir y administrar la habilitación. Transmitir sólo encola; el envío es del procesador de fondo.
/// </summary>
public sealed class ElectronicPayrollEndpoints : ICarterModule
{
    public sealed record GenerateBody(IReadOnlyList<Guid>? EmployeePublicIds);
    public sealed record TransmitBody(IReadOnlyList<Guid> DocumentPublicIds);
    public sealed record EnabledBody(bool Enabled);

    private const string View = "Payroll.ElectronicPayroll.View";
    private const string Generate = "Payroll.ElectronicPayroll.Generate";
    private const string Transmit = "Payroll.ElectronicPayroll.Transmit";
    private const string Manage = "Payroll.ElectronicPayroll.Manage";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/payroll/electronic-payroll").WithTags("PayrollElectronicPayroll").RequireAuthorization();

        group.MapGet("/settings", async (ISender sender, CancellationToken ct) => await sender.Send(new GetElectronicPayrollSettingsQuery(), ct))
            .WithName("Payroll_ElectronicPayroll_GetSettings").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(View);

        group.MapPut("/settings", async (UpdateElectronicPayrollSettingsCommand body, ISender sender, CancellationToken ct) => await sender.Send(body, ct))
            .WithName("Payroll_ElectronicPayroll_UpdateSettings").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Manage);

        group.MapPut("/settings/enabled", async (EnabledBody body, ISender sender, CancellationToken ct) => await sender.Send(new SetElectronicPayrollEnabledCommand(body.Enabled), ct))
            .WithName("Payroll_ElectronicPayroll_SetEnabled").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Manage);

        group.MapPost("/settings/check", async (ISender sender, CancellationToken ct) => await sender.Send(new CheckElectronicPayrollServiceQuery(), ct))
            .WithName("Payroll_ElectronicPayroll_Check").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Manage);

        group.MapGet("/{year:int}/{month:int}", async (int year, int month, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetElectronicPayrollMonthQuery((short)year, (byte)month), ct))
            .WithName("Payroll_ElectronicPayroll_Month").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(View);

        group.MapPost("/{year:int}/{month:int}/generate", async (int year, int month, GenerateBody? body, ISender sender, CancellationToken ct) =>
                await sender.Send(new GenerateElectronicPayrollCommand((short)year, (byte)month, body?.EmployeePublicIds), ct))
            .WithName("Payroll_ElectronicPayroll_Generate").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Generate);

        group.MapGet("/documents/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new GetElectronicPayrollDocumentQuery(id), ct))
            .WithName("Payroll_ElectronicPayroll_Document").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(View);

        group.MapPost("/documents/transmit", async (TransmitBody body, ISender sender, CancellationToken ct) =>
                await sender.Send(new TransmitElectronicPayrollCommand(body.DocumentPublicIds ?? []), ct))
            .WithName("Payroll_ElectronicPayroll_Transmit").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Transmit);

        group.MapPost("/documents/{id:guid}/retry", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new RetryElectronicPayrollCommand(id), ct))
            .WithName("Payroll_ElectronicPayroll_Retry").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Transmit);

        group.MapPost("/documents/{id:guid}/adjust", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new AdjustElectronicPayrollCommand(id), ct))
            .WithName("Payroll_ElectronicPayroll_Adjust").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Generate);

        group.MapPost("/documents/{id:guid}/files/{file}/download-link", async (Guid id, PayrollServiceFile file, ISender sender, CancellationToken ct) =>
                await sender.Send(new ElectronicPayrollFileLinkCommand(id, file), ct))
            .WithName("Payroll_ElectronicPayroll_FileLink").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(View)
            .RequireRateLimiting(LimiteDeAdjuntos.Politica);
    }
}
