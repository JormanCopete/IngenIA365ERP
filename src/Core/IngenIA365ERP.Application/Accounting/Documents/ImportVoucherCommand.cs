using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Files;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using C = IngenIA365ERP.Application.Accounting.Documents.PlantillaDeComprobante.C;

namespace IngenIA365ERP.Application.Accounting.Documents;

/// <summary>
/// <c>POST /api/accounting/documents/plano/import?mode=review|apply</c> (feature 038): un comprobante manual desde un archivo. <c>review</c> no guarda y
/// dice los errores línea por línea; <c>apply</c> vuelve a validar todo y deja un <b>borrador nuevo</b>, o nada. Contabilizar sigue siendo otro paso.
/// </summary>
public sealed record ImportVoucherCommand(
    ModoDeImportacion? Mode, ArchivoDeImportacion File, string VoucherTypeCode, DateOnly? Date, string Description, string Reason = "")
    : IRequest<Result<ImportResultDto>>, IComandoDeImportacion, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ImportVoucherCommandValidator : AbstractValidator<ImportVoucherCommand>
{
    public ImportVoucherCommandValidator()
    {
        RuleFor(x => x.VoucherTypeCode).NotEmpty().WithMessage("Elija el tipo de comprobante.").MaximumLength(10);
        RuleFor(x => x.Date).NotNull().WithMessage("Elija la fecha del comprobante.");
        RuleFor(x => x.Description).NotEmpty().WithMessage("Escriba la descripción del comprobante: qué registra.").MaximumLength(AccountingPoster.LargoDeDescripcion);
    }
}

