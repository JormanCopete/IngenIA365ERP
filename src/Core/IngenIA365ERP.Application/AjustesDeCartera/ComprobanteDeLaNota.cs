using IngenIA365ERP.Application.Accounting.Lending.Reglas;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;
using IngenIA365ERP.Application.Common.Integration.Contracts.Lending.Deposits;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Enums.Adjustments;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>
/// El comprobante que la nota va a contabilizar: la solicitud al contrato contable, qué línea de la nota es cada línea del comprobante (nula en el puente), la
/// vista para la pantalla y el tipo. (nuevo)
/// </summary>
public sealed record ComprobantePrevisto(PostingRequest Solicitud, IReadOnlyList<int?> Ordinales, IReadOnlyList<LineaDeComprobanteDto> Vista);

/// <summary>Lo que se sabe del puente: su cuenta para el recibo y para el saldo a favor ajustado, o por qué no se resolvió cada una. (nuevo)</summary>
public sealed record PuenteDeLaNota(string? CuentaDelRecibo, Error? FalloDelRecibo, string? CuentaDelSaldo, Error? FalloDelSaldo);

/// <summary>
/// 2026-12-10: la contrapartida de las cuentas que baja la nota en la matriz de Cartera (<c>RecaudoPorAplicar</c> con el recaudador «Adjustment») por la sucursal
/// de cada cuenta: la primera línea de esa sucursal, la cuenta o por qué no se resolvió. (nuevo)
/// </summary>
public sealed record PuenteDeLasBajas(int Ordinal, string? Cuenta, Error? Fallo);

