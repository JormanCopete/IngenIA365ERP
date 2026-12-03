using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Entities.Receipts.Configuration;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Setup;

// Feature 032 (2026-12-03, pedido del dueño: las tarifas de descuento del SOAT también en la caja): la tabla de opciones de descuento de cada concepto vario y la
// cuenta del fondo que las asume. (nuevo)

/// <summary>Las opciones de descuento de un concepto (todas, con su vigencia) y la cuenta del descuento a hoy. (nuevo)</summary>
public sealed record DescuentosDelConceptoDto(Guid MiscConceptPublicId, string Code, string Name, IReadOnlyList<OpcionDeDescuentoDeConceptoDto> Options,
    CuentaDeConceptoVarioDto? Account);

/// <summary>Los códigos de error de las opciones de descuento. (nuevo)</summary>
public static class CodigosDeDescuentosDeConceptos
{
    public const string ConceptoInvalido = "Receipts.MiscConcept.DiscountConceptInvalid";
    public const string Traslape = "Receipts.MiscConcept.DiscountOverlaps";
    public const string NoExiste = "Receipts.MiscConcept.DiscountNotFound";
}

/// <summary><c>GET /api/receipts/misc-concepts/{id}/discount-options</c> (<c>Receipts.Setup.View</c>). (nuevo)</summary>
public sealed record GetMiscConceptDiscountsQuery(Guid MiscConceptPublicId) : IRequest<Result<DescuentosDelConceptoDto>>;

public sealed class GetMiscConceptDiscountsQueryHandler(IApplicationDbContext db, IContabilidadParaRecaudo? contabilidad = null, IDateTimeService? reloj = null)
    : IRequestHandler<GetMiscConceptDiscountsQuery, Result<DescuentosDelConceptoDto>>
{
    public async Task<Result<DescuentosDelConceptoDto>> Handle(GetMiscConceptDiscountsQuery request, CancellationToken ct)
    {
        var concepto = await db.MiscConcepts.AsNoTracking().FirstOrDefaultAsync(c => c.PublicId == request.MiscConceptPublicId, ct);
        if (concepto is null) return Result.Failure<DescuentosDelConceptoDto>(ErroresDeRecaudo.NoEncontrado("El concepto vario"));
        return Result.Success(await DescuentosDelConcepto.DtoAsync(db, contabilidad, reloj, concepto, ct));
    }
}

internal static class DescuentosDelConcepto
{
    public static async Task<DescuentosDelConceptoDto> DtoAsync(IApplicationDbContext db, IContabilidadParaRecaudo? contabilidad, IDateTimeService? reloj,
        MiscConcept concepto, CancellationToken ct)
    {
        var opciones = await db.MiscConceptDiscountOptions.AsNoTracking().Where(o => o.MiscConceptId == concepto.Id)
            .OrderBy(o => o.Code).ThenByDescending(o => o.ValidFrom).ToListAsync(ct);
        var hoy = reloj?.HoyLocal ?? DateOnly.FromDateTime(DateTime.Now);
        var cuenta = contabilidad is null ? null : await contabilidad.CuentaDelDescuentoDeConceptoAsync(concepto.Code, hoy, ct);
        return new DescuentosDelConceptoDto(concepto.PublicId, concepto.Code, concepto.Name, opciones.Select(DescuentosDeConceptos.Dto).ToList(), cuenta);
    }

    /// <summary>Un concepto de ingreso, activo o no, que no sea de anticipo ni del sistema.</summary>
    public static async Task<Result<MiscConcept>> ConceptoAsync(IApplicationDbContext db, Guid publicId, CancellationToken ct)
    {
        var concepto = await db.MiscConcepts.AsNoTracking().FirstOrDefaultAsync(c => c.PublicId == publicId, ct);
        if (concepto is null) return Result.Failure<MiscConcept>(ErroresDeRecaudo.NoEncontrado("El concepto vario"));
        if (concepto.Direction != MiscConceptDirection.Income || concepto.IsAdvance || concepto.IsSystem)
            return Result.Failure<MiscConcept>(new Error(CodigosDeDescuentosDeConceptos.ConceptoInvalido,
                $"El concepto {concepto.Code} no admite descuentos: sólo un concepto de ingreso que no sea anticipo ni del sistema."));
        return Result.Success(concepto);
    }
}

