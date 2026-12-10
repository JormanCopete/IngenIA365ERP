using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Catalogos;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Entities.Receipts.Configuration;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Setup;

// Feature 015, US1 (T0072; FR-026, FR-027, FR-179; contracts/api.md §2; data-model §1.6, §1.7): los tipos de documento y los conceptos varios de Recaudo.
// La semilla de RecaudoNucleo deja un tipo por clase de R0 y los conceptos del sistema (T0075). (nuevo)

// ---------------------------------------------------------------------------------------------------- tipos de documento --

/// <summary><c>GET /api/receipts/document-types</c>. (nuevo)</summary>
public sealed record ListReceiptDocumentTypesQuery(bool IncludeInactive = false) : IRequest<Result<IReadOnlyList<ReceiptDocumentTypeDto>>>;

public sealed class ListReceiptDocumentTypesQueryHandler(IApplicationDbContext db)
    : IRequestHandler<ListReceiptDocumentTypesQuery, Result<IReadOnlyList<ReceiptDocumentTypeDto>>>
{
    public async Task<Result<IReadOnlyList<ReceiptDocumentTypeDto>>> Handle(ListReceiptDocumentTypesQuery request, CancellationToken ct) =>
        Result.Success<IReadOnlyList<ReceiptDocumentTypeDto>>(await db.ReceiptDocumentTypes.AsNoTracking()
            .Where(t => request.IncludeInactive || t.Status == ReceiptsCatalogStatus.Active)
            .OrderBy(t => t.Kind).ThenBy(t => t.Code)
            .Select(t => new ReceiptDocumentTypeDto(t.PublicId, t.Code, t.Name, t.Kind, t.UsesPointPrefix, t.Status))
            .ToListAsync(ct));
}

/// <summary>
/// <c>POST /api/receipts/document-types</c> (<c>Receipts.Setup.Manage</c>): un tipo de documento; a lo sumo uno activo por clase
/// (<c>Receipts.DocumentType.KindTaken</c>): es el que numera los documentos de esa clase. (nuevo)
/// </summary>
public sealed record CreateReceiptDocumentTypeCommand(string Code, string Name, ReceiptDocumentKind Kind, bool UsesPointPrefix)
    : IRequest<Result<ReceiptDocumentTypeDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class CreateReceiptDocumentTypeCommandValidator : AbstractValidator<CreateReceiptDocumentTypeCommand>
{
    public CreateReceiptDocumentTypeCommandValidator()
    {
        ReglasDeCodigo.Codigo(RuleFor(x => x.Code));
        RuleFor(x => x.Name).NotEmpty().WithMessage("Indique el nombre.").MaximumLength(150);
        RuleFor(x => x.Kind).IsInEnum();
    }
}

public sealed class CreateReceiptDocumentTypeCommandHandler(IApplicationDbContext db) : IRequestHandler<CreateReceiptDocumentTypeCommand, Result<ReceiptDocumentTypeDto>>
{
    public async Task<Result<ReceiptDocumentTypeDto>> Handle(CreateReceiptDocumentTypeCommand request, CancellationToken ct)
    {
        var codigo = CodigoDeCatalogo.Normalizar(request.Code)!;
        if (await db.ReceiptDocumentTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Code == codigo, ct) is { } existente)
            return Result.Failure<ReceiptDocumentTypeDto>(CodigoDeCatalogo.Duplicado("un tipo de documento de Recaudo", codigo, existente.Name, existente.PublicId));
        if (await db.ReceiptDocumentTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Kind == request.Kind && t.Status == ReceiptsCatalogStatus.Active, ct) is { } ocupada)
            return Result.Failure<ReceiptDocumentTypeDto>(ErroresDeRecaudo.TipoDeClaseOcupada(ocupada.Code));
        var tipo = new ReceiptDocumentType { Code = codigo, Name = request.Name.Trim(), Kind = request.Kind, UsesPointPrefix = request.UsesPointPrefix };
        db.ReceiptDocumentTypes.Add(tipo);
        await db.SaveChangesAsync(ct);
        return Result.Success(new ReceiptDocumentTypeDto(tipo.PublicId, tipo.Code, tipo.Name, tipo.Kind, tipo.UsesPointPrefix, tipo.Status));
    }
}

/// <summary><c>PUT /api/receipts/document-types/{id}</c>: nombre, prefijo del punto y estado; el código y la clase no cambian (son la numeración). (nuevo)</summary>
public sealed record UpdateReceiptDocumentTypeCommand(Guid PublicId, string Name, bool UsesPointPrefix, ReceiptsCatalogStatus Status)
    : IRequest<Result<ReceiptDocumentTypeDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class UpdateReceiptDocumentTypeCommandValidator : AbstractValidator<UpdateReceiptDocumentTypeCommand>
{
    public UpdateReceiptDocumentTypeCommandValidator()
    {
        RuleFor(x => x.PublicId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().WithMessage("Indique el nombre.").MaximumLength(150);
        RuleFor(x => x.Status).IsInEnum();
    }
}

public sealed class UpdateReceiptDocumentTypeCommandHandler(IApplicationDbContext db) : IRequestHandler<UpdateReceiptDocumentTypeCommand, Result<ReceiptDocumentTypeDto>>
{
    public async Task<Result<ReceiptDocumentTypeDto>> Handle(UpdateReceiptDocumentTypeCommand request, CancellationToken ct)
    {
        var tipo = await db.ReceiptDocumentTypes.FirstOrDefaultAsync(t => t.PublicId == request.PublicId, ct);
        if (tipo is null) return Result.Failure<ReceiptDocumentTypeDto>(ErroresDeRecaudo.NoEncontrado("El tipo de documento"));
        if (request.Status == ReceiptsCatalogStatus.Active && tipo.Status != ReceiptsCatalogStatus.Active
            && await db.ReceiptDocumentTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Kind == tipo.Kind && t.Status == ReceiptsCatalogStatus.Active && t.Id != tipo.Id, ct) is { } ocupada)
            return Result.Failure<ReceiptDocumentTypeDto>(ErroresDeRecaudo.TipoDeClaseOcupada(ocupada.Code));
        tipo.Name = request.Name.Trim();
        tipo.UsesPointPrefix = request.UsesPointPrefix;
        tipo.Status = request.Status;
        await db.SaveChangesAsync(ct);
        return Result.Success(new ReceiptDocumentTypeDto(tipo.PublicId, tipo.Code, tipo.Name, tipo.Kind, tipo.UsesPointPrefix, tipo.Status));
    }
}