/// <summary>
/// <b>El comprobante de la nota de ajuste</b> (feature 035, módulo contable <c>AJU</c>): las líneas contables que eligió la persona y, por cada asociado, una
/// línea al puente «ajustes de cartera por aplicar» que salda lo que sus recibos sin caja y sus saldos a favor cargaron o abonaron al puente. La cuenta del
/// puente sale de la matriz de Recaudo (rol <c>PuenteDeAjustes</c>) con las mismas dimensiones que esos hechos, así queda en cero por persona y por nota; su línea
/// va como de Recaudo (<see cref="PostingLine.Module"/>): basta que la cuenta esté habilitada para Recaudo. Sin líneas contables ni valor que pase entre personas no hay
/// comprobante: los recibos y los saldos se saldan entre sí. No guarda. (nuevo)
/// </summary>
public sealed class ComprobanteDeLaNota(
    IApplicationDbContext db, IAjustesEnRecaudo recaudo, ResolutorDeLaMatriz resolutor, ResolutorDeReglasDeCartera cartera, ILectorDeParametros lector)
{
    public const string TipoDeOrigen = "AdjustmentNote";
    private const int LargoDeDetalle = 200;

    /// <summary>
    /// La solicitud al contrato contable con el tipo <paramref name="tipoDeComprobante"/>; nula si la nota no tiene líneas contables. Falla si el puente no se
    /// resuelve en la matriz.
    /// </summary>
    public async Task<Result<ComprobantePrevisto?>> ArmarAsync(CargaDeLaNota carga, string tipoDeComprobante, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(carga);
        var nota = carga.Nota;
        if (!ContenidoDeLaNota.LlevaComprobantePropio(carga.Lineas)) return Result.Success<ComprobantePrevisto?>(null);

        var dimensiones = await recaudo.DimensionesDelPuenteAsync(carga.OficinaPublicId, ct);
        var matriz = await resolutor.CargarAsync(MatricesDeRecaudoYTesoreria.Recaudo, nota.ValueDate, nota.ValueDate, ct);
        // El tipo de cruce del puente: el que Recaudo le pone al recibo (su mapeo), así el puente salda también por documento.
        var cruceDelPuente = await db.ReceiptsVoucherMappings.AsNoTracking().Where(m => m.FactType == ReciboEmitidoV1.Type)
            .Select(m => m.CrossDocumentType == null ? null : m.CrossDocumentType.Code).FirstOrDefaultAsync(ct) ?? ConstructorDeComprobanteDeModulo.CruceOtro;
        var lineas = new List<PostingLine>();
        var ordinales = new List<int?>();
        var vista = new List<LineaDeComprobanteDto>();
        var descripcion = Recortar($"Nota de ajuste {nota.Number}: {nota.Description.Trim()}", AccountingPoster.LargoDeDescripcion);

        foreach (var grupo in carga.Lineas.GroupBy(l => l.PersonId).OrderBy(g => g.Min(l => l.Ordinal)))
        {
            var persona = carga.Persona(grupo.Key);
            var contables = grupo.Where(l => l.Kind == AdjustmentLineKind.LedgerAccount).OrderBy(l => l.Ordinal).ToList();
            foreach (var l in contables)
            {
                var cuenta = carga.CuentasContables.GetValueOrDefault(l.AccountId ?? 0);
                var debito = l.Operation == AdjustmentOperation.Debit;
                var tercero = l.ThirdPartyPersonId ?? l.PersonId;
                var cruce = string.IsNullOrWhiteSpace(l.CrossDocument) ? null : l.CrossDocument.Trim();
                lineas.Add(new PostingLine
                {
                    AccountId = l.AccountId,
                    Debit = debito ? l.Amount : 0m,
                    Credit = debito ? 0m : l.Amount,
                    Detail = Recortar(string.IsNullOrWhiteSpace(l.Detail) ? $"{nota.Number} · {persona.Name}" : l.Detail.Trim(), LargoDeDetalle),
                    PersonId = tercero,
                    BranchId = l.AccountBranchId ?? nota.BranchId,
                    CostCenterId = l.CostCenterId,
                    CrossDocumentType = ContenidoDeLaNota.TipoDeCruce(l, ConstructorDeComprobanteDeModulo.CruceOtro),
                    CrossDocumentNumber = cruce,
                });
                ordinales.Add(l.Ordinal);
                vista.Add(new LineaDeComprobanteDto(cuenta?.Code ?? "?", cuenta?.Name ?? string.Empty, debito ? l.Amount : 0m, debito ? 0m : l.Amount,
                    carga.Persona(tercero).Name, cruce is null ? null : $"{ContenidoDeLaNota.TipoDeCruce(l, ConstructorDeComprobanteDeModulo.CruceOtro)} {cruce}",
                    l.Detail, false));
            }

            // El puente de la persona salda lo que sus recibos, bajas y saldos le dejaron (2026-12-18; antes, el neto de sus cuentas contables, que es lo mismo si la
            // persona cuadra sola). Así queda en cero por persona también cuando la nota pasa valor de un asociado a otro.
            var neto = -ContenidoDeLaNota.NetoDelPuente(grupo);
            if (neto == 0m) continue;
            var alDebito = neto < 0m;
            var valor = Math.Abs(neto);
            var resuelta = matriz.Resolver(ReciboEmitidoV1.Type,
                new LineaDeHecho(RolesDeRecaudo.PuenteDeAjustes, alDebito, valor, persona.PublicId, nota.Number, dimensiones, null), nota.ValueDate);
            if (resuelta.IsFailure) return Result.Failure<ComprobantePrevisto?>(resuelta.Error);
            var puente = resuelta.Value;
            lineas.Add(new PostingLine
            {
                AccountId = puente.Cuenta.Id,
                Debit = alDebito ? valor : 0m,
                Credit = alDebito ? 0m : valor,
                Detail = Recortar($"Ajustes de cartera por aplicar · {nota.Number} · {persona.Name}", LargoDeDetalle),
                PersonId = puente.Reglas.RequiresThirdParty ? persona.Id : null,
                BranchId = nota.BranchId,
                CostCenterId = puente.Reglas.RequiresCostCenter ? puente.CostCenterId : null,
                CrossDocumentType = puente.Reglas.RequiresCrossDocument ? cruceDelPuente : null,
                CrossDocumentNumber = puente.Reglas.RequiresCrossDocument ? nota.Number : null,
                // El puente es de la matriz de Recaudo: se valida «habilitada para el módulo» con Recaudo.
                Module = ModuloContable.Recaudo,
            });
            ordinales.Add(null);
            vista.Add(new LineaDeComprobanteDto(puente.Cuenta.Code, puente.Cuenta.Name, alDebito ? valor : 0m, alDebito ? 0m : valor, persona.Name,
                puente.Reglas.RequiresCrossDocument ? nota.Number : null, "Ajustes de cartera por aplicar", true));
        }

        var solicitud = new PostingRequest(tipoDeComprobante, nota.ValueDate, descripcion,
            new AccountingOrigin(ModuloContable.Ajustes, TipoDeOrigen, nota.PublicId), lineas)
        {
            // 2026-12-20: «Ajustes.CualquierCuentaDelPlan» en «Sí» a la fecha valor: las cuentas de la nota (no el puente, que va como de Recaudo) pueden
            // estar inactivas o no habilitadas para Ajustes; siguen siendo de movimiento.
            CualquierCuentaEnAjustes = await CuentaDeAjuste.CualquierCuentaDelPlanAsync(lector, nota.ValueDate, ct),
        };
        return Result.Success<ComprobantePrevisto?>(new ComprobantePrevisto(solicitud, ordinales, vista));
    }

    /// <summary>
    /// 2026-12-08 (entrega D): la solicitud sin líneas (tipo, fecha, descripción y origen de la nota), para el comprobante único de una nota sin líneas
    /// contables: lo que traen sus recibos y saldos va detrás.
    /// </summary>
    public static PostingRequest Vacio(CargaDeLaNota carga, string tipoDeComprobante)
    {
        ArgumentNullException.ThrowIfNull(carga);
        var nota = carga.Nota;
        return new PostingRequest(tipoDeComprobante, nota.ValueDate, Recortar($"Nota de ajuste {nota.Number}: {nota.Description.Trim()}", AccountingPoster.LargoDeDescripcion),
            new AccountingOrigin(ModuloContable.Ajustes, TipoDeOrigen, nota.PublicId), []);
    }

    /// <summary>
    /// La cuenta del puente para los hechos de Recaudo de la nota: la del recibo sin caja (<c>ReciboEmitido</c>) y la del saldo a favor ajustado
    /// (<c>SaldoAFavorAjustado</c>), con las dimensiones de la oficina. La revisión exige que existan y que sean la misma: si no, el puente no quedaría en cero.
    /// </summary>
    public async Task<PuenteDeLaNota> PuenteAsync(CargaDeLaNota carga, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(carga);
        var fecha = carga.Nota.ValueDate;
        var dimensiones = await recaudo.DimensionesDelPuenteAsync(carga.OficinaPublicId, ct);
        var matriz = await resolutor.CargarAsync(MatricesDeRecaudoYTesoreria.Recaudo, fecha, fecha, ct);
        var linea = new LineaDeHecho(RolesDeRecaudo.PuenteDeAjustes, true, 1m, null, carga.Nota.Number, dimensiones, null);
        var delRecibo = matriz.Resolver(ReciboEmitidoV1.Type, linea, fecha);
        var delSaldo = matriz.Resolver(SaldoAFavorAjustadoV1.Type, linea, fecha);
        return new PuenteDeLaNota(delRecibo.IsSuccess ? delRecibo.Value.Cuenta.Code : null, delRecibo.IsFailure ? delRecibo.Error : null,
            delSaldo.IsSuccess ? delSaldo.Value.Cuenta.Code : null, delSaldo.IsFailure ? delSaldo.Error : null);
    }

    /// <summary>
    /// 2026-12-10: cómo lleva Cartera la contrapartida de las cuentas que baja la nota (el retiro con el recaudador «Adjustment» abona <c>RecaudoPorAplicar</c>),
    /// por la sucursal de cada cuenta. La revisión exige que sea la misma cuenta del puente de ajustes: así el puente también queda en cero por persona.
    /// </summary>
    public async Task<IReadOnlyList<PuenteDeLasBajas>> PuenteDeLasBajasAsync(CargaDeLaNota carga, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(carga);
        var bajas = carga.Lineas.Where(ContenidoDeLaNota.EsBaja).OrderBy(l => l.Ordinal)
            .Select(l => (l.Ordinal, Oficina: l.ProductPublicId is { } c && carga.Cuentas.TryGetValue(c, out var a) ? a.BranchId : (int?)null))
            .Where(b => b.Oficina is not null).ToList();
        if (bajas.Count == 0) return [];
        var fecha = carga.Nota.ValueDate;
        var matriz = await cartera.CargarAsync(fecha, fecha, ct);
        var oficinas = bajas.Select(b => b.Oficina!.Value).Distinct().ToList();
        var sucursales = await db.Branches.AsNoTracking().Where(b => oficinas.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.PublicId, ct);
        var puentes = new List<PuenteDeLasBajas>();
        foreach (var g in bajas.GroupBy(b => b.Oficina!.Value))
        {
            var resuelta = matriz.Resolver(new PeticionDeReglaDeCartera(RetiroDeCuentaAplicadoV1.Type, RolesDeCuentaDeCartera.RecaudoPorAplicar,
                new ValoresDeCartera(CollectorClass: nameof(ClaseDeRecaudador.Adjustment), BranchPublicId: sucursales.TryGetValue(g.Key, out var s) ? s : null),
                fecha, 1m, []));
            puentes.Add(new PuenteDeLasBajas(g.Min(b => b.Ordinal), resuelta.IsSuccess ? resuelta.Value?.Cuenta.Code : null,
                resuelta.IsFailure ? resuelta.Error : null));
        }
        return puentes;
    }

    /// <summary>¿La contabilidad está iniciada?</summary>
    public Task<bool> ContabilidadIniciadaAsync(CancellationToken ct) => db.AccountingSetups.AsNoTracking().AnyAsync(s => !s.IsDeleted, ct);

    private static string Recortar(string texto, int largo) => texto.Length <= largo ? texto : texto[..largo];
}
