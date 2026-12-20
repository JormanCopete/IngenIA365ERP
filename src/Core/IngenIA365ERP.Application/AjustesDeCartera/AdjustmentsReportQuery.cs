using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Personas;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Reports;
using IngenIA365ERP.Domain.Enums.Adjustments;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>
/// La vista <c>adjustments</c> («Ajustes de cartera») de <c>/api/reports/lending</c> (feature 035, T033; FR-018): una fila por línea de las notas aplicadas o
/// anuladas con fecha valor en el rango, con la nota, su estado, su motivo y su justificación, la oficina, la persona, la clase y la operación de la línea, el
/// producto o la cuenta contable, el tercero, el débito o el crédito (el lado de <see cref="ContenidoDeLaNota.Lado"/>), el recibo sin caja, el comprobante y
/// quién la elaboró y quién la aprobó. Los borradores, las pendientes de aprobación y las descartadas no movieron nada y no salen. Filtros: el rango (fecha
/// valor de la nota), la oficina de la nota (<c>branch</c>) y los propios <c>status</c> (<c>Applied</c>, <c>Voided</c>), <c>reason</c> (el código del motivo),
/// <c>user</c> (el usuario que la elaboró o la aprobó), <c>document</c> (el documento de la persona), <c>lineKind</c> (la clase de la línea) y <c>account</c>
/// (el código de la cuenta contable o su comienzo). Exige <c>Lending.Adjustments.Read</c> y trae datos de las personas (exportarla pide el permiso de datos
/// personales). Columna oculta <c>_nota</c>, que abre la nota. Lee las tablas de la nota y, sólo para nombrar, personas, usuarios, oficinas, cuentas y
/// conceptos. (nuevo)
/// </summary>
public sealed record AdjustmentsReportQuery(
    FiltrosDeInformeDeCartera Filtros,
    string? Status = null,
    string? Reason = null,
    string? User = null,
    string? Document = null,
    string? LineKind = null,
    string? Account = null) : IRequest<Result<TablaExportable>>;