/// <summary>
/// <c>POST /api/receipts/misc-concepts/{id}/discount-options</c> (<c>Receipts.Setup.Manage</c>): una opción nueva o una tarifa nueva de una opción existente desde
/// <see cref="ValidFrom"/>. Si el mismo código tiene una tarifa abierta que empezó antes, se cierra la víspera; una que empieza ese día o después se rechaza. (nuevo)
/// </summary>
public sealed record CreateMiscConceptDiscountOptionCommand(Guid MiscConceptPublicId, string Code, string Name, decimal Fraction, decimal? Amount,
    bool OnlyAssociates, DateOnly ValidFrom, DateOnly? ValidTo = null) : IRequest<Result<DescuentosDelConceptoDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class CreateMiscConceptDiscountOptionCommandValidator : AbstractValidator<CreateMiscConceptDiscountOptionCommand>
{
    public CreateMiscConceptDiscountOptionCommandValidator()
    {
        RuleFor(x => x.MiscConceptPublicId).NotEmpty();
        RuleFor(x => x).Custom((x, ctx) =>
        {
            if (DescuentosDeConceptos.Problema(x.Code, x.Name, x.Fraction, x.Amount, x.ValidFrom, x.ValidTo) is { } problema) ctx.AddFailure(nameof(x.Code), problema);
        });
    }
}

public sealed class CreateMiscConceptDiscountOptionCommandHandler(IApplicationDbContext db, IContabilidadParaRecaudo? contabilidad = null,
    IDateTimeService? reloj = null) : IRequestHandler<CreateMiscConceptDiscountOptionCommand, Result<DescuentosDelConceptoDto>>
{
    public async Task<Result<DescuentosDelConceptoDto>> Handle(CreateMiscConceptDiscountOptionCommand request, CancellationToken ct)
    {
        var concepto = await DescuentosDelConcepto.ConceptoAsync(db, request.MiscConceptPublicId, ct);
        if (concepto.IsFailure) return Result.Failure<DescuentosDelConceptoDto>(concepto.Error);
        var codigo = request.Code.Trim().ToUpperInvariant();
        var mismas = await db.MiscConceptDiscountOptions.Where(o => o.MiscConceptId == concepto.Value.Id && o.Code == codigo).ToListAsync(ct);
        if (mismas.FirstOrDefault(o => o.ValidFrom >= request.ValidFrom) is { } posterior)
            return Result.Failure<DescuentosDelConceptoDto>(new Error(CodigosDeDescuentosDeConceptos.Traslape,
                $"La opción {codigo} ya tiene una tarifa desde el {posterior.ValidFrom:dd/MM/yyyy}: la nueva tiene que empezar después."));
        // La tarifa anterior del mismo código que sigue abierta en la fecha nueva se cierra la víspera.
        foreach (var anterior in mismas.Where(o => o.ValidTo is null || o.ValidTo >= request.ValidFrom))
            anterior.ValidTo = request.ValidFrom.AddDays(-1);
        db.MiscConceptDiscountOptions.Add(new MiscConceptDiscountOption
        {
            MiscConceptId = concepto.Value.Id, Code = codigo, Name = request.Name.Trim(),
            Fraction = request.Amount is > 0m ? 0m : request.Fraction, Amount = request.Amount is > 0m ? request.Amount : null,
            OnlyAssociates = request.OnlyAssociates, ValidFrom = request.ValidFrom, ValidTo = request.ValidTo, Status = ReceiptsCatalogStatus.Active,
        });
        await db.SaveChangesAsync(ct);
        return Result.Success(await DescuentosDelConcepto.DtoAsync(db, contabilidad, reloj, concepto.Value, ct));
    }
}

/// <summary>
/// <c>PUT /api/receipts/misc-concepts/discount-options/{id}</c> (<c>Receipts.Setup.Manage</c>): el nombre, «sólo asociados», el fin de la vigencia y el estado.
/// La tarifa (porcentaje o valor) no se edita: se crea una nueva desde una fecha, así lo cobrado conserva la suya. (nuevo)
/// </summary>
public sealed record UpdateMiscConceptDiscountOptionCommand(Guid OptionPublicId, string Name, bool OnlyAssociates, DateOnly? ValidTo,
    ReceiptsCatalogStatus Status) : IRequest<Result<DescuentosDelConceptoDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class UpdateMiscConceptDiscountOptionCommandValidator : AbstractValidator<UpdateMiscConceptDiscountOptionCommand>
{
    public UpdateMiscConceptDiscountOptionCommandValidator()
    {
        RuleFor(x => x.OptionPublicId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Status).IsInEnum();
    }
}

