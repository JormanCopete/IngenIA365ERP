using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Personas;
using IngenIA365ERP.Application.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Common.Identidad;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Enums.Lending;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Deposits.BulkAccounts;

/// <summary>
/// Los planos de las corridas masivas de aportes (2026-12-01, pedido del dueño): un archivo por corrida en borrador con origen «plano». Aplicar reemplaza las
/// filas del borrador y recalcula su vista previa. (nuevo)
/// <list type="bullet">
/// <item><see cref="Cuotas"/>: una cuenta de aportes por fila, por su número, con la cuota y el canal propios si se quiere (vacío = la acción de la corrida).</item>
/// <item><see cref="Aperturas"/>: un asociado por fila, por su documento, con el número elegido de la cuenta (con varias cuentas por asociado, por ejemplo el
/// del vehículo), la cuota, la fecha del primer descuento y el canal propios si se quiere.</item>
/// </list>
/// </summary>
public static class PlantillasDeCorridasDeAportes
{
    public static class C
    {
        public const string Corrida = "corrida";
        public const string Cuenta = "cuenta";
        public const string Persona = "persona";
        public const string Numero = "numero";
        public const string Cuota = "cuota";
        public const string PrimerDescuento = "primerDescuento";
        public const string Canal = "canal";
    }

    public const string ClaveDeCuotas = "lending.contribution-installments";
    public const string ClaveDeAperturas = "lending.contribution-openings";

    private const string ReglasDelCanal = "vacío = el de la corrida; Caja, Nomina o Pagaduria";

    public static DefinicionDePlantilla Cuotas { get; } = new(ClaveDeCuotas, "Cuotas de aportes", ModuloDeAuditoria.Lending,
    [
        new HojaDePlantilla("Datos",
        [
            new(C.Corrida, TipoDeValor.Texto, Obligatoria: true, Largo: 20,
                Reglas: "número de la corrida de actualización de cuotas (APM-…) en borrador y con origen «plano»; todo el archivo es de una sola corrida",
                Ejemplo: "APM-000001"),
            new(C.Cuenta, TipoDeValor.Texto, Obligatoria: true, Largo: MemberAccount.LargoDelNumero,
                Reglas: "llave; número de la cuenta de aportes, de la línea de la corrida", Ejemplo: "APORTES-16261749-243"),
            new(C.Cuota, TipoDeValor.Monto, Reglas: "vacío = la acción de la corrida; cero o más (cero = la cuenta no cobra cuota)", Ejemplo: "35018,00"),
            new(C.Canal, TipoDeValor.Texto, Largo: 20, Reglas: ReglasDelCanal, Ejemplo: ""),
        ]),
    ]);

    public static DefinicionDePlantilla Aperturas { get; } = new(ClaveDeAperturas, "Apertura de cuentas de aportes", ModuloDeAuditoria.Lending,
    [
        new HojaDePlantilla("Datos",
        [
            new(C.Corrida, TipoDeValor.Texto, Obligatoria: true, Largo: 20,
                Reglas: "número de la corrida de apertura (APM-…) en borrador y con origen «plano»; todo el archivo es de una sola corrida", Ejemplo: "APM-000002"),
            new(C.Persona, TipoDeValor.Persona, Obligatoria: true, Largo: 20,
                Reglas: "documento del asociado sin puntos ni dígito de verificación; debe existir en Maestros › Personas y ser asociado"),
            new(C.Numero, TipoDeValor.Texto, Largo: CuentasDeAportesPorAsociado.LargoDelNumeroElegido,
                Reglas: "con varias cuentas por asociado: el número elegido de la cuenta (letras y dígitos, hasta 6; por ejemplo el del vehículo); vacío = el siguiente",
                Ejemplo: "243"),
            new(C.Cuota, TipoDeValor.Monto, Reglas: "vacío = la de la corrida; cero o más; sólo si la cooperativa digita la cuota de cada cuenta", Ejemplo: ""),
            new(C.PrimerDescuento, TipoDeValor.Fecha, Reglas: "vacío = la de la corrida; no anterior a hoy", Ejemplo: ""),
            new(C.Canal, TipoDeValor.Texto, Largo: 20, Reglas: ReglasDelCanal, Ejemplo: ""),
        ]),
    ]);

