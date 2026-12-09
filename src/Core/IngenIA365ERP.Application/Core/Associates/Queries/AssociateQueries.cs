using IngenIA365ERP.Application.Common.Concurrencia;
﻿using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Core.People.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Core.Associates.Queries;

/// <summary>
/// DTO de Asociado para listado. Datos personales (nombre, documento, contacto)
/// vienen de COR_People via JOIN. Datos del rol (afiliacion, empleador externo,
/// scoring) vienen de COR_Associates.
/// </summary>
public record AssociateRowDto(
    Guid PublicId,
    Guid PersonPublicId,
    string IdentificationNumber,
    string FullName,
    string? Email,
    string? Phone,
    string? Mobile,
    string? CityName,
    DateOnly? JoinDate,
    string? Status,
    decimal ContributionRate,
    decimal ExternalSalary,
    string? ExternalEmployerName,
    Guid? AssociateGroupPublicId = null,
    string? AssociateGroupCode = null,
    string? AssociateGroupName = null);

public record ListAssociatesQuery : IRequest<Result<PagedList<AssociateRowDto>>>
{
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string? SearchTerm { get; init; }
    public string? Status { get; init; }
    public Guid? AssociateGroupPublicId { get; init; }

    /// <summary>2026-11-24 (pedido del dueño): los filtros de las columnas de la lista, en el servidor y sin distinguir mayúsculas.</summary>
    public string? TaxId { get; init; }

    public string? Name { get; init; }

    public string? Employer { get; init; }
}

public class ListAssociatesQueryHandler(IApplicationDbContext context)
    : IRequestHandler<ListAssociatesQuery, Result<PagedList<AssociateRowDto>>>
{
    public async Task<Result<PagedList<AssociateRowDto>>> Handle(
        ListAssociatesQuery request, CancellationToken ct)
    {
        var query = from a in context.Associates.AsNoTracking().Where(a => !a.IsDeleted)
                    join p in context.People.AsNoTracking() on a.PersonId equals p.Id
                    where !p.IsDeleted
                    select new { a, p };

        if (!string.IsNullOrWhiteSpace(request.Status))
            query = query.Where(x => x.a.Status == request.Status);

        if (request.AssociateGroupPublicId is { } grupo)
            query = query.Where(x => x.a.AssociateGroup != null && x.a.AssociateGroup.PublicId == grupo);

        // 2026-11-24 (pedido del dueño): como en Personas, la búsqueda no distingue mayúsculas y cada palabra puede caer en un campo distinto
        // («juan perez» encuentra a Juan Carlos Pérez… salvo la tilde). Antes era Contains literal: en PostgreSQL «perez» no encontraba «PEREZ».
        foreach (var palabra in People.Queries.ListPeopleQueryHandler.Palabras(request.SearchTerm))
        {
            query = query.Where(x =>
                x.p.TaxId.ToLower().Contains(palabra)
                || x.p.FirstName.ToLower().Contains(palabra)
                || (x.p.OtherNames != null && x.p.OtherNames.ToLower().Contains(palabra))
                || x.p.LastName.ToLower().Contains(palabra)
                || (x.p.SecondLastName != null && x.p.SecondLastName.ToLower().Contains(palabra))
                || (x.p.BusinessName != null && x.p.BusinessName.ToLower().Contains(palabra))
                || (x.a.ExternalEmployerName != null && x.a.ExternalEmployerName.ToLower().Contains(palabra)));
        }
        if (People.Queries.ListPeopleQueryHandler.Texto(request.TaxId) is { } documento)
            query = query.Where(x => x.p.TaxId.ToLower().Contains(documento));
        foreach (var palabra in People.Queries.ListPeopleQueryHandler.Palabras(request.Name))
        {
            query = query.Where(x =>
                x.p.FirstName.ToLower().Contains(palabra)
                || (x.p.OtherNames != null && x.p.OtherNames.ToLower().Contains(palabra))
                || x.p.LastName.ToLower().Contains(palabra)
                || (x.p.SecondLastName != null && x.p.SecondLastName.ToLower().Contains(palabra))
                || (x.p.BusinessName != null && x.p.BusinessName.ToLower().Contains(palabra)));
        }
        if (People.Queries.ListPeopleQueryHandler.Texto(request.Employer) is { } empresa)
            query = query.Where(x => x.a.ExternalEmployerName != null && x.a.ExternalEmployerName.ToLower().Contains(empresa));

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(x => x.p.LastName).ThenBy(x => x.p.FirstName)
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(x => new AssociateRowDto(
                x.a.PublicId,
                x.p.PublicId,
                x.p.TaxId,
                PersonFactory.NombreVisible(x.p.FirstName, x.p.OtherNames, x.p.LastName, x.p.SecondLastName, x.p.BusinessName),
                x.p.Email,
                x.p.Phone1,
                x.p.Mobile,
                x.p.City != null ? x.p.City.Name : null,
                x.a.JoinDate,
                x.a.Status,
                x.a.ContributionRate,
                x.a.ExternalSalary,
                x.a.ExternalEmployerName,
                x.a.AssociateGroup != null ? x.a.AssociateGroup.PublicId : (Guid?)null,
                x.a.AssociateGroup != null ? x.a.AssociateGroup.Code : null,
                x.a.AssociateGroup != null ? x.a.AssociateGroup.Name : null))
            .ToListAsync(ct);

        return Result.Success(new PagedList<AssociateRowDto>(
            items, totalCount, request.PageNumber, request.PageSize));
    }
}