public sealed partial class ImportVoucherCommandHandler(
    IApplicationDbContext db,
    EjecutorDeImportacion ejecutor,
    AccountingPoster poster,
    IDateTimeService clock,
    ICurrentUserService user,
    IUserBranchScope scope,
    IAuditService consola,
    ICurrentTenantService cooperativa,
    AccountingAuditEmitter audit,
    ILogger<ImportVoucherCommandHandler> logger) : IRequestHandler<ImportVoucherCommand, Result<ImportResultDto>>
{
    /// <summary>Lo propio de esta plantilla en <c>extra</c>.</summary>
    public const string ExtraLineas = "lines", ExtraDebitos = "totalDebit", ExtraCreditos = "totalCredit", ExtraBorrador = "draftPublicId";

    public const string AvisoArchivoRepetido = "Accounting.Vouchers.FileAlreadyImported";
    public const string AvisoSinHistorial = "Accounting.Vouchers.ImportHistoryUnavailable";
    public const string DemasiadasLineas = "Accounting.Vouchers.TooManyLines";

    private sealed record Leida(FilaDeImportacion Fila, LineaDeBorradorInput Linea, decimal? Debito, decimal? Credito, string? Tercero);

    public Task<Result<ImportResultDto>> Handle(ImportVoucherCommand request, CancellationToken ct)
    {
        AccountingDocument? borrador = null;
        return ejecutor.EjecutarAsync(PlantillaDeComprobante.Definicion, request,
            async (ctx, c) => borrador = await ProcesarAsync(request, ctx, c), ct,
            despuesDeGuardar: (_, c) => audit.EmitAsync("Accounting.Vouchers.Imported", nameof(AccountingDocument), borrador!.PublicId, null,
                new
                {
                    file = request.File.NombreArchivo, sha256 = request.File.Sha256, voucherType = request.VoucherTypeCode, date = request.Date,
                    lines = borrador.Lines.Count, totalDebit = borrador.TotalDebit, totalCredit = borrador.TotalCredit,
                }, c));
    }

    private async Task<AccountingDocument?> ProcesarAsync(ImportVoucherCommand request, ContextoDeImportacion ctx, CancellationToken ct)
    {
        var filas = ctx.Datos.Filas;
        foreach (var columna in new[] { C.Debito, C.Credito })
            if (ctx.Datos.IndiceDe(columna) < 0) ctx.ErrorSinFila(null, columna, ArchivosTabulares.SinEncabezado(columna).Code, ArchivosTabulares.SinEncabezado(columna).Message);
        if (filas.Count < 2) ctx.ErrorSinFila(null, C.Cuenta, AccountingErrors.DocumentTooFewLines.Code, AccountingErrors.DocumentTooFewLines.Message);
        if (filas.Count > PlantillaDeComprobante.MaximoDeLineas)
        {
            ctx.ErrorSinFila(null, C.Cuenta, DemasiadasLineas,
                $"El archivo trae {filas.Count} líneas y un comprobante admite hasta {PlantillaDeComprobante.MaximoDeLineas}: pártalo en varios archivos.");
            return null;
        }
        if (filas.Count == 0) return null;

        // Lo que ya tiene un error en su celda no se repite con las palabras de la regla.
        var señaladas = new HashSet<(int Fila, string Columna)>();
        var leidas = await LeerAsync(ctx, señaladas, ct);
        var lineas = leidas.Select(l => l.Linea).ToList();
        var refs = await LineasDeBorrador.ResolverAsync(db, lineas, ct);
        var conAviso = new HashSet<int>();

        var importesLegibles = !señaladas.Any(s => s.Columna is C.Debito or C.Credito);
        var debitos = leidas.Sum(l => l.Debito ?? 0m);
        var creditos = leidas.Sum(l => l.Credito ?? 0m);

        // Las mismas reglas con que se digita y se contabiliza: el contrato las aplica a todas las líneas de una vez.
        var fecha = request.Date!.Value;
        var descripcion = request.Description.Trim();
        var validacion = await poster.ValidarAsync(new PostingRequest(request.VoucherTypeCode, fecha, descripcion, AccountingOrigin.Manual(Guid.Empty),
            LineasDeBorrador.AlContrato(lineas, refs)), ct);
        foreach (var e in validacion.Errores.Concat(validacion.Avisos))
        {
            if (e.EsDeEncabezado)
            {
                // Con un importe ilegible la suma no dice nada; y el mínimo de líneas ya se dijo.
                if (e.Code == AccountingErrors.DocumentTooFewLines.Code || (e.Code == "Accounting.Document.Unbalanced" && !importesLegibles)) continue;
                ctx.ErrorSinFila(null, ColumnaDe(e), e.Code, e.Message);
                continue;
            }
            var fila = leidas[e.LineNumber - 1].Fila;
            var columna = ColumnaDe(e);
            if (señaladas.Contains((fila.Numero, columna))) continue;
            if (columna is C.Debito or C.BaseImpuesto && (señaladas.Contains((fila.Numero, C.Debito)) || señaladas.Contains((fila.Numero, C.Credito)))) continue;
            if (e.Bloquea) fila.Error(columna, e.Code, e.Message);
            else
            {
                conAviso.Add(fila.Numero);
                fila.Aviso(columna, e.Code, e.Message);
            }
        }

        if (ctx.Modo == ModoDeImportacion.Review) await AvisarSiYaSeCargoAsync(request.File, ctx, ct);

        ctx.Extra[ExtraDebitos] = debitos;
        ctx.Extra[ExtraCreditos] = creditos;
        ctx.Extra[ExtraLineas] = leidas.Select(l => new LineaRevisadaDto(l.Fila.Numero, l.Linea.AccountCode,
            refs.Cuentas.GetValueOrDefault(l.Linea.AccountCode)?.Name, l.Tercero ?? l.Fila.Crudo(C.Tercero), l.Debito, l.Credito, l.Linea.Detail,
            l.Fila.TieneErrores ? "Error" : conAviso.Contains(l.Fila.Numero) ? "Warning" : "Ok")).ToList();
        for (var i = 0; i < leidas.Count; i++) ctx.Registrar(leidas[i].Fila, $"Línea {i + 1}", AccionDeImportacion.Create);

        if (ctx.HayErrores || ctx.Modo == ModoDeImportacion.Review) return null;

        var setup = await db.AccountingSetups.AsNoTracking().FirstAsync(s => !s.IsDeleted, ct);
        var codigo = request.VoucherTypeCode.Trim().ToUpperInvariant();
        var tipo = await db.VoucherTypes.AsNoTracking().FirstAsync(v => v.Code == codigo && !v.IsDeleted, ct);
        var borrador = await EscrituraDeBorrador.EscribirAsync(db, clock, user, scope, poster, setup, tipo, null, fecha, descripcion, lineas, refs, ct);
        ctx.Extra[ExtraBorrador] = borrador.PublicId;
        return borrador;
    }

    /// <summary>
    /// Todas las filas como las digitaría la pantalla. Lo que una celda nombra y no existe viaja como <see cref="Guid.Empty"/>: así la línea llega completa
    /// a las reglas y se ven de una vez todos sus errores.
    /// </summary>
    private async Task<List<Leida>> LeerAsync(ContextoDeImportacion ctx, HashSet<(int, string)> señaladas, CancellationToken ct)
    {
        var referencias = await ReferenciasDePlano.CargarAsync(db, ctx.Datos.Filas.Select(f => f.Crudo(C.Tercero)), ct);
        var leidas = new List<Leida>(ctx.Datos.Filas.Count);
        foreach (var fila in ctx.Datos.Filas)
        {
            T Celda<T>(string columna, Func<string, T> leer)
            {
                var antes = ctx.TotalDeErrores;
                var valor = leer(columna);
                if (ctx.TotalDeErrores > antes) señaladas.Add((fila.Numero, columna));
                return valor;
            }
            ReferenciaDePlano? Referencia(string columna, Func<string, BusquedaDePlano> buscar) => Celda(columna, c =>
            {
                if (fila.Texto(c) is not { } texto) return null;
                var busqueda = buscar(texto);
                if (busqueda.Encontrada is null) fila.Error(c, busqueda.Codigo!, busqueda.Mensaje!);
                return busqueda.Encontrada ?? new ReferenciaDePlano(0, Guid.Empty, texto);
            });
            decimal? Importe(string columna) => Celda(columna, c =>
            {
                var crudo = fila.Crudo(c);
                if (crudo is not null && MilesAmbiguos().IsMatch(crudo))
                {
                    fila.Error(c, ImportErrors.CellFormat, $"«{crudo}» no es claro: escríbalo sin separador de miles y con punto para los decimales (por ejemplo 150000.50).");
                    return null;
                }
                var valor = fila.Monto(c);
                if (valor is null or >= 0m) return valor;
                fila.Error(c, "Accounting.Line.AmountInvalid", "Los valores van en positivo: el lado lo dice la columna.");
                return null;
            });

            var cuenta = Celda(C.Cuenta, c => fila.Requerido(c) ? fila.Texto(c) : null);
            var debito = Importe(C.Debito);
            var credito = Importe(C.Credito);
            var detalle = Celda(C.Detalle, c => fila.Texto(c));
            var tipoTercero = Celda(C.TipoTercero, c => fila.Texto(c));
            var tercero = Referencia(C.Tercero, d => referencias.Tercero(tipoTercero, d, C.TipoTercero));
            var tipoDeCruce = Celda(C.TipoDocumento, c => fila.Texto(c));
            var numeroDeCruce = Celda(C.NumeroDocumento, c => fila.Texto(c));
            // La regla del documento cruce señala el tipo; si lo ilegible es el número, tampoco se repite.
            if (señaladas.Contains((fila.Numero, C.NumeroDocumento))) señaladas.Add((fila.Numero, C.TipoDocumento));
            var centro = Referencia(C.CentroCosto, referencias.Centro);
            var sucursal = Referencia(C.Sucursal, referencias.Sucursal);
            var baseGravable = Importe(C.BaseImpuesto);

            leidas.Add(new Leida(fila, new LineaDeBorradorInput(cuenta ?? string.Empty, sucursal?.PublicId, centro?.PublicId, tercero?.PublicId,
                tipoDeCruce, numeroDeCruce, debito ?? 0m, credito ?? 0m, detalle, baseGravable), debito, credito, tercero?.Nombre));
        }
        return leidas;
    }

    /// <summary>El mismo archivo (por su SHA-256) ya aplicado se avisa, no se impide: el borrador anterior pudo descartarse.</summary>
    private async Task AvisarSiYaSeCargoAsync(ArchivoDeImportacion archivo, ContextoDeImportacion ctx, CancellationToken ct)
    {
        try
        {
            // Por el PublicId de la cooperativa, que es con el que se escribe la auditoría.
            var anteriores = await consola.QueryAsync(new AuditQueryParameters
            {
                TenantId = cooperativa.TenantId, EntityType = PlantillaDeComprobante.Clave, EntityId = archivo.Sha256,
                Action = EjecutorDeImportacion.EventoAplicada, PageSize = 1,
            }, ct);
            if (anteriores?.Items is not [var ultima, ..]) return;
            ctx.Aviso(new ErrorDeFila(0, "archivo", AvisoArchivoRepetido,
                $"Este mismo archivo ya se cargó el {new DateTimeOffset(DateTime.SpecifyKind(ultima.Timestamp, DateTimeKind.Utc)).ToOffset(IDateTimeService.DesfaseColombia).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}{(string.IsNullOrWhiteSpace(ultima.UserName) ? "" : $" por {ultima.UserName}")}: verifique que no quede dos veces."));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Sin la auditoría no se sabe si es repetido: se dice, y la carga sigue siendo posible.
            logger.LogWarning(ex, "No se pudo consultar si el archivo {Sha256} ya se había cargado.", archivo.Sha256);
            ctx.Aviso(new ErrorDeFila(0, "archivo", AvisoSinHistorial, "No se pudo comprobar si este archivo ya se había cargado: verifíquelo en la lista de comprobantes."));
        }
    }

    private static string ColumnaDe(ErrorDeLinea e) => e.Field switch
    {
        "Account" => C.Cuenta,
        "Person" => C.Tercero,
        "CrossDocument" => C.TipoDocumento,
        "CostCenter" => C.CentroCosto,
        "Branch" => C.Sucursal,
        "Debit" or "Total" => C.Debito,
        "TaxBase" => C.BaseImpuesto,
        "Date" => "fecha",
        "Description" => "descripcion",
        "VoucherType" => "tipo",
        "Header" => "archivo",
        _ => e.Field,
    };

    /// <summary>«1.234» puede ser mil doscientos treinta y cuatro o uno con tres decimales: no se adivina.</summary>
    [GeneratedRegex(@"^-?\d{1,3}([.,]\d{3})+([.,]\d+)?$")]
    private static partial Regex MilesAmbiguos();
}
