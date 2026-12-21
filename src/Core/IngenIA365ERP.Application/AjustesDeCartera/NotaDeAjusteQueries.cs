using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.Common.Impresos;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Adjustments;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.AjustesDeCartera;

// 2026-12-04 (feature 035): las consultas de las notas de ajuste de cartera (Lending.Adjustments.Read). (nuevas)

/// <summary>
/// <c>GET /api/lending/adjustments?status=&amp;from=&amp;to=&amp;search=</c>: las notas, las más recientes primero; <c>search</c> busca en el número y la
/// descripción. A lo sumo <see cref="Take"/> (500). (nuevo)
/// </summary>
public sealed record ListAdjustmentNotesQuery(AdjustmentNoteStatus? Status = null, DateOnly? From = null, DateOnly? To = null, string? Search = null, int Take = 200)
    : IRequest<Result<IReadOnlyList<AdjustmentNoteListItemDto>>>;

public sealed class ListAdjustmentNotesQueryHandler(IApplicationDbContext db) : IRequestHandler<ListAdjustmentNotesQuery, Result<IReadOnlyList<AdjustmentNoteListItemDto>>>
{
    public async Task<Result<IReadOnlyList<AdjustmentNoteListItemDto>>> Handle(ListAdjustmentNotesQuery request, CancellationToken ct)
    {
        var consulta = db.AdjustmentNotes.AsNoTracking().Where(n => !n.IsDeleted);
        if (request.Status is { } estado) consulta = consulta.Where(n => n.Status == estado);
        if (request.From is { } desde) consulta = consulta.Where(n => n.ValueDate >= desde);
        if (request.To is { } hasta) consulta = consulta.Where(n => n.ValueDate <= hasta);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var texto = request.Search.Trim();
            consulta = consulta.Where(n => n.Number.Contains(texto) || n.Description.Contains(texto));
        }
        var filas = await consulta.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(Math.Clamp(request.Take, 1, 500))
            .Select(n => new
            {
                n.PublicId, n.Number, n.Status, n.ValueDate, n.BranchId, n.ReasonId, n.Description, n.TotalAmount, n.LineCount, n.PreparedByUserId, n.CreatedAt,
                n.AppliedAt, n.VoucherNumber,
            })
            .ToListAsync(ct);
        var sucursales = filas.Select(f => f.BranchId).Distinct().ToList();
        var nombresDeSucursal = await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => sucursales.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var motivos = filas.Where(f => f.ReasonId is not null).Select(f => f.ReasonId!.Value).Distinct().ToList();
        var nombresDeMotivo = await db.AdjustmentReasons.AsNoTracking().Where(r => motivos.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Name, ct);
        var usuarios = filas.Select(f => f.PreparedByUserId).Distinct().ToList();
        var nombresDeUsuario = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => usuarios.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
        return Result.Success<IReadOnlyList<AdjustmentNoteListItemDto>>(filas.Select(f => new AdjustmentNoteListItemDto(f.PublicId, f.Number, f.Status.ToString(),
            f.ValueDate, nombresDeSucursal.GetValueOrDefault(f.BranchId, string.Empty), f.ReasonId is { } m ? nombresDeMotivo.GetValueOrDefault(m) : null,
            f.Description, f.TotalAmount, f.LineCount, nombresDeUsuario.GetValueOrDefault(f.PreparedByUserId, string.Empty), f.CreatedAt, f.AppliedAt,
            f.VoucherNumber)).ToList());
    }
}

/// <summary><c>GET /api/lending/adjustments/{id}</c>: la nota con sus líneas, lo que produjo y lo que la persona puede hacer. (nuevo)</summary>
public sealed record GetAdjustmentNoteQuery(Guid NotePublicId) : IRequest<Result<AdjustmentNoteDto>>;

public sealed class GetAdjustmentNoteQueryHandler(NotasDeAjuste notas) : IRequestHandler<GetAdjustmentNoteQuery, Result<AdjustmentNoteDto>>
{
    public Task<Result<AdjustmentNoteDto>> Handle(GetAdjustmentNoteQuery request, CancellationToken ct) => notas.DtoAsync(request.NotePublicId, ct);
}

/// <summary>
/// <c>GET /api/lending/adjustments/{id}/print</c> (2026-12-10, pedido del dueño: «no veo la opción para imprimir la nota de ajuste»): lo que lleva el PDF de
/// la nota —la nota como la ve la pantalla, la empresa del membrete y quién la elaboró y quién la aprobó como lo pide <c>Core.PrintedUserDisplay</c>—. El PDF
/// lo pinta la API (<c>NotaDeAjusteReport</c>), la única capa que conoce QuestPDF. Se imprime en cualquier estado; la nota sin aplicar lleva marca de agua. (nuevo)
/// </summary>
public sealed record PrintAdjustmentNoteQuery(Guid NotePublicId) : IRequest<Result<NotaDeAjusteParaImprimir>>;