// ------------------------------------------------------------------------------------------------------- conceptos varios --

/// <summary><c>GET /api/receipts/misc-concepts</c>. (nuevo)</summary>
public sealed record ListMiscConceptsQuery(bool IncludeInactive = false, MiscConceptDirection? Direction = null) : IRequest<Result<IReadOnlyList<MiscConceptDto>>>;

/// <remarks>2026-11-16: con el tercero fijo de cada concepto y la cuenta de la matriz de Recaudo a hoy (por <see cref="IContabilidadParaRecaudo"/>).</remarks>
public sealed class ListMiscConceptsQueryHandler(IApplicationDbContext db, IContabilidadParaRecaudo? contabilidad = null, IDateTimeService? reloj = null)
    : IRequestHandler<ListMiscConceptsQuery, Result<IReadOnlyList<MiscConceptDto>>>
{
    public async Task<Result<IReadOnlyList<MiscConceptDto>>> Handle(ListMiscConceptsQuery request, CancellationToken ct)
    {
        var conceptos = await db.MiscConcepts.AsNoTracking()
            .Where(c => request.IncludeInactive || c.Status == ReceiptsCatalogStatus.Active)
            .Where(c => request.Direction == null || c.Direction == request.Direction)
            .OrderBy(c => c.Code).ToListAsync(ct);
        return Result.Success(await ConceptosDeRecaudo.DtosAsync(db, contabilidad, reloj, conceptos, ct));
    }
}

/// <summary>2026-11-23: los códigos de error de la configuración de conceptos varios. (nuevo)</summary>
public static class CodigosDeConceptosVarios
{
    /// <summary>Las marcas «recaudo para terceros» y «anticipo» no cumplen sus reglas.</summary>
    public const string MarcasIncompatibles = "Receipts.MiscConcept.FlagsInvalid";
}

internal static class ConceptosDeRecaudo
{
    public static MiscConceptDto Dto(MiscConcept c, TerceroDeConcepto? fijo = null, CuentaDeConceptoVarioDto? cuenta = null,
        (Guid PublicId, string Code)? medio = null, IReadOnlyList<TerceroPermitidoDto>? permitidos = null, CuentaDeConceptoVarioDto? cuentaDelIva = null) =>
        new(c.PublicId, c.Code, c.Name,
        c.Direction, c.RequiresThirdParty, c.RequiresCrossDocument, c.RequiresInvoice, c.RequiresApproval, c.MaxAmount, c.IsSystem, c.Status, c.ThirdPartyMode,
        fijo?.PublicId, fijo?.Nombre, c.SuggestedAmount, cuenta?.AccountCode, cuenta?.AccountName, c.CollectedForThirdParty, c.IsAdvance, medio?.PublicId, medio?.Code,
        c.AdvanceCreditLineCode, c.CrossDocumentMode, cuenta?.AccountPublicId is { } a && a != Guid.Empty ? a : null, cuenta?.Specific ?? false,
        cuenta?.RequiresThirdParty ?? false, cuenta?.RequiresCrossDocument ?? false, cuenta?.RequiresCostCenter ?? false, permitidos ?? [], c.VatRate,
        c.SettledInAccounting, cuentaDelIva?.AccountCode, cuentaDelIva?.AccountName,
        cuentaDelIva?.AccountPublicId is { } iva && iva != Guid.Empty ? iva : null);

    /// <summary>
    /// 2026-11-23 (cruce automático): la línea de Cartera que cubre el anticipo, en mayúsculas y sin espacios; nula si el concepto no es anticipo o no la dice
    /// (entonces se cruza a mano en la caja).
    /// </summary>
    public static string? LineaQueCubre(bool anticipo, string? linea) =>
        anticipo && !string.IsNullOrWhiteSpace(linea) ? linea.Trim().ToUpperInvariant() : null;

    /// <summary>
    /// 2026-11-16: los conceptos con su tercero fijo y la cuenta a la que van según la matriz de Recaudo a hoy (informativa: la pregunta a Contabilidad por su puerto;
    /// sin él, nula).
    /// </summary>
    public static async Task<IReadOnlyList<MiscConceptDto>> DtosAsync(IApplicationDbContext db, IContabilidadParaRecaudo? contabilidad, IDateTimeService? reloj,
        IReadOnlyList<MiscConcept> conceptos, CancellationToken ct)
    {
        var fijos = await TercerosDeConceptos.FijosAsync(db, conceptos, ct);
        IReadOnlyDictionary<string, CuentaDeConceptoVarioDto> cuentas = contabilidad is null || conceptos.Count == 0
            ? new Dictionary<string, CuentaDeConceptoVarioDto>()
            : await contabilidad.CuentasDeConceptosVariosAsync(conceptos.Select(c => c.Code).ToList(),
                reloj?.HoyLocal ?? DateOnly.FromDateTime(DateTime.Now), ct);
        var ids = conceptos.Where(c => c.AdvanceMeansId is not null).Select(c => c.AdvanceMeansId!.Value).Distinct().ToList();
        var medios = ids.Count == 0
            ? new Dictionary<int, (Guid, string)>()
            : await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(m => ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => (m.PublicId, m.Code), ct);
        var permitidos = await TercerosDeConceptos.PermitidosAsync(db, conceptos.Select(c => c.Id).ToList(), ct);
        // 2026-12-10: la cuenta del IVA sólo de los conceptos de egreso con tarifa (pocos).
        var cuentasDelIva = new Dictionary<string, CuentaDeConceptoVarioDto>(StringComparer.OrdinalIgnoreCase);
        if (contabilidad is not null)
            foreach (var conIva in conceptos.Where(c => c.Direction == MiscConceptDirection.Expense && c.VatRate is > 0m))
                if (await contabilidad.CuentaDelIvaDeEgresoVarioAsync(conIva.Code, reloj?.HoyLocal ?? DateOnly.FromDateTime(DateTime.Now), ct) is { } ci)
                    cuentasDelIva[conIva.Code] = ci;
        return conceptos.Select(c => Dto(c, fijos.GetValueOrDefault(c.Id), cuentas.GetValueOrDefault(c.Code),
            c.AdvanceMeansId is { } m && medios.TryGetValue(m, out var medio) ? medio : null, permitidos.GetValueOrDefault(c.Id),
            cuentasDelIva.GetValueOrDefault(c.Code))).ToList();
    }