/// <summary>DTO completo del asociado para edicion.</summary>
public record AssociateEditDto(
    Guid PublicId,
    Guid PersonPublicId,
    string PersonName,
    string IdentificationNumber,
    DateOnly? JoinDate,
    decimal ContributionRate,
    Guid? EmployerCompanyPublicId,
    Guid? BranchPublicId,
    Guid? AssociateGroupPublicId,
    Guid? SectionPublicId,
    short CutoffDay,
    string? Status,
    string? CategoryRating,
    Guid? AdvisorPublicId,
    Guid? CommitteePublicId,
    string? AssociateClass,
    string? PaymentType,
    decimal ContributionPledged,
    // Empleo externo
    string? ExternalEmployerName,
    DateOnly? ExternalEmploymentStartDate,
    decimal ExternalSalary,
    string? ExternalSalaryType,
    decimal ExternalSeverance,
    string? ExternalSeveranceFund,
    string? ExternalOtherIncomeDescription,
    // Banca deposito
    Guid? DepositBankPublicId,
    string? DepositBankAccountNumber,
    string? DepositBankAccountType,
    // Scoring
    bool AuthCentralRisk,
    decimal CreditLimit,
    decimal PosCardLimit,
    decimal InsuranceRiskRate,
    bool IsSiplaExempt,
    bool SinglePromissoryNote,
    bool PledgesContributions,
    bool InManagement,
    // Estados rol
    bool IsFromGovernment,
    bool IsPublicResourceAdmin,
    bool IsPensioner,
    bool IsInsubordinate,
    bool IsOnVacation,
    bool IsOnUnpaidLeave,
    // Conyuge laboral
    string? SpouseEmployer,
    decimal SpouseSalary,
    string? SpousePosition,
    string? SpouseProfession,
    // Feature 029 (FR-010): la versión que leyó la ficha.
    string? Version = null)
{
    // 2026-12-09 (reingreso del asociado): la historia del retiro, de sólo lectura en la pestaña Afiliación, y si hoy está retirado por la regla de
    // la ficha (Associate.RetiradoEn): de eso depende que la pantalla ofrezca «Reingresar…» y bloquee el estado.
    public DateOnly? WithdrawalDate { get; init; }

    public string? WithdrawalReasonName { get; init; }

    public DateOnly? RejoinDate { get; init; }

    public bool IsWithdrawn { get; init; }

    /// <summary>Los cuatro datos del retiro y el reingreso, a la fecha <paramref name="hoy"/>.</summary>
    public AssociateEditDto ConRetiro(IngenIA365ERP.Domain.Entities.Core.Associate a, DateOnly hoy) => this with
    {
        WithdrawalDate = a.WithdrawalDate,
        WithdrawalReasonName = a.WithdrawalReason?.Name,
        RejoinDate = a.RejoinDate,
        IsWithdrawn = a.RetiradoEn(hoy),
    };
}

/// <summary>
/// Recupera el rol asociado para una persona dada (si existe).
/// Si la persona no tiene rol asociado, devuelve NotFound.
/// </summary>
public record GetAssociateByPersonIdQuery(Guid PersonPublicId) : IRequest<Result<AssociateEditDto>>;