/// <summary>La nota lista para imprimir: <see cref="ElaboradoPor"/> y <see cref="AprobadoPor"/> ya van como la cooperativa pide pintar a sus usuarios.</summary>
public sealed record NotaDeAjusteParaImprimir(AdjustmentNoteDto Nota, EmpresaParaImpresion Empresa, string ElaboradoPor, string? AprobadoPor);

public sealed class PrintAdjustmentNoteQueryHandler(NotasDeAjuste notas, IApplicationDbContext db, UsuarioEnImpresos? usuarios = null)
    : IRequestHandler<PrintAdjustmentNoteQuery, Result<NotaDeAjusteParaImprimir>>
{
    public async Task<Result<NotaDeAjusteParaImprimir>> Handle(PrintAdjustmentNoteQuery request, CancellationToken ct)
    {
        var leida = await notas.DtoAsync(request.NotePublicId, ct);
        if (leida.IsFailure) return Result.Failure<NotaDeAjusteParaImprimir>(leida.Error);
        var nota = leida.Value;

        var empresa = await db.Companies.AsNoTracking().Where(c => !c.IsDeleted).OrderBy(c => c.Id)
            .Select(c => new EmpresaParaImpresion(c.Name, c.TaxIdCheckDigit == null ? c.TaxId : c.TaxId + "-" + c.TaxIdCheckDigit))
            .FirstOrDefaultAsync(ct) ?? new EmpresaParaImpresion(string.Empty, string.Empty);

        if (usuarios is null) return Result.Success(new NotaDeAjusteParaImprimir(nota, empresa, nota.PreparedBy, nota.ApprovedByName));
        var formato = await usuarios.FormateadorAsync([nota.PreparedBy, nota.ApprovedByName], ct);
        return Result.Success(new NotaDeAjusteParaImprimir(nota, empresa, formato.TextoONada(nota.PreparedBy), formato.Texto(nota.ApprovedByName)));
    }
}

/// <summary>
/// <c>GET /api/lending/adjustments/persons/{personPublicId}/options</c>: lo que la grilla ofrece para una persona: sus créditos (con lo que cancela hoy), sus
/// cuentas de aportes y ahorro (con su saldo), sus facturas a crédito pendientes, su saldo a favor y sus anticipos por concepto. Los saldos los dan los contratos
/// de Cartera y Captaciones (como en la caja) y Recaudo. (nuevo)
/// </summary>
public sealed record GetAdjustmentPersonOptionsQuery(Guid PersonPublicId) : IRequest<Result<OpcionesDeLaPersonaDto>>;

public sealed class GetAdjustmentPersonOptionsQueryHandler(
    IApplicationDbContext db,
    IAjustesEnRecaudo recaudo,
    IContratoDeObligaciones obligaciones,
    IContratoDeCuentas cuentas,
    IDateTimeService reloj) : IRequestHandler<GetAdjustmentPersonOptionsQuery, Result<OpcionesDeLaPersonaDto>>
{
    public async Task<Result<OpcionesDeLaPersonaDto>> Handle(GetAdjustmentPersonOptionsQuery request, CancellationToken ct)
    {
        var persona = await db.People.AsNoTracking().Where(p => p.PublicId == request.PersonPublicId && !p.IsDeleted)
            .Select(p => new { p.PublicId, p.TaxId, p.BusinessName, p.FirstName, p.OtherNames, p.LastName, p.SecondLastName }).FirstOrDefaultAsync(ct);
        if (persona is null) return Result.Failure<OpcionesDeLaPersonaDto>(new Error("Lending.Adjustment.PersonNotFound", "La persona no existe."));
        var hoy = reloj.HoyLocal;
        var productos = new List<ProductoDeLaPersonaDto>();

        var creditos = await obligaciones.ListarAsync(new SolicitudDeListado(ClavesDeRecaudo.Recaudador, persona.PublicId, hoy), ct);
        if (creditos.Value is { } listado)
            productos.AddRange(listado.Obligations.Where(o => o.Role == RolEnLaObligacion.Debtor).Select(o => new ProductoDeLaPersonaDto(
                nameof(AdjustmentLineKind.Loan), o.ObligationPublicId, o.Number, $"{o.CreditLineName} · {o.Status}", o.PayoffAmount)
            {
                DueToday = o.DueToday,
                PastDue = o.PastDue,
                DaysPastDue = o.DaysPastDue,
                CycleInstallment = o.CycleInstallment,
            }));

        var deCuentas = await cuentas.ConsultarAsync(new SolicitudDeConsultaDeCuentas(ClavesDeRecaudo.Recaudador, persona.PublicId, hoy), ct);
        if (deCuentas.Value is { } consultadas)
        {
            // 2026-12-09 (entrega E): lo pendiente de las cuotas exigibles de cada cuenta, para sugerir «Cuotas» cuando las hay.
            var exigibles = await cuentas.ListarExigiblesAsync(new SolicitudDeExigibles(ClavesDeRecaudo.Recaudador, [persona.PublicId], hoy), ct);
            var pendientes = (exigibles.Value?.Installments ?? []).Where(e => e.Pending > 0m).GroupBy(e => e.AccountPublicId)
                .ToDictionary(g => g.Key, g => g.Sum(e => e.Pending));
            productos.AddRange(consultadas.Accounts.Where(a => a.Role == RolEnLaCuenta.Holder).Select(a => new ProductoDeLaPersonaDto(
                nameof(AdjustmentLineKind.Account), a.AccountPublicId, a.Number, $"{a.LineName} · {a.Status}", a.Available.Balance)
            {
                PendingInstallments = pendientes.TryGetValue(a.AccountPublicId, out var pendiente) ? pendiente : null,
            }));
        }

        var saldos = await recaudo.SaldosAsync(persona.PublicId, ct);
        productos.AddRange(saldos.Invoices.Select(f => new ProductoDeLaPersonaDto(nameof(AdjustmentLineKind.Invoice), null, f.InvoiceNumber,
            $"Factura a crédito del {f.Date:yyyy-MM-dd}", f.Pending)));
        productos.Add(new ProductoDeLaPersonaDto(nameof(AdjustmentLineKind.CreditBalance), null, string.Empty, "Saldo a favor", saldos.CreditBalance));
        productos.AddRange(saldos.Advances.Select(a => new ProductoDeLaPersonaDto(nameof(AdjustmentLineKind.Advance), null, a.ConceptCode,
            $"Anticipo de {a.ConceptName}", a.Balance, a.MiscConceptPublicId)));

        return Result.Success(new OpcionesDeLaPersonaDto(persona.PublicId, persona.TaxId,
            CargaDeLaNota.NombreDePersona(persona.BusinessName, persona.FirstName, persona.OtherNames, persona.LastName, persona.SecondLastName), productos));
    }
}