    public static async Task<MiscConceptDto> DtoAsync(IApplicationDbContext db, IContabilidadParaRecaudo? contabilidad, IDateTimeService? reloj, MiscConcept c,
        CancellationToken ct) => (await DtosAsync(db, contabilidad, reloj, [c], ct))[0];

    /// <summary>
    /// 2026-11-16: el tercero fijo pedido, por su <c>PublicId</c>: obligatorio con «tercero fijo» y descartado en los demás modos (un concepto que deja de tener
    /// tercero fijo lo suelta). Nulo sin tercero fijo; el error si la persona no existe.
    /// </summary>
    public const string CodigoMarcasIncompatibles = CodigosDeConceptosVarios.MarcasIncompatibles;

    /// <summary>
    /// 2026-11-23 (pedido del dueño): las marcas «recaudo para terceros» y «anticipo». El recaudo para terceros es de ingreso, con tercero fijo (a quien se le
    /// paga) y documento cruce. El anticipo es de ingreso, a nombre de quien paga, sin factura, y lleva el medio de pago (clase «otro») con que la caja lo cruza;
    /// ese medio no es de otro anticipo. Las dos no van juntas. Devuelve el Id del medio (nulo si no es anticipo).
    /// </summary>
    public static async Task<Result<int?>> MarcasAsync(IApplicationDbContext db, Guid? concepto, MiscConceptDirection sentido, MiscConceptThirdPartyMode modo,
        bool exigeFactura, bool paraTerceros, bool anticipo, Guid? medio, CancellationToken ct, int tercerosPermitidos = 0)
    {
        static Result<int?> No(string m) => Result.Failure<int?>(new Error(CodigoMarcasIncompatibles, m));
        if (paraTerceros && anticipo) return No("Un concepto no puede ser a la vez recaudo para terceros y anticipo.");
        if ((paraTerceros || anticipo) && sentido != MiscConceptDirection.Income) return No("El recaudo para terceros y el anticipo son conceptos de ingreso.");
        // 2026-12-01 (pedido del dueño, el SOAT con varias aseguradoras): también con el tercero que elige el cajero, siempre que sea de una lista cerrada.
        if (paraTerceros && !(modo == MiscConceptThirdPartyMode.FixedThirdParty || (modo == MiscConceptThirdPartyMode.ChosenByCashier && tercerosPermitidos > 0)))
            return No("El recaudo para terceros va a nombre de a quien se le paga: un tercero fijo, o el que elija el cajero de la lista de terceros permitidos.");
        if (!anticipo) return Result.Success<int?>(null);
        if (modo != MiscConceptThirdPartyMode.Payer) return No("El anticipo queda a nombre de quien paga: el tercero del concepto es «quien paga».");
        if (exigeFactura) return No("Un anticipo no exige factura: el cargo todavía no existe.");
        if (medio is not { } m) return No("Elija el medio de pago con que la caja cruza el anticipo (clase «otro», sin arqueo).");
        var deMedio = await db.PaymentMeans.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == m, ct);
        if (deMedio is null) return No("El medio de pago del anticipo no existe.");
        if (deMedio.Class != IngenIA365ERP.Domain.Enums.Core.PaymentMeansClass.Other)
            return No($"El medio {deMedio.Code} no sirve para cruzar anticipos: tiene que ser de la clase «otro».");
        if (await db.MiscConcepts.AsNoTracking().AnyAsync(c => c.AdvanceMeansId == deMedio.Id && c.PublicId != concepto, ct))
            return No($"El medio {deMedio.Code} ya cruza el anticipo de otro concepto: cada anticipo lleva su propio medio.");
        return Result.Success<int?>(deMedio.Id);
    }

    public static async Task<Result<int?>> TerceroFijoAsync(IApplicationDbContext db, MiscConceptThirdPartyMode modo, Guid? publico, CancellationToken ct)
    {
        if (modo != MiscConceptThirdPartyMode.FixedThirdParty) return Result.Success<int?>(null);
        var id = publico is { } p ? await db.People.AsNoTracking().Where(x => x.PublicId == p).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct) : null;
        return id is null ? Result.Failure<int?>(ErroresDeRecaudo.PersonaNoEncontrada()) : Result.Success(id);
    }
}

/// <summary>
/// 2026-12-01 (pedido del dueño: SOAT, SOLIDARIA y los varios «dinámicos, seguros y flexibles»): lo común de crear y editar un concepto vario sobre su documento
/// cruce, sus terceros permitidos y su cuenta. La cuenta no se guarda en Recaudo: se fija como la regla propia del concepto en la matriz de Recaudo por el puerto de
/// Contabilidad, y sólo con el permiso de la matriz (<c>Accounting.ReceiptsMatrix.Manage</c>). Lo que la cuenta exige se respeta al guardar. (nuevo)
/// </summary>
internal static class ConfiguracionDeConceptos
{
    public const string PermisoDeLaMatriz = "Accounting.ReceiptsMatrix.Manage";
    public const string CodigoCuentaSinPermiso = "Receipts.MiscConcept.AccountForbidden";
    public const string CodigoExigenciasDeLaCuenta = "Receipts.MiscConcept.AccountRequirements";
    public const int MaximoDeTerceros = 50;