public class GetAssociateByPersonIdQueryHandler(IApplicationDbContext context, IDateTimeService? reloj = null)
    : IRequestHandler<GetAssociateByPersonIdQuery, Result<AssociateEditDto>>
{
    public async Task<Result<AssociateEditDto>> Handle(GetAssociateByPersonIdQuery request, CancellationToken ct)
    {
        var entity = await context.Associates
            .AsNoTracking()
            .Include(a => a.Person)
            .Include(a => a.EmployerCompany)
            .Include(a => a.Branch)
            .Include(a => a.AssociateGroup)
            .Include(a => a.Section)
            .Include(a => a.Advisor)
            .Include(a => a.Committee)
            .Include(a => a.WithdrawalReason)
            .FirstOrDefaultAsync(a => a.Person.PublicId == request.PersonPublicId && !a.IsDeleted, ct);

        if (entity is null)
            return Result.Failure<AssociateEditDto>(new Error("Associate.NotFound",
                "Esta persona aun no tiene el rol asociado."));

        Guid? depositBankPublicId = null;
        if (entity.DepositBankId.HasValue)
        {
            var bank = await context.Banks.AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == entity.DepositBankId.Value, ct);
            depositBankPublicId = bank?.PublicId;
        }

        var p = entity.Person;
        return Result.Success(new AssociateEditDto(
            entity.PublicId, p.PublicId,
            PersonFactory.NombreVisible(p.FirstName, p.OtherNames, p.LastName, p.SecondLastName, p.BusinessName),
            p.TaxId,
            entity.JoinDate, entity.ContributionRate,
            entity.EmployerCompany?.PublicId, entity.Branch?.PublicId, entity.AssociateGroup?.PublicId,
            entity.Section?.PublicId, entity.CutoffDay, entity.Status, entity.CategoryRating,
            entity.Advisor?.PublicId, entity.Committee?.PublicId,
            entity.AssociateClass, entity.PaymentType, entity.ContributionPledged,
            entity.ExternalEmployerName, entity.ExternalEmploymentStartDate,
            entity.ExternalSalary, entity.ExternalSalaryType, entity.ExternalSeverance,
            entity.ExternalSeveranceFund, entity.ExternalOtherIncomeDescription,
            depositBankPublicId, entity.DepositBankAccountNumber, entity.DepositBankAccountType,
            entity.AuthCentralRisk, entity.CreditLimit, entity.PosCardLimit, entity.InsuranceRiskRate,
            entity.IsSiplaExempt, entity.SinglePromissoryNote, entity.PledgesContributions, entity.InManagement,
            entity.IsFromGovernment, entity.IsPublicResourceAdmin, entity.IsPensioner, entity.IsInsubordinate,
            entity.IsOnVacation, entity.IsOnUnpaidLeave,
            entity.SpouseEmployer, entity.SpouseSalary, entity.SpousePosition, entity.SpouseProfession,
            VersionDeRegistro.De(entity)).ConRetiro(entity, HoyDeLaFicha.Hoy(reloj)));
    }
}

public record GetAssociateByIdQuery(Guid PublicId) : IRequest<Result<AssociateEditDto>>;

/// <summary>Hoy en Colombia para la regla del retiro; sin reloj (un doble de prueba), el reloj del sistema.</summary>
internal static class HoyDeLaFicha
{
    public static DateOnly Hoy(IDateTimeService? reloj) => reloj?.HoyLocal ?? DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-5));
}

public class GetAssociateByIdQueryHandler(IApplicationDbContext context, IDateTimeService? reloj = null)
    : IRequestHandler<GetAssociateByIdQuery, Result<AssociateEditDto>>
{
    public async Task<Result<AssociateEditDto>> Handle(GetAssociateByIdQuery request, CancellationToken ct)
    {
        var entity = await context.Associates
            .AsNoTracking()
            .Include(a => a.Person)
            .Include(a => a.EmployerCompany)
            .Include(a => a.Branch)
            .Include(a => a.AssociateGroup)
            .Include(a => a.Section)
            .Include(a => a.Advisor)
            .Include(a => a.Committee)
            .Include(a => a.WithdrawalReason)
            .FirstOrDefaultAsync(a => a.PublicId == request.PublicId && !a.IsDeleted, ct);

        if (entity is null)
            return Result.Failure<AssociateEditDto>(new Error("Associate.NotFound", "Asociado no encontrado."));

        // Resolve DepositBank PublicId (BankId is int? in Associate)
        Guid? depositBankPublicId = null;
        if (entity.DepositBankId.HasValue)
        {
            var bank = await context.Banks.AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == entity.DepositBankId.Value, ct);
            depositBankPublicId = bank?.PublicId;
        }

        var p = entity.Person;
        return Result.Success(new AssociateEditDto(
            entity.PublicId,
            p.PublicId,
            PersonFactory.NombreVisible(p.FirstName, p.OtherNames, p.LastName, p.SecondLastName, p.BusinessName),
            p.TaxId,
            entity.JoinDate,
            entity.ContributionRate,
            entity.EmployerCompany?.PublicId,
            entity.Branch?.PublicId,
            entity.AssociateGroup?.PublicId,
            entity.Section?.PublicId,
            entity.CutoffDay,
            entity.Status,
            entity.CategoryRating,
            entity.Advisor?.PublicId,
            entity.Committee?.PublicId,
            entity.AssociateClass,
            entity.PaymentType,
            entity.ContributionPledged,
            entity.ExternalEmployerName,
            entity.ExternalEmploymentStartDate,
            entity.ExternalSalary,
            entity.ExternalSalaryType,
            entity.ExternalSeverance,
            entity.ExternalSeveranceFund,
            entity.ExternalOtherIncomeDescription,
            depositBankPublicId,
            entity.DepositBankAccountNumber,
            entity.DepositBankAccountType,
            entity.AuthCentralRisk,
            entity.CreditLimit,
            entity.PosCardLimit,
            entity.InsuranceRiskRate,
            entity.IsSiplaExempt,
            entity.SinglePromissoryNote,
            entity.PledgesContributions,
            entity.InManagement,
            entity.IsFromGovernment,
            entity.IsPublicResourceAdmin,
            entity.IsPensioner,
            entity.IsInsubordinate,
            entity.IsOnVacation,
            entity.IsOnUnpaidLeave,
            entity.SpouseEmployer,
            entity.SpouseSalary,
            entity.SpousePosition,
            entity.SpouseProfession,
            VersionDeRegistro.De(entity)).ConRetiro(entity, HoyDeLaFicha.Hoy(reloj)));
    }
}
