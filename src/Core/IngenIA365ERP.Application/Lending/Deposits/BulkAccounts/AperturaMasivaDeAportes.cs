using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Deposits.Accounts;
using IngenIA365ERP.Application.Lending.Deposits.Ledger;
using IngenIA365ERP.Application.Lending.Deposits.Lines;
using IngenIA365ERP.Application.Lending.Origination;
using IngenIA365ERP.Application.Lending.Segregation;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Enums.Lending;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Deposits.BulkAccounts;

/// <summary>
/// La apertura masiva de cuentas de aportes (2026-12-01, pedido del dueño): abre, tanda por tanda, la cuenta de cada asociado incluido de una corrida
/// confirmada. Cada cuenta nace por el mismo camino que la apertura de la pantalla (<see cref="AperturaDeCuentas"/>: listas restrictivas, titularidad,
/// número, control, intervención) en su propia transacción, y la línea de la corrida se marca <b>dentro de esa transacción</b>: si otra tanda ya la abrió,
/// se revierte y no queda una cuenta repetida. Lo que falla queda en la línea con el error y no detiene la tanda. (nuevo)
/// </summary>
public sealed class AperturaMasivaDeAportes(
    IApplicationDbContext db,
    IContextoDeLineasDeCaptacion contexto,
    TitularidadDeCuentas titularidad,
    ReglasDeParametrosDeCartera parametros,
    IConsultaDeListasDeCartera listas,
    RegistroDeIntervenciones intervenciones,
    RegistroDeCuentas registro,
    NumeradorDeCartera numerador,
    ICerrojoDeCartera cerrojo,
    IAlcanceDeCartera alcance,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj)
{
    /// <summary>Cuántas cuentas abre cada tanda.</summary>
    public const int TamanoDeTanda = 20;

    public const string CodigoYaProcesada = "Lending.ContributionBulk.LineAlreadyProcessed";
    public const string CodigoFallo = "Lending.ContributionBulk.OpeningFailed";

    private readonly AperturaDeCuentas _apertura = new(db, contexto, titularidad, parametros, listas, intervenciones, registro, numerador, cerrojo, alcance,
        auditoria, reloj);

    /// <summary>Abre las cuentas de la tanda siguiente; devuelve cuántas abrió y cuántas fallaron.</summary>
    public async Task<(int Abiertas, int Fallidas)> TandaAsync(ContributionBulkRun run, int tamano, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var deLaCuenta = await CuotaPropiaDeAportes.DeLaCuentaAsync(parametros, hoy, ct);
        var linea = await db.CreditLines.AsNoTracking().Where(l => l.Id == run.CreditLineId).Select(l => l.PublicId).FirstAsync(ct);
        var pendientes = await db.ContributionBulkRunLines.AsNoTracking()
            .Where(l => l.RunId == run.Id && !l.IsDeleted && l.Status == ContributionBulkLineStatus.Included)
            .OrderBy(l => l.Id).Take(Math.Max(1, tamano)).ToListAsync(ct);
        if (pendientes.Count == 0) return (0, 0);

        var personas = pendientes.Select(l => l.PersonId).Distinct().ToList();
        var publicas = await db.People.AsNoTracking().Where(p => personas.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.PublicId, ct);
        var ids = pendientes.Select(l => l.BranchId).OfType<int>().Distinct().ToList();
        var oficinas = await db.Branches.AsNoTracking().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.PublicId, ct);

        int abiertas = 0, fallidas = 0;
        foreach (var l in pendientes)
        {
            Result<CuentaAbierta> resultado;
            if (!publicas.TryGetValue(l.PersonId, out var persona) || l.BranchId is not { } oficina || !oficinas.TryGetValue(oficina, out var oficinaPublica))
            {
                resultado = Result.Failure<CuentaAbierta>(new Error(CodigoFallo, "Falta la persona o la oficina de la cuenta."));
            }
            else
            {
                var entrada = new OpenAccountInput
                {
                    LinePublicId = linea,
                    HolderPersonPublicId = persona,
                    OfficePublicId = oficinaPublica,
                    HandlingMode = HandlingMode.Indistinct,
                    Parties = [],
                    Beneficiaries = [],
                    ContributionNumber = l.RequestedNumber,
                    ContributionInstallment = new ContributionAccountInstallmentInput(deLaCuenta ? l.AfterAmount : null, null, l.FirstDueDate, l.AfterChannel),
                };
                try
                {
                    resultado = await _apertura.AbrirAsync(entrada, paraCdat: false, cuenta => MarcarAbiertaAsync(l.Id, cuenta, ct), ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    db.DescartarCambiosSalvo(run);
                    resultado = Result.Failure<CuentaAbierta>(new Error(CodigoFallo, ex.Message));
                }
            }

            db.DescartarCambiosSalvo(run);
            if (resultado.IsSuccess)
            {
                abiertas++;
                // Feature 039: la falta de autorización no retiene la cuenta; se dice aparte.
                var sinAutorizacion = resultado.Value.Avisos.Where(a => a.Code == PersonaSinAutorizacion.Codigo).Select(a => a.Message).ToList();
                if (resultado.Value.Avisos.Count > sinAutorizacion.Count || resultado.Value.Cuenta.Status == MemberAccountStatus.Opening)
                    sinAutorizacion.Insert(0, "La cuenta quedó en apertura: la retuvo la consulta de listas restrictivas o espera el depósito de apertura.");
                if (sinAutorizacion.Count > 0)
                {
                    var abierta = await db.ContributionBulkRunLines.FirstAsync(x => x.Id == l.Id, ct);
                    abierta.Avisar(string.Join(" ", sinAutorizacion));
                    await db.SaveChangesAsync(ct);
                }
            }
            else if (resultado.Error.Code != CodigoYaProcesada)
            {
                fallidas++;
                var fallida = await db.ContributionBulkRunLines.FirstAsync(x => x.Id == l.Id, ct);
                if (fallida.Status == ContributionBulkLineStatus.Included)
                {
                    fallida.Fallar(resultado.Error.Code, resultado.Error.Message);
                    await db.SaveChangesAsync(ct);
                }
            }
            db.DescartarCambiosSalvo(run);
        }
        return (abiertas, fallidas);
    }

    /// <summary>
    /// Dentro de la transacción de la apertura, con la persona bloqueada: si la línea sigue incluida, queda aplicada con la cuenta abierta; si otra tanda ya
    /// la procesó, la apertura se revierte.
    /// </summary>
    private async Task<Result> MarcarAbiertaAsync(int lineaId, MemberAccount cuenta, CancellationToken ct)
    {
        var estado = await db.ContributionBulkRunLines.AsNoTracking().Where(x => x.Id == lineaId).Select(x => x.Status).FirstAsync(ct);
        if (estado != ContributionBulkLineStatus.Included)
            return Result.Failure(new Error(CodigoYaProcesada, "Otra tanda ya abrió la cuenta de este asociado."));
        var fila = await db.ContributionBulkRunLines.FirstAsync(x => x.Id == lineaId, ct);
        fila.Aplicar(reloj.UtcNow, cuentaAbierta: cuenta.Id, numero: cuenta.Number);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