    /// <summary>El modo del documento cruce: el pedido o, sin él, el que dicen las marcas de siempre; el recaudo para terceros y la factura nunca quedan sin cruce.</summary>
    public static MiscConceptCrossDocumentMode Modo(MiscConceptCrossDocumentMode? pedido, bool exigeCruce, bool exigeFactura, bool paraTerceros)
    {
        var modo = pedido ?? (paraTerceros ? MiscConceptCrossDocumentMode.ByPeriod : exigeCruce ? MiscConceptCrossDocumentMode.Required : MiscConceptCrossDocumentMode.None);
        if (modo == MiscConceptCrossDocumentMode.None && paraTerceros) return MiscConceptCrossDocumentMode.ByPeriod;
        if (modo == MiscConceptCrossDocumentMode.None && exigeFactura) return MiscConceptCrossDocumentMode.Required;
        return modo;
    }

    /// <summary>
    /// Los terceros permitidos pedidos, resueltos a personas: nula = no se tocan (editar sin la lista); vacía fuera de «el que elija el cajero». A lo sumo uno
    /// propuesto, sin repetidos, hasta <see cref="MaximoDeTerceros"/>.
    /// </summary>
    public static async Task<Result<List<(int PersonId, bool IsDefault)>?>> TercerosAsync(IApplicationDbContext db, MiscConceptThirdPartyMode modo,
        IReadOnlyList<TerceroPermitidoRequest>? pedidos, CancellationToken ct)
    {
        if (pedidos is null) return Result.Success<List<(int, bool)>?>(null);
        if (modo != MiscConceptThirdPartyMode.ChosenByCashier) return Result.Success<List<(int, bool)>?>([]);
        var unicos = pedidos.GroupBy(p => p.PersonPublicId).Select(g => new TerceroPermitidoRequest(g.Key, g.Any(x => x.IsDefault))).ToList();
        if (unicos.Count > MaximoDeTerceros)
            return Result.Failure<List<(int, bool)>?>(new Error(CodigosDeConceptosVarios.MarcasIncompatibles, $"Un concepto admite hasta {MaximoDeTerceros} terceros permitidos."));
        if (unicos.Count(p => p.IsDefault) > 1)
            return Result.Failure<List<(int, bool)>?>(new Error(CodigosDeConceptosVarios.MarcasIncompatibles, "Sólo un tercero permitido puede ser el propuesto."));
        var ids = unicos.Select(p => p.PersonPublicId).ToList();
        var personas = await db.People.AsNoTracking().Where(p => ids.Contains(p.PublicId)).ToDictionaryAsync(p => p.PublicId, p => p.Id, ct);
        if (personas.Count != ids.Count) return Result.Failure<List<(int, bool)>?>(ErroresDeRecaudo.PersonaNoEncontrada());
        return Result.Success<List<(int, bool)>?>(unicos.Select(p => (personas[p.PersonPublicId], p.IsDefault)).ToList());
    }

    /// <summary>Deja la lista de terceros permitidos del concepto como la pedida (sin guardar): da de baja los que salen, agrega los nuevos y marca el propuesto.</summary>
    public static async Task ReemplazarTercerosAsync(IApplicationDbContext db, MiscConcept concepto, List<(int PersonId, bool IsDefault)> lista, CancellationToken ct)
    {
        var actuales = concepto.Id == 0 ? [] : await db.MiscConceptThirdParties.Where(t => t.MiscConceptId == concepto.Id).ToListAsync(ct);
        foreach (var sale in actuales.Where(a => lista.All(l => l.PersonId != a.PersonId))) db.MiscConceptThirdParties.Remove(sale);
        foreach (var (persona, propuesto) in lista)
        {
            if (actuales.FirstOrDefault(a => a.PersonId == persona) is { } existente) existente.IsDefault = propuesto;
            else db.MiscConceptThirdParties.Add(new MiscConceptThirdParty { MiscConceptId = concepto.Id, PersonId = persona, IsDefault = propuesto });
        }
    }

    /// <summary>
    /// La cuenta con que quedará el concepto y si cambia: la pedida (con el permiso de la matriz y si sirve para Recaudo) o, sin pedir una distinta, la que la matriz
    /// le da hoy. Nula si no tiene ninguna.
    /// </summary>
    public static async Task<Result<(CuentaDeConceptoVarioDto? Cuenta, bool Cambia)>> CuentaAsync(IContabilidadParaRecaudo? contabilidad,
        IngenIA365ERP.Application.Payroll.Services.IPermissionChecker? permisos, string codigo, Guid? pedida, DateOnly hoy, CancellationToken ct)
    {
        var actual = contabilidad is null ? null
            : (await contabilidad.CuentasDeConceptosVariosAsync([codigo], hoy, ct)).GetValueOrDefault(codigo);
        if (pedida is not { } cuenta || (actual is { Specific: true } && actual.AccountPublicId == cuenta))
            return Result.Success<(CuentaDeConceptoVarioDto?, bool)>((actual, false));
        if (permisos is not null && !await permisos.HasPermissionAsync(PermisoDeLaMatriz, ct))
            return Result.Failure<(CuentaDeConceptoVarioDto?, bool)>(new Error(CodigoCuentaSinPermiso,
                "Cambiar la cuenta del concepto cambia la matriz contable de Recaudo: hace falta el permiso «Accounting.ReceiptsMatrix.Manage». Guarde sin cambiar la cuenta o pídale a Contabilidad que la fije."));
        if (contabilidad is null) return Result.Failure<(CuentaDeConceptoVarioDto?, bool)>(SinContabilidadParaConceptos.Error);
        var elegida = await contabilidad.CuentaParaConceptoAsync(codigo, cuenta, ct);
        return elegida.IsFailure
            ? Result.Failure<(CuentaDeConceptoVarioDto?, bool)>(elegida.Error)
            : Result.Success<(CuentaDeConceptoVarioDto?, bool)>((elegida.Value, true));
    }

    /// <summary>2026-12-10: la tarifa de IVA que se guarda: sólo en conceptos de egreso y mayor que cero; si no, nula.</summary>
    public static decimal? Tarifa(MiscConceptDirection sentido, decimal? tarifa) =>
        sentido == MiscConceptDirection.Expense && tarifa is > 0m ? tarifa : null;