    /// <summary>El canal escrito en el plano (nulo = vacío; <c>-1</c> = no se entiende).</summary>
    public static RepaymentChannel? Canal(string? texto) => texto?.Trim().ToUpperInvariant() switch
    {
        null or "" => null,
        "CAJA" or "CASHIER" => RepaymentChannel.Cashier,
        "NOMINA" or "NOMINAPROPIA" or "OWNPAYROLL" => RepaymentChannel.OwnPayroll,
        "PAGADURIA" or "LIBRANZA" or "PAYMASTERDEDUCTION" => RepaymentChannel.PaymasterDeduction,
        _ => (RepaymentChannel)(-1),
    };
}

/// <summary>El plano de una actualización de cuotas en borrador.</summary>
public sealed record ImportContributionInstallmentLinesCommand(ModoDeImportacion? Mode, ArchivoDeImportacion File, string Reason = "")
    : IRequest<Result<ImportResultDto>>, IComandoDeImportacion, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

/// <summary>El plano de una apertura en borrador.</summary>
public sealed record ImportContributionOpeningLinesCommand(ModoDeImportacion? Mode, ArchivoDeImportacion File, string Reason = "")
    : IRequest<Result<ImportResultDto>>, IComandoDeImportacion, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ImportContributionInstallmentLinesCommandHandler(IApplicationDbContext db, EjecutorDeImportacion ejecutor,
    CorridasMasivasDeAportes corridas, IDateTimeService reloj) : IRequestHandler<ImportContributionInstallmentLinesCommand, Result<ImportResultDto>>
{
    public Task<Result<ImportResultDto>> Handle(ImportContributionInstallmentLinesCommand request, CancellationToken ct) =>
        ejecutor.EjecutarAsync(PlantillasDeCorridasDeAportes.Cuotas, request, (ctx, c) => new LectorDePlanoDeAportes(db, corridas, reloj)
            .ProcesarAsync(ctx, ContributionBulkRunKind.InstallmentUpdate, c), ct);
}

public sealed class ImportContributionOpeningLinesCommandHandler(IApplicationDbContext db, EjecutorDeImportacion ejecutor,
    CorridasMasivasDeAportes corridas, IDateTimeService reloj) : IRequestHandler<ImportContributionOpeningLinesCommand, Result<ImportResultDto>>
{
    public Task<Result<ImportResultDto>> Handle(ImportContributionOpeningLinesCommand request, CancellationToken ct) =>
        ejecutor.EjecutarAsync(PlantillasDeCorridasDeAportes.Aperturas, request, (ctx, c) => new LectorDePlanoDeAportes(db, corridas, reloj)
            .ProcesarAsync(ctx, ContributionBulkRunKind.AccountOpening, c), ct);
}

/// <summary>Lee las filas de un plano de aportes, las resuelve contra las cuentas o las personas y, sin errores, recalcula la vista previa del borrador.</summary>
internal sealed class LectorDePlanoDeAportes(IApplicationDbContext db, CorridasMasivasDeAportes corridas, IDateTimeService reloj)
{
    private static class C
    {
        public const string Corrida = PlantillasDeCorridasDeAportes.C.Corrida;
        public const string Cuenta = PlantillasDeCorridasDeAportes.C.Cuenta;
        public const string Persona = PlantillasDeCorridasDeAportes.C.Persona;
        public const string Numero = PlantillasDeCorridasDeAportes.C.Numero;
        public const string Cuota = PlantillasDeCorridasDeAportes.C.Cuota;
        public const string PrimerDescuento = PlantillasDeCorridasDeAportes.C.PrimerDescuento;
        public const string Canal = PlantillasDeCorridasDeAportes.C.Canal;
    }