public sealed class AdjustmentsReportQueryHandler(IApplicationDbContext db, IDateTimeService reloj)
    : IRequestHandler<AdjustmentsReportQuery, Result<TablaExportable>>
{
    public const string FiltroDeEstado = "status";
    public const string FiltroDeMotivo = "reason";
    public const string FiltroDeUsuario = "user";
    public const string FiltroDeDocumento = "document";
    public const string FiltroDeClase = "lineKind";
    public const string FiltroDeCuenta = "account";

    /// <summary>Los estados que salen en el informe: las notas que movieron algo.</summary>
    public static readonly IReadOnlyList<string> Estados = [nameof(AdjustmentNoteStatus.Applied), nameof(AdjustmentNoteStatus.Voided)];

    /// <summary>Las clases de línea (los nombres de <see cref="AdjustmentLineKind"/>).</summary>
    public static readonly IReadOnlyList<string> Clases = Enum.GetNames<AdjustmentLineKind>();

    public const string Aplicada = "Aplicada";
    public const string Anulada = "Anulada";

    /// <summary>Lo que la vista declara al publicarse.</summary>
    public static readonly VistaDeInformeDeCartera Vista = new(
        "adjustments", "Ajustes de cartera",
        "Las líneas de las notas de ajuste aplicadas o anuladas en el rango: la nota, el motivo, la persona, lo que movió, la cuenta contable, el débito o el "
        + "crédito, el recibo, el comprobante y quién la elaboró y la aprobó.",
        "ajustes-de-cartera", ["from", "to", "branch"],
        [FiltroDeEstado, FiltroDeMotivo, FiltroDeUsuario, FiltroDeDocumento, FiltroDeClase, FiltroDeCuenta],
        PersonalData: true, RequiredPermission: NotasDeAjuste.PermisoLeer);

    public static readonly IReadOnlyList<ColumnaExportable> Columnas =
    [
        new("Fecha", TipoDeColumna.Fecha),
        new("Nota"),
        new("Estado"),
        new("Motivo"),
        new("Justificación"),
        new("Oficina"),
        new("Documento"),
        new("Persona"),
        new("Clase"),
        new("Operación"),
        new("Producto"),
        new("Cuenta contable"),
        new("Tercero"),
        new("Débito", TipoDeColumna.Moneda),
        new("Crédito", TipoDeColumna.Moneda),
        new("Detalle"),
        new("Recibo"),
        new("Comprobante"),
        new("Elaboró"),
        new("Aprobó"),
        new("_nota", Clave: "_nota"),
    ];

    public async Task<Result<TablaExportable>> Handle(AdjustmentsReportQuery request, CancellationToken ct)
    {
        var f = request.Filtros;
        var hoy = reloj.HoyLocal;
        var (desde, hasta) = (f.Desde(hoy), f.Hasta(hoy));

        AdjustmentNoteStatus? estado = null;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var elegido = FiltrosDeInformeDeCartera.Elegir(FiltroDeEstado, request.Status, Estados, Estados[0]);
            if (elegido.IsFailure) return Result.Failure<TablaExportable>(elegido.Error);
            estado = Enum.Parse<AdjustmentNoteStatus>(elegido.Value);
        }
        AdjustmentLineKind? clase = null;
        if (!string.IsNullOrWhiteSpace(request.LineKind))
        {
            var elegida = FiltrosDeInformeDeCartera.Elegir(FiltroDeClase, request.LineKind, Clases, Clases[0]);
            if (elegida.IsFailure) return Result.Failure<TablaExportable>(elegida.Error);
            clase = Enum.Parse<AdjustmentLineKind>(elegida.Value);
        }

        var notas = db.AdjustmentNotes.AsNoTracking()
            .Where(n => !n.IsDeleted && (n.Status == AdjustmentNoteStatus.Applied || n.Status == AdjustmentNoteStatus.Voided)
                        && n.ValueDate >= desde && n.ValueDate <= hasta);
        if (estado is { } e) notas = notas.Where(n => n.Status == e);
        var descripcion = new List<string>();
        if (f.Branch is { } oficina)
        {
            var sucursal = await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => b.PublicId == oficina).Select(b => new { b.Id, b.Name })
                .FirstOrDefaultAsync(ct);
            var sucursalId = sucursal?.Id ?? -1;
            notas = notas.Where(n => n.BranchId == sucursalId);
            descripcion.Add($"oficina {sucursal?.Name ?? "inexistente"}");
        }
        if (!string.IsNullOrWhiteSpace(request.Reason))
        {
            var codigo = request.Reason.Trim().ToUpperInvariant();
            var motivo = await db.AdjustmentReasons.AsNoTracking().IgnoreQueryFilters().Where(r => r.Code.ToUpper() == codigo).Select(r => (int?)r.Id)
                .FirstOrDefaultAsync(ct) ?? -1;
            notas = notas.Where(n => n.ReasonId == motivo);
            descripcion.Add($"motivo {codigo}");
        }
        if (!string.IsNullOrWhiteSpace(request.User))
        {
            // 2026-12-20: el usuario por su clave (lo que manda el selector) o, si se escribe, por correo, usuario o nombre (ClavesDeUsuario).
            var ids = await new IngenIA365ERP.Application.Common.Identidad.ClavesDeUsuario(db).IdsDeFiltroAsync(request.User, ct);
            notas = notas.Where(n => ids.Contains(n.PreparedByUserId) || (n.ApprovedByUserId != null && ids.Contains(n.ApprovedByUserId.Value)));
            descripcion.Add($"usuario {request.User.Trim()}");
        }

        var lineas = from l in db.AdjustmentNoteLines.AsNoTracking()
                     join n in notas on l.NoteId equals n.Id
                     where !l.IsDeleted
                     select new { Linea = l, Nota = n };
        if (clase is { } c) lineas = lineas.Where(x => x.Linea.Kind == c);
        if (!string.IsNullOrWhiteSpace(request.Document))
        {
            var documento = request.Document.Trim();
            // Sin tipo: el número puede ser de dos personas (CC y CE); el informe trae las dos.
            var personas = await ResolutorDePersonaPorDocumento.Filtrar(db.People.AsNoTracking().IgnoreQueryFilters(), null, documento)
                .Select(p => p.Id).ToListAsync(ct);
            lineas = lineas.Where(x => personas.Contains(x.Linea.PersonId));
            descripcion.Add($"documento {documento}");
        }
        if (!string.IsNullOrWhiteSpace(request.Account))
        {
            var prefijo = request.Account.Trim();
            var cuentas = await db.ChartOfAccounts.AsNoTracking().Where(a => a.Code.StartsWith(prefijo)).Select(a => a.Id).ToListAsync(ct);
            lineas = lineas.Where(x => x.Linea.AccountId != null && cuentas.Contains(x.Linea.AccountId.Value));
            descripcion.Add($"cuenta {prefijo}");
        }
        var leidas = await lineas.OrderBy(x => x.Nota.ValueDate).ThenBy(x => x.Nota.Id).ThenBy(x => x.Linea.Ordinal).ToListAsync(ct);

        // Los nombres: personas (y terceros), oficinas, motivos, cuentas contables, conceptos varios y usuarios.
        var personaIds = leidas.Select(x => x.Linea.PersonId).Concat(leidas.Where(x => x.Linea.ThirdPartyPersonId is not null)
            .Select(x => x.Linea.ThirdPartyPersonId!.Value)).Distinct().ToList();
        var personasLeidas = personaIds.Count == 0
            ? []
            : await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => personaIds.Contains(p.Id))
                .Select(p => new { p.Id, p.TaxId, p.BusinessName, p.FirstName, p.OtherNames, p.LastName, p.SecondLastName }).ToListAsync(ct);
        var porPersona = personasLeidas.ToDictionary(p => p.Id,
            p => (Documento: p.TaxId, Nombre: CargaDeLaNota.NombreDePersona(p.BusinessName, p.FirstName, p.OtherNames, p.LastName, p.SecondLastName)));
        var sucursalIds = leidas.Select(x => x.Nota.BranchId).Distinct().ToList();
        var sucursales = await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => sucursalIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var motivoIds = leidas.Where(x => x.Nota.ReasonId is not null).Select(x => x.Nota.ReasonId!.Value).Distinct().ToList();
        var motivos = await db.AdjustmentReasons.AsNoTracking().IgnoreQueryFilters().Where(r => motivoIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => $"{r.Code} · {r.Name}", ct);
        var cuentaIds = leidas.Where(x => x.Linea.AccountId is not null).Select(x => x.Linea.AccountId!.Value).Distinct().ToList();
        var cuentasContables = await db.ChartOfAccounts.AsNoTracking().Where(a => cuentaIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => $"{a.Code} · {a.Name}", ct);
        var conceptoIds = leidas.Where(x => x.Linea.MiscConceptId is not null).Select(x => x.Linea.MiscConceptId!.Value).Distinct().ToList();
        var conceptos = await db.MiscConcepts.AsNoTracking().IgnoreQueryFilters().Where(m => conceptoIds.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => $"{m.Code} · {m.Name}", ct);
        var usuarios = await ReferenciasDeGobierno.UsuariosAsync(db,
            leidas.Select(x => (int?)x.Nota.PreparedByUserId).Concat(leidas.Select(x => x.Nota.ApprovedByUserId)), ct);
        string Usuario(int? id) => ReferenciasDeGobierno.Usuario(usuarios, id)?.Name ?? string.Empty;

        var filas = new List<FilaExportable>(leidas.Count);
        decimal debitos = 0m, creditos = 0m;
        var notasContadas = new HashSet<int>();
        foreach (var x in leidas)
        {
            var (l, n) = (x.Linea, x.Nota);
            notasContadas.Add(n.Id);
            var anulada = n.Status == AdjustmentNoteStatus.Voided;
            var debito = ContenidoDeLaNota.EsDebito(l);
            if (!anulada)
            {
                if (debito) debitos += l.Amount;
                else creditos += l.Amount;
            }
            var persona = porPersona.GetValueOrDefault(l.PersonId);
            filas.Add(new FilaExportable(
            [
                n.ValueDate, n.Number, anulada ? Anulada : Aplicada, n.ReasonId is { } m ? motivos.GetValueOrDefault(m, string.Empty) : string.Empty,
                n.Description, sucursales.GetValueOrDefault(n.BranchId, string.Empty), persona.Documento ?? string.Empty, persona.Nombre ?? string.Empty,
                ContenidoDeLaNota.NombreDeClase(l.Kind), ContenidoDeLaNota.NombreDeOperacion(l.Kind, l.Operation),
                Producto(l.ProductNumber, l.Kind == AdjustmentLineKind.Invoice ? l.CrossDocument : null,
                    l.MiscConceptId is { } k ? conceptos.GetValueOrDefault(k) : null),
                l.AccountId is { } a ? cuentasContables.GetValueOrDefault(a, string.Empty) : string.Empty,
                l.ThirdPartyPersonId is { } t && porPersona.TryGetValue(t, out var tercero) ? $"{tercero.Documento} · {tercero.Nombre}" : string.Empty,
                debito ? l.Amount : null, debito ? null : l.Amount, l.Detail ?? string.Empty, l.ReceiptNumber ?? string.Empty, n.VoucherNumber ?? string.Empty,
                Usuario(n.PreparedByUserId), n.ApprovedByName ?? Usuario(n.ApprovedByUserId), n.PublicId.ToString(),
            ], Resaltada: anulada));
        }

        var totales = new FilaExportable(["Total", null, null, null, null, null, null, null, null, null, null, null, null, debitos, creditos, null, null, null,
            null, null, null]);
        var notasDelInforme = new List<string>
        {
            "Una fila por línea de las notas aplicadas o anuladas con fecha valor en el rango. El lado es el contable desde la nota: abonar un crédito, una "
            + "cuenta, una factura o un concepto y crear un saldo a favor o un anticipo van al crédito; usarlos, al débito; las cuentas contables, donde digan.",
            "Cada persona cuadra en su nota: sus débitos igualan sus créditos. Los totales no cuentan las notas anuladas, que salen resaltadas.",
            "Producto: el crédito o la cuenta, la factura o el concepto vario de la línea. Recibo: el recibo sin caja de la persona en la nota. Comprobante: el del "
            + "módulo de ajustes con las cuentas contables y el puente.",
        };
        var filtrosEnTexto = descripcion.Count == 0 ? string.Empty : $" · {string.Join(" · ", descripcion)}";
        return Result.Success(new TablaExportable("Ajustes de cartera",
            $"Del {desde:yyyy-MM-dd} al {hasta:yyyy-MM-dd} · {notasContadas.Count} notas · {filas.Count} líneas{filtrosEnTexto}",
            Columnas, filas, filas.Count == 0 ? null : totales, notasDelInforme));
    }

    /// <summary>El producto de la línea: el número del crédito o la cuenta y el concepto vario o, si no hay ninguno, la factura (su documento cruce).</summary>
    public static string Producto(string? numeroDelProducto, string? documentoCruce, string? concepto)
    {
        var partes = new[] { numeroDelProducto, concepto }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()).ToList();
        if (partes.Count == 0 && !string.IsNullOrWhiteSpace(documentoCruce)) partes.Add(documentoCruce.Trim());
        return string.Join(" · ", partes);
    }
}