    /// <summary>
    /// 2026-12-10 (pedido del dueño, egresos de caja simples): el IVA y «se legaliza en Contabilidad» son de los conceptos de egreso. Legalizar pide una cuenta
    /// en tránsito que exija tercero y documento cruce (así lo legalizado se reconoce por esos dos datos) y no admite IVA (el IVA va en la legalización). Nulo si cumple.
    /// </summary>
    public static Error? DelEgreso(MiscConceptDirection sentido, decimal? tarifa, bool legaliza, CuentaDeConceptoVarioDto? cuenta)
    {
        if (sentido != MiscConceptDirection.Expense) return null;
        if (!legaliza) return null;
        if (tarifa is > 0m)
            return new Error(CodigoExigenciasDeLaCuenta, "Un egreso que se legaliza en Contabilidad no separa IVA: el IVA va en el comprobante que lo legaliza.");
        if (cuenta is not null && (!cuenta.RequiresThirdParty || !cuenta.RequiresCrossDocument))
            return new Error(CodigoExigenciasDeLaCuenta,
                $"Para legalizar en Contabilidad, la cuenta {cuenta.AccountCode} tiene que exigir tercero y documento cruce (así se reconoce lo legalizado de cada egreso).");
        return null;
    }

    /// <summary>
    /// 2026-12-10: si hay que fijar la cuenta del IVA del concepto (una pedida, con tarifa). Con el permiso de la matriz y si sirve para Recaudo, como la del concepto.
    /// </summary>
    public static async Task<Result<bool>> CuentaDelIvaAsync(IContabilidadParaRecaudo? contabilidad,
        IngenIA365ERP.Application.Payroll.Services.IPermissionChecker? permisos, string codigo, decimal? tarifa, Guid? pedida, DateOnly hoy, CancellationToken ct)
    {
        if (tarifa is not > 0m || pedida is not { } cuenta) return Result.Success(false);
        var actual = contabilidad is null ? null : await contabilidad.CuentaDelIvaDeEgresoVarioAsync(codigo, hoy, ct);
        if (actual is { Specific: true } && actual.AccountPublicId == cuenta) return Result.Success(false);
        if (permisos is not null && !await permisos.HasPermissionAsync(PermisoDeLaMatriz, ct))
            return Result.Failure<bool>(new Error(CodigoCuentaSinPermiso,
                "Cambiar la cuenta del IVA del concepto cambia la matriz contable de Recaudo: hace falta el permiso «Accounting.ReceiptsMatrix.Manage»."));
        if (contabilidad is null) return Result.Failure<bool>(SinContabilidadParaConceptos.Error);
        var elegida = await contabilidad.CuentaParaConceptoAsync(codigo, cuenta, ct);
        return elegida.IsFailure ? Result.Failure<bool>(elegida.Error) : Result.Success(true);
    }

    /// <summary>Lo que la cuenta exige y el concepto no cumple: documento cruce sin modo, o centro de costo sin centro en la regla. Nulo si cumple.</summary>
    public static Error? Exigencias(CuentaDeConceptoVarioDto? cuenta, bool cambia, MiscConceptCrossDocumentMode modo)
    {
        if (cuenta is null) return null;
        if (cuenta.RequiresCrossDocument && modo == MiscConceptCrossDocumentMode.None)
            return new Error(CodigoExigenciasDeLaCuenta,
                $"La cuenta {cuenta.AccountCode} exige documento cruce: en el concepto elija «obligatorio» o «por período» para que la caja lo pida.");
        if (cuenta.RequiresCostCenter && (cambia || !cuenta.RuleHasCostCenter))
            return new Error(CodigoExigenciasDeLaCuenta,
                $"La cuenta {cuenta.AccountCode} exige centro de costo: fije la regla del concepto con su centro de costo en Contabilidad › Recaudo › Matriz.");
        return null;
    }
}

/// <summary>2026-11-16: las reglas comunes de crear y editar un concepto vario sobre su tercero y su valor sugerido. (nuevo)</summary>
internal static class ReglasDelTerceroDeConcepto
{
    public static void Aplicar<T>(AbstractValidator<T> v, System.Linq.Expressions.Expression<Func<T, MiscConceptThirdPartyMode>> modo,
        System.Linq.Expressions.Expression<Func<T, Guid?>> tercero, System.Linq.Expressions.Expression<Func<T, decimal?>> sugerido, Func<T, decimal?> maximo)
    {
        var elModo = modo.Compile();
        v.RuleFor(modo).IsInEnum().WithMessage("Diga cómo se elige el tercero del concepto.");
        v.RuleFor(tercero).NotEmpty().When(x => elModo(x) == MiscConceptThirdPartyMode.FixedThirdParty).WithMessage("Indique el tercero fijo del concepto.");
        v.RuleFor(sugerido).GreaterThanOrEqualTo(0m).WithMessage("El valor sugerido no puede ser negativo.");
        v.RuleFor(sugerido).Must((x, s) => s is null || maximo(x) is not { } m || s <= m)
            .WithMessage("El valor sugerido no puede pasar del valor máximo del concepto.");
    }
}