    public async Task ProcesarAsync(ContextoDeImportacion ctx, ContributionBulkRunKind clase, CancellationToken ct)
    {
        var filas = ctx.Datos.Filas;
        if (filas.Count == 0) return;
        var numeros = filas.Select(f => f.Crudo(C.Corrida)).OfType<string>().Select(n => n.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToList();
        if (numeros.Count > 1)
        {
            foreach (var f in filas) f.Error(C.Corrida, ImportErrors.CellFormat, $"El archivo mezcla corridas ({string.Join(", ", numeros)}): suba un archivo por corrida.");
            return;
        }
        var numero = numeros.FirstOrDefault();
        var run = numero is null ? null : await db.ContributionBulkRuns.FirstOrDefaultAsync(r => r.Number == numero && r.Kind == clase && !r.IsDeleted, ct);
        if (run is not null && !await corridas.EnAlcanceAsync(run, ct)) run = null;
        string? problema = run switch
        {
            null => $"No hay una corrida «{numero}» de {(clase == ContributionBulkRunKind.AccountOpening ? "apertura" : "actualización de cuotas")}.",
            { Status: not ContributionBulkRunStatus.Draft } r => $"La corrida {numero} está «{r.Status}»: el plano sólo se sube mientras está en borrador.",
            { Source: not ContributionBulkSource.File } => $"La corrida {numero} toma las cuentas de los filtros: cámbiela a origen «plano».",
            _ => null,
        };
        if (problema is not null || run is null)
        {
            foreach (var f in filas) f.Error(C.Corrida, ImportErrors.CellNotFound, problema ?? "La corrida no existe.");
            return;
        }

        var hoy = reloj.HoyLocal;
        var nuevas = clase == ContributionBulkRunKind.InstallmentUpdate
            ? await CuotasAsync(ctx, run, ct)
            : await AperturasAsync(ctx, hoy, ct);
        if (ctx.HayErrores || nuevas.Count == 0) return;

        run.FiltersJson = new OrigenDeCorridaDeAportes(null, nuevas).Escribir();
        var calculo = await corridas.CalcularAsync(run, ct);
        if (calculo.IsFailure)
        {
            ctx.ErrorSinFila(null, C.Corrida, calculo.Error.Code, calculo.Error.Message);
            return;
        }
        await corridas.EscribirVistaAsync(run, calculo.Value, reloj.UtcNow, ct);
    }

    private async Task<List<FilaDeCorridaDeAportes>> CuotasAsync(ContextoDeImportacion ctx, ContributionBulkRun run, CancellationToken ct)
    {
        var filas = ctx.Datos.Filas;
        var numeros = filas.Select(f => f.Crudo(C.Cuenta)).OfType<string>().Select(n => n.Trim().ToUpperInvariant()).Distinct().ToList();
        var cuentas = new Dictionary<string, (int Id, int Persona, int Linea)>(StringComparer.Ordinal);
        foreach (var trozo in numeros.Chunk(1000))
            foreach (var c in await db.MemberAccounts.AsNoTracking().Where(a => trozo.Contains(a.Number) && !a.IsDeleted)
                         .Select(a => new { a.Id, a.Number, a.HolderPersonId, a.CreditLineId }).ToListAsync(ct))
                cuentas[c.Number] = (c.Id, c.HolderPersonId, c.CreditLineId);

        var nuevas = new List<FilaDeCorridaDeAportes>();
        foreach (var fila in filas)
        {
            var cuenta = fila.Texto(C.Cuenta, MemberAccount.LargoDelNumero)?.Trim().ToUpperInvariant();
            var cuota = fila.Monto(C.Cuota);
            var canal = PlantillasDeCorridasDeAportes.Canal(fila.Texto(C.Canal, 20));
            fila.Requerido(C.Cuenta);
            if (!ctx.Datos.LlaveUnica(fila, cuenta, C.Cuenta) || fila.TieneErrores || cuenta is null) continue;
            if (cuota is < 0m) { fila.Error(C.Cuota, ImportErrors.CellFormat, "La cuota es cero o más (cero = la cuenta no cobra cuota)."); continue; }
            if (canal is { } c0 && !Enum.IsDefined(c0)) { fila.Error(C.Canal, ImportErrors.CellFormat, "El canal es Caja, Nomina o Pagaduria."); continue; }
            if (!cuentas.TryGetValue(cuenta, out var encontrada))
            {
                fila.Error(C.Cuenta, ImportErrors.CellNotFound, $"No hay una cuenta de aportes viva con número «{cuenta}».");
                continue;
            }
            if (encontrada.Linea != run.CreditLineId)
            {
                fila.Error(C.Cuenta, ImportErrors.CellFormat, $"La cuenta «{cuenta}» es de otra línea: la corrida es de una sola línea.");
                continue;
            }
            nuevas.Add(new FilaDeCorridaDeAportes(fila.Numero, encontrada.Persona, encontrada.Id, cuota, canal, null, null));
            ctx.Registrar(fila, cuenta, AccionDeImportacion.Update);
        }
        return nuevas;
    }

    private async Task<List<FilaDeCorridaDeAportes>> AperturasAsync(ContextoDeImportacion ctx, DateOnly hoy, CancellationToken ct)
    {
        var filas = ctx.Datos.Filas;
        var documentos = filas.Select(f => f.Crudo(C.Persona)).OfType<string>().Select(d => d.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        documentos = documentos.Concat(documentos.Select(d => UsuarioDeDocumento.NormalizarNumero(d))).Distinct().ToList();
        var encontradas = await db.People.AsNoTracking().Where(p => documentos.Contains(p.TaxId) && !p.IsDeleted)
            .Select(p => new { p.Id, p.TaxId, p.Username, p.IsAssociate }).ToListAsync(ct);
        var personas = ResolutorDePersonaPorDocumento.Indexar(encontradas, p => p.Username, p => p.TaxId);

        var nuevas = new List<FilaDeCorridaDeAportes>();
        foreach (var fila in filas)
        {
            var documento = fila.Texto(C.Persona, 20);
            var elegido = fila.Texto(C.Numero, CuentasDeAportesPorAsociado.LargoDelNumeroElegido);
            var cuota = fila.Monto(C.Cuota);
            var primer = fila.Fecha(C.PrimerDescuento);
            var canal = PlantillasDeCorridasDeAportes.Canal(fila.Texto(C.Canal, 20));
            fila.Requerido(C.Persona);
            var llave = documento is null ? null : $"{documento.Trim()}|{elegido?.Trim().ToUpperInvariant()}";
            if (!ctx.Datos.LlaveUnica(fila, llave, C.Persona) || fila.TieneErrores || documento is null) continue;
            if (CuentasDeAportesPorAsociado.Normalizar(elegido) is { IsFailure: true } malo)
            {
                fila.Error(C.Numero, ImportErrors.CellFormat, malo.Error.Message);
                continue;
            }
            if (cuota is < 0m) { fila.Error(C.Cuota, ImportErrors.CellFormat, "La cuota es cero o más (cero = la cuenta no cobra cuota)."); continue; }
            if (primer is { } p0 && p0 < hoy) { fila.Error(C.PrimerDescuento, ImportErrors.CellFormat, $"La fecha del primer descuento no puede ser anterior a hoy ({hoy:dd/MM/yyyy})."); continue; }
            if (canal is { } c0 && !Enum.IsDefined(c0)) { fila.Error(C.Canal, ImportErrors.CellFormat, "El canal es Caja, Nomina o Pagaduria."); continue; }
            if (!personas.TryGet(null, documento, out var encontrada, out var ambigua))
            {
                fila.Error(C.Persona, ambigua ? ResolutorDePersonaPorDocumento.CodigoAmbiguo : ImportErrors.CellNotFound, ambigua
                    ? $"Hay varias personas con el documento «{documento}» y esta plantilla no trae el tipo de documento: no se puede saber a cuál corresponde."
                    : $"No hay una persona viva con documento «{documento}». Créela en Maestros › Personas: esta plantilla no crea personas.");
                continue;
            }
            if (!encontrada.IsAssociate)
            {
                fila.Error(C.Persona, ImportErrors.CellNotFound, $"La persona «{documento}» no es asociada: la cuenta de aportes es de asociados.");
                continue;
            }
            nuevas.Add(new FilaDeCorridaDeAportes(fila.Numero, encontrada.Id, null, cuota, canal, primer, CuentasDeAportesPorAsociado.Normalizar(elegido).Value));
            ctx.Registrar(fila, documento, AccionDeImportacion.Create);
        }
        return nuevas;
    }
}