/// <summary>
/// <c>GET /api/lending/adjustments/accounts?search=&amp;date=</c>: las cuentas contables que una nota puede usar —de movimiento, activas y habilitadas para el
/// módulo Ajustes; con «Ajustes.CualquierCuentaDelPlan» en «Sí» a <c>date</c> (la fecha valor de la nota; sin ella, hoy), toda auxiliar del plan—, por código
/// o nombre; a lo sumo 50. (nuevo)
/// </summary>
public sealed record ListAdjustmentAccountsQuery(string? Search = null, int Take = 50, DateOnly? Date = null) : IRequest<Result<IReadOnlyList<CuentaDeAjusteDto>>>;

public sealed class ListAdjustmentAccountsQueryHandler(IApplicationDbContext db, ILectorDeParametros lector, IDateTimeService reloj)
    : IRequestHandler<ListAdjustmentAccountsQuery, Result<IReadOnlyList<CuentaDeAjusteDto>>>
{
    public async Task<Result<IReadOnlyList<CuentaDeAjusteDto>>> Handle(ListAdjustmentAccountsQuery request, CancellationToken ct)
    {
        // 2026-12-20: con «Ajustes.CualquierCuentaDelPlan» en «Sí» el buscador ofrece toda auxiliar del plan, también inactivas o no habilitadas para Ajustes.
        // Sin fecha se lee a hoy; la revisión la vuelve a mirar a la fecha valor de la nota.
        var cualquierCuenta = await CuentaDeAjuste.CualquierCuentaDelPlanAsync(lector, request.Date ?? reloj.HoyLocal, ct);
        var consulta = db.ChartOfAccounts.AsNoTracking().Where(c => !c.IsDeleted && c.IsMovement);
        if (!cualquierCuenta)
            consulta = consulta.Where(c => c.IsActive && (c.EnabledModules & AccountingModules.Adjustments) == AccountingModules.Adjustments);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var texto = request.Search.Trim();
            consulta = consulta.Where(c => c.Code.StartsWith(texto) || c.Name.Contains(texto));
        }
        var filas = await consulta.OrderBy(c => c.Code).Take(Math.Clamp(request.Take, 1, 200))
            .Select(c => new { c.PublicId, c.Code, c.Name, c.RequiresThirdParty, c.RequiresCrossDocument, c.RequiresCostCenter, c.Nature, c.RequiresBranch, c.RequiresTaxBase })
            .ToListAsync(ct);
        return Result.Success<IReadOnlyList<CuentaDeAjusteDto>>(filas.Select(c => new CuentaDeAjusteDto(c.PublicId, c.Code, c.Name, c.RequiresThirdParty,
            c.RequiresCrossDocument, c.RequiresCostCenter, c.Nature.ToString(), c.RequiresBranch, c.RequiresTaxBase)).ToList());
    }
}