/// <summary>
/// <c>POST /api/receipts/misc-concepts</c> (<c>Receipts.Setup.Manage</c>): un concepto de ingreso o egreso no ligado a un producto. Uno gravado se marca
/// «exige factura» y no se cobra sin la factura de Comercial como documento cruce (FR-179, US1-5). (nuevo)
/// </summary>
/// <remarks>
/// 2026-11-16 (decisión del dueño): cómo se elige el tercero (<see cref="ThirdPartyMode"/>: quien paga, el tercero fijo <see cref="DefaultThirdPartyPublicId"/>
/// —obligatorio en ese modo; la persona tiene que existir— o el que elige el cajero) y el valor que la caja propone (<see cref="SuggestedAmount"/>, de cero al máximo).
/// </remarks>
public sealed record CreateMiscConceptCommand(
    string Code, string Name, MiscConceptDirection Direction, bool RequiresThirdParty, bool RequiresCrossDocument, bool RequiresInvoice,
    bool RequiresApproval, decimal? MaxAmount, MiscConceptThirdPartyMode ThirdPartyMode = MiscConceptThirdPartyMode.Payer, Guid? DefaultThirdPartyPublicId = null,
    decimal? SuggestedAmount = null, bool CollectedForThirdParty = false, bool IsAdvance = false, Guid? AdvanceMeansPublicId = null,
    string? AdvanceCreditLineCode = null, MiscConceptCrossDocumentMode? CrossDocumentMode = null, Guid? AccountPublicId = null,
    IReadOnlyList<TerceroPermitidoRequest>? AllowedThirdParties = null, decimal? VatRate = null, Guid? VatAccountPublicId = null,
    bool SettledInAccounting = false)
    : IRequest<Result<MiscConceptDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class CreateMiscConceptCommandValidator : AbstractValidator<CreateMiscConceptCommand>
{
    public CreateMiscConceptCommandValidator()
    {
        ReglasDeCodigo.Codigo(RuleFor(x => x.Code));
        RuleFor(x => x.Name).NotEmpty().WithMessage("Indique el nombre.").MaximumLength(150);
        RuleFor(x => x.Direction).IsInEnum();
        RuleFor(x => x.MaxAmount).GreaterThan(0).When(x => x.MaxAmount is not null);
        ReglasDelTerceroDeConcepto.Aplicar(this, x => x.ThirdPartyMode, x => x.DefaultThirdPartyPublicId, x => x.SuggestedAmount, x => x.MaxAmount);
        RuleFor(x => x.VatRate).InclusiveBetween(0m, 1m).When(x => x.VatRate is not null)
            .WithMessage("La tarifa de IVA va como fracción entre 0 y 1 (0,19 es el 19 %).");
        RuleFor(x => x.AdvanceCreditLineCode).MaximumLength(20).Matches("^[A-Za-z0-9_-]*$")
            .WithMessage("El código de la línea de Cartera va sin espacios (letras, números, guion).");
    }
}

public sealed class CreateMiscConceptCommandHandler(IApplicationDbContext db, IContabilidadParaRecaudo? contabilidad = null, IDateTimeService? reloj = null,
    IngenIA365ERP.Application.Payroll.Services.IPermissionChecker? permisos = null)
    : IRequestHandler<CreateMiscConceptCommand, Result<MiscConceptDto>>
{
    public async Task<Result<MiscConceptDto>> Handle(CreateMiscConceptCommand request, CancellationToken ct)
    {
        var codigo = CodigoDeCatalogo.Normalizar(request.Code)!;
        if (await db.MiscConcepts.AsNoTracking().FirstOrDefaultAsync(c => c.Code == codigo, ct) is { } existente)
            return Result.Failure<MiscConceptDto>(CodigoDeCatalogo.Duplicado("un concepto vario", codigo, existente.Name, existente.PublicId));
        var tercero = await ConceptosDeRecaudo.TerceroFijoAsync(db, request.ThirdPartyMode, request.DefaultThirdPartyPublicId, ct);
        if (tercero.IsFailure) return Result.Failure<MiscConceptDto>(tercero.Error);
        // 2026-12-01 (pedido del dueño): terceros permitidos, documento cruce y cuenta.
        var permitidos = await ConfiguracionDeConceptos.TercerosAsync(db, request.ThirdPartyMode, request.AllowedThirdParties ?? [], ct);
        if (permitidos.IsFailure) return Result.Failure<MiscConceptDto>(permitidos.Error);
        var marcas = await ConceptosDeRecaudo.MarcasAsync(db, null, request.Direction, request.ThirdPartyMode, request.RequiresInvoice, request.CollectedForThirdParty,
            request.IsAdvance, request.AdvanceMeansPublicId, ct, permitidos.Value!.Count);
        if (marcas.IsFailure) return Result.Failure<MiscConceptDto>(marcas.Error);
        var modo = ConfiguracionDeConceptos.Modo(request.CrossDocumentMode, request.RequiresCrossDocument, request.RequiresInvoice, request.CollectedForThirdParty);
        // 2026-12-10: el egreso que se legaliza lleva cruce; sin modo, el del recibo (el número del egreso), que es lo que Contabilidad cruza.
        if (request.Direction == MiscConceptDirection.Expense && request.SettledInAccounting && modo == MiscConceptCrossDocumentMode.None)
            modo = MiscConceptCrossDocumentMode.ByReceipt;
        var hoy = reloj?.HoyLocal ?? DateOnly.FromDateTime(DateTime.Now);
        var cuenta = await ConfiguracionDeConceptos.CuentaAsync(contabilidad, permisos, codigo, request.AccountPublicId, hoy, ct);
        if (cuenta.IsFailure) return Result.Failure<MiscConceptDto>(cuenta.Error);
        if (ConfiguracionDeConceptos.Exigencias(cuenta.Value.Cuenta, cuenta.Value.Cambia, modo) is { } exigencia) return Result.Failure<MiscConceptDto>(exigencia);
        if (ConfiguracionDeConceptos.DelEgreso(request.Direction, request.VatRate, request.SettledInAccounting, cuenta.Value.Cuenta) is { } delEgreso)
            return Result.Failure<MiscConceptDto>(delEgreso);
        var cuentaDelIva = await ConfiguracionDeConceptos.CuentaDelIvaAsync(contabilidad, permisos, codigo, request.VatRate, request.VatAccountPublicId, hoy, ct);
        if (cuentaDelIva.IsFailure) return Result.Failure<MiscConceptDto>(cuentaDelIva.Error);
        var concepto = new MiscConcept
        {
            Code = codigo,
            Name = request.Name.Trim(),
            Direction = request.Direction,
            RequiresThirdParty = request.RequiresThirdParty || request.RequiresInvoice,
            RequiresCrossDocument = request.RequiresCrossDocument || request.RequiresInvoice,
            RequiresInvoice = request.RequiresInvoice,
            RequiresApproval = request.RequiresApproval,
            MaxAmount = request.MaxAmount,
            ThirdPartyMode = request.ThirdPartyMode,
            DefaultThirdPartyPersonId = tercero.Value,
            SuggestedAmount = request.SuggestedAmount,
            // 2026-11-23: el recaudo para terceros exige documento cruce (el período que se liquida).
            CollectedForThirdParty = request.CollectedForThirdParty,
            IsAdvance = request.IsAdvance,
            AdvanceMeansId = marcas.Value,
            AdvanceCreditLineCode = ConceptosDeRecaudo.LineaQueCubre(request.IsAdvance, request.AdvanceCreditLineCode),
            VatRate = ConfiguracionDeConceptos.Tarifa(request.Direction, request.VatRate),
            SettledInAccounting = request.Direction == MiscConceptDirection.Expense && request.SettledInAccounting,
        };
        concepto.CrossDocumentMode = modo;
        concepto.RequiresCrossDocument = modo != MiscConceptCrossDocumentMode.None;
        db.MiscConcepts.Add(concepto);
        await db.SaveChangesAsync(ct);
        if (permitidos.Value.Count > 0)
        {
            await ConfiguracionDeConceptos.ReemplazarTercerosAsync(db, concepto, permitidos.Value, ct);
            await db.SaveChangesAsync(ct);
        }
        if (cuenta.Value.Cambia)
        {
            var fijada = await contabilidad!.FijarCuentaDeConceptoVarioAsync(codigo, request.AccountPublicId!.Value, hoy, ct);
            if (fijada.IsFailure)
                return Result.Failure<MiscConceptDto>(new Error(fijada.Error.Code, $"El concepto {codigo} quedó creado, pero sin su cuenta: {fijada.Error.Message}"));
        }
        if (cuentaDelIva.Value)
        {
            var fijada = await contabilidad!.FijarCuentaDelIvaDeEgresoVarioAsync(codigo, request.VatAccountPublicId!.Value, hoy, ct);
            if (fijada.IsFailure)
                return Result.Failure<MiscConceptDto>(new Error(fijada.Error.Code, $"El concepto {codigo} quedó creado, pero sin la cuenta del IVA: {fijada.Error.Message}"));
        }
        return Result.Success(await ConceptosDeRecaudo.DtoAsync(db, contabilidad, reloj, concepto, ct));
    }
}