public sealed class UpdateMiscConceptDiscountOptionCommandHandler(IApplicationDbContext db, IContabilidadParaRecaudo? contabilidad = null,
    IDateTimeService? reloj = null) : IRequestHandler<UpdateMiscConceptDiscountOptionCommand, Result<DescuentosDelConceptoDto>>
{
    public async Task<Result<DescuentosDelConceptoDto>> Handle(UpdateMiscConceptDiscountOptionCommand request, CancellationToken ct)
    {
        var opcion = await db.MiscConceptDiscountOptions.FirstOrDefaultAsync(o => o.PublicId == request.OptionPublicId, ct);
        if (opcion is null) return Result.Failure<DescuentosDelConceptoDto>(new Error(CodigosDeDescuentosDeConceptos.NoExiste, "No existe esa opción de descuento."));
        if (request.ValidTo is { } hasta && hasta < opcion.ValidFrom)
            return Result.Failure<DescuentosDelConceptoDto>(new Error(CodigosDeDescuentosDeConceptos.Traslape, "La vigencia termina antes de empezar."));
        var siguiente = await db.MiscConceptDiscountOptions.AsNoTracking()
            .Where(o => o.MiscConceptId == opcion.MiscConceptId && o.Code == opcion.Code && o.ValidFrom > opcion.ValidFrom)
            .OrderBy(o => o.ValidFrom).FirstOrDefaultAsync(ct);
        if (siguiente is not null && (request.ValidTo is null || request.ValidTo >= siguiente.ValidFrom))
            return Result.Failure<DescuentosDelConceptoDto>(new Error(CodigosDeDescuentosDeConceptos.Traslape,
                $"La tarifa siguiente de {opcion.Code} empieza el {siguiente.ValidFrom:dd/MM/yyyy}: ésta tiene que terminar antes."));
        opcion.Name = request.Name.Trim();
        opcion.OnlyAssociates = request.OnlyAssociates;
        opcion.ValidTo = request.ValidTo;
        opcion.Status = request.Status;
        await db.SaveChangesAsync(ct);
        var concepto = await db.MiscConcepts.AsNoTracking().FirstAsync(c => c.Id == opcion.MiscConceptId, ct);
        return Result.Success(await DescuentosDelConcepto.DtoAsync(db, contabilidad, reloj, concepto, ct));
    }
}

/// <summary>
/// <c>PUT /api/receipts/misc-concepts/{id}/discount-account</c> (<c>Receipts.Setup.Manage</c> y <c>Accounting.ReceiptsMatrix.Manage</c>): la cuenta del fondo que
/// asume los descuentos del concepto, como regla propia del rol «Descuento de concepto vario» de la matriz de Recaudo desde hoy. (nuevo)
/// </summary>
public sealed record SetMiscConceptDiscountAccountCommand(Guid MiscConceptPublicId, Guid AccountPublicId) : IRequest<Result<DescuentosDelConceptoDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class SetMiscConceptDiscountAccountCommandValidator : AbstractValidator<SetMiscConceptDiscountAccountCommand>
{
    public SetMiscConceptDiscountAccountCommandValidator()
    {
        RuleFor(x => x.MiscConceptPublicId).NotEmpty();
        RuleFor(x => x.AccountPublicId).NotEmpty();
    }
}

public sealed class SetMiscConceptDiscountAccountCommandHandler(IApplicationDbContext db, IContabilidadParaRecaudo? contabilidad = null,
    IDateTimeService? reloj = null, IngenIA365ERP.Application.Payroll.Services.IPermissionChecker? permisos = null)
    : IRequestHandler<SetMiscConceptDiscountAccountCommand, Result<DescuentosDelConceptoDto>>
{
    public async Task<Result<DescuentosDelConceptoDto>> Handle(SetMiscConceptDiscountAccountCommand request, CancellationToken ct)
    {
        var concepto = await DescuentosDelConcepto.ConceptoAsync(db, request.MiscConceptPublicId, ct);
        if (concepto.IsFailure) return Result.Failure<DescuentosDelConceptoDto>(concepto.Error);
        if (permisos is not null && !await permisos.HasPermissionAsync(ConfiguracionDeConceptos.PermisoDeLaMatriz, ct))
            return Result.Failure<DescuentosDelConceptoDto>(new Error(ConfiguracionDeConceptos.CodigoCuentaSinPermiso,
                "La cuenta del descuento cambia la matriz contable de Recaudo: hace falta el permiso «Accounting.ReceiptsMatrix.Manage»."));
        if (contabilidad is null) return Result.Failure<DescuentosDelConceptoDto>(SinContabilidadParaConceptos.Error);
        var hoy = reloj?.HoyLocal ?? DateOnly.FromDateTime(DateTime.Now);
        var fijada = await contabilidad.FijarCuentaDelDescuentoDeConceptoAsync(concepto.Value.Code, request.AccountPublicId, hoy, ct);
        if (fijada.IsFailure) return Result.Failure<DescuentosDelConceptoDto>(fijada.Error);
        return Result.Success(await DescuentosDelConcepto.DtoAsync(db, contabilidad, reloj, concepto.Value, ct));
    }
}