/// <summary><c>PUT /api/receipts/misc-concepts/{id}</c>: todo menos el código y el sentido; un concepto del sistema conserva su forma. (nuevo)</summary>
/// <remarks>2026-11-16: también cómo se elige el tercero, el tercero fijo y el valor sugerido, con las reglas de <see cref="CreateMiscConceptCommand"/>.</remarks>
public sealed record UpdateMiscConceptCommand(
    Guid PublicId, string Name, bool RequiresThirdParty, bool RequiresCrossDocument, bool RequiresInvoice, bool RequiresApproval, decimal? MaxAmount,
    MiscConceptThirdPartyMode ThirdPartyMode = MiscConceptThirdPartyMode.Payer, Guid? DefaultThirdPartyPublicId = null, decimal? SuggestedAmount = null,
    bool CollectedForThirdParty = false, bool IsAdvance = false, Guid? AdvanceMeansPublicId = null, string? AdvanceCreditLineCode = null,
    MiscConceptCrossDocumentMode? CrossDocumentMode = null, Guid? AccountPublicId = null, IReadOnlyList<TerceroPermitidoRequest>? AllowedThirdParties = null,
    decimal? VatRate = null, Guid? VatAccountPublicId = null, bool SettledInAccounting = false)
    : IRequest<Result<MiscConceptDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class UpdateMiscConceptCommandValidator : AbstractValidator<UpdateMiscConceptCommand>
{
    public UpdateMiscConceptCommandValidator()
    {
        RuleFor(x => x.PublicId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().WithMessage("Indique el nombre.").MaximumLength(150);
        RuleFor(x => x.MaxAmount).GreaterThan(0).When(x => x.MaxAmount is not null);
        ReglasDelTerceroDeConcepto.Aplicar(this, x => x.ThirdPartyMode, x => x.DefaultThirdPartyPublicId, x => x.SuggestedAmount, x => x.MaxAmount);
        RuleFor(x => x.VatRate).InclusiveBetween(0m, 1m).When(x => x.VatRate is not null)
            .WithMessage("La tarifa de IVA va como fracción entre 0 y 1 (0,19 es el 19 %).");
        RuleFor(x => x.AdvanceCreditLineCode).MaximumLength(20).Matches("^[A-Za-z0-9_-]*$")
            .WithMessage("El código de la línea de Cartera va sin espacios (letras, números, guion).");
    }
}

public sealed class UpdateMiscConceptCommandHandler(IApplicationDbContext db, IContabilidadParaRecaudo? contabilidad = null, IDateTimeService? reloj = null,
    IngenIA365ERP.Application.Payroll.Services.IPermissionChecker? permisos = null)
    : IRequestHandler<UpdateMiscConceptCommand, Result<MiscConceptDto>>
{
    public async Task<Result<MiscConceptDto>> Handle(UpdateMiscConceptCommand request, CancellationToken ct)
    {
        var concepto = await db.MiscConcepts.FirstOrDefaultAsync(c => c.PublicId == request.PublicId, ct);
        if (concepto is null) return Result.Failure<MiscConceptDto>(ErroresDeRecaudo.NoEncontrado("El concepto"));
        var tercero = await ConceptosDeRecaudo.TerceroFijoAsync(db, request.ThirdPartyMode, request.DefaultThirdPartyPublicId, ct);
        if (tercero.IsFailure) return Result.Failure<MiscConceptDto>(tercero.Error);
        // 2026-12-01 (pedido del dueño): terceros permitidos (nula = se conservan), documento cruce y cuenta.
        var permitidos = await ConfiguracionDeConceptos.TercerosAsync(db, request.ThirdPartyMode, request.AllowedThirdParties, ct);
        if (permitidos.IsFailure) return Result.Failure<MiscConceptDto>(permitidos.Error);
        var cuantos = permitidos.Value?.Count
            ?? (request.ThirdPartyMode == MiscConceptThirdPartyMode.ChosenByCashier
                ? await db.MiscConceptThirdParties.AsNoTracking().CountAsync(t => t.MiscConceptId == concepto.Id, ct) : 0);
        var marcas = await ConceptosDeRecaudo.MarcasAsync(db, concepto.PublicId, concepto.Direction, request.ThirdPartyMode, request.RequiresInvoice,
            request.CollectedForThirdParty, request.IsAdvance, request.AdvanceMeansPublicId, ct, cuantos);
        if (marcas.IsFailure) return Result.Failure<MiscConceptDto>(marcas.Error);
        var modo = ConfiguracionDeConceptos.Modo(request.CrossDocumentMode, request.RequiresCrossDocument, request.RequiresInvoice, request.CollectedForThirdParty);
        if (concepto.Direction == MiscConceptDirection.Expense && request.SettledInAccounting && modo == MiscConceptCrossDocumentMode.None)
            modo = MiscConceptCrossDocumentMode.ByReceipt;
        var hoy = reloj?.HoyLocal ?? DateOnly.FromDateTime(DateTime.Now);
        var cuenta = await ConfiguracionDeConceptos.CuentaAsync(contabilidad, permisos, concepto.Code, request.AccountPublicId, hoy, ct);
        if (cuenta.IsFailure) return Result.Failure<MiscConceptDto>(cuenta.Error);
        if (ConfiguracionDeConceptos.Exigencias(cuenta.Value.Cuenta, cuenta.Value.Cambia, modo) is { } exigencia) return Result.Failure<MiscConceptDto>(exigencia);
        if (ConfiguracionDeConceptos.DelEgreso(concepto.Direction, request.VatRate, request.SettledInAccounting, cuenta.Value.Cuenta) is { } delEgreso)
            return Result.Failure<MiscConceptDto>(delEgreso);
        var cuentaDelIva = await ConfiguracionDeConceptos.CuentaDelIvaAsync(contabilidad, permisos, concepto.Code, request.VatRate, request.VatAccountPublicId, hoy, ct);
        if (cuentaDelIva.IsFailure) return Result.Failure<MiscConceptDto>(cuentaDelIva.Error);
        // 2026-11-23: un concepto que ya recibió anticipos no deja de ser anticipo (sus saldos se cruzan con su medio).
        if (concepto.IsAdvance && !request.IsAdvance && await db.PayerCreditBalances.AsNoTracking().AnyAsync(s => s.MiscConceptId == concepto.Id, ct))
            return Result.Failure<MiscConceptDto>(new Error(ConceptosDeRecaudo.CodigoMarcasIncompatibles,
                "El concepto ya recibió anticipos: no deja de ser anticipo. Créelo de nuevo con otro código si cambia su uso."));
        concepto.CollectedForThirdParty = request.CollectedForThirdParty;
        concepto.IsAdvance = request.IsAdvance;
        concepto.AdvanceMeansId = marcas.Value;
        concepto.AdvanceCreditLineCode = ConceptosDeRecaudo.LineaQueCubre(request.IsAdvance, request.AdvanceCreditLineCode);
        concepto.Name = request.Name.Trim();
        concepto.RequiresThirdParty = request.RequiresThirdParty || request.RequiresInvoice;
        concepto.CrossDocumentMode = modo;
        concepto.RequiresCrossDocument = modo != MiscConceptCrossDocumentMode.None;
        concepto.RequiresInvoice = request.RequiresInvoice;
        concepto.RequiresApproval = request.RequiresApproval;
        concepto.MaxAmount = request.MaxAmount;
        concepto.ThirdPartyMode = request.ThirdPartyMode;
        concepto.DefaultThirdPartyPersonId = tercero.Value;
        concepto.SuggestedAmount = request.SuggestedAmount;
        concepto.VatRate = ConfiguracionDeConceptos.Tarifa(concepto.Direction, request.VatRate);
        concepto.SettledInAccounting = concepto.Direction == MiscConceptDirection.Expense && request.SettledInAccounting;
        if (permitidos.Value is { } lista) await ConfiguracionDeConceptos.ReemplazarTercerosAsync(db, concepto, lista, ct);
        await db.SaveChangesAsync(ct);
        if (cuenta.Value.Cambia)
        {
            var fijada = await contabilidad!.FijarCuentaDeConceptoVarioAsync(concepto.Code, request.AccountPublicId!.Value, hoy, ct);
            if (fijada.IsFailure)
                return Result.Failure<MiscConceptDto>(new Error(fijada.Error.Code, $"El concepto {concepto.Code} quedó guardado, pero la cuenta no cambió: {fijada.Error.Message}"));
        }
        if (cuentaDelIva.Value)
        {
            var fijada = await contabilidad!.FijarCuentaDelIvaDeEgresoVarioAsync(concepto.Code, request.VatAccountPublicId!.Value, hoy, ct);
            if (fijada.IsFailure)
                return Result.Failure<MiscConceptDto>(new Error(fijada.Error.Code, $"El concepto {concepto.Code} quedó guardado, pero la cuenta del IVA no cambió: {fijada.Error.Message}"));
        }
        return Result.Success(await ConceptosDeRecaudo.DtoAsync(db, contabilidad, reloj, concepto, ct));
    }
}

/// <summary><c>POST /api/receipts/misc-concepts/{id}/inactivate</c>: los del sistema no se inactivan (<c>Receipts.MiscConcept.SystemConcept</c>). (nuevo)</summary>
public sealed record InactivateMiscConceptCommand(Guid PublicId) : IRequest<Result<MiscConceptDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class InactivateMiscConceptCommandHandler(IApplicationDbContext db) : IRequestHandler<InactivateMiscConceptCommand, Result<MiscConceptDto>>
{
    public async Task<Result<MiscConceptDto>> Handle(InactivateMiscConceptCommand request, CancellationToken ct)
    {
        var concepto = await db.MiscConcepts.FirstOrDefaultAsync(c => c.PublicId == request.PublicId, ct);
        if (concepto is null) return Result.Failure<MiscConceptDto>(ErroresDeRecaudo.NoEncontrado("El concepto"));
        if (concepto.IsSystem) return Result.Failure<MiscConceptDto>(ErroresDeRecaudo.ConceptoDelSistema());
        concepto.Status = ReceiptsCatalogStatus.Inactive;
        await db.SaveChangesAsync(ct);
        return Result.Success(await ConceptosDeRecaudo.DtoAsync(db, null, null, concepto, ct));
    }
}
