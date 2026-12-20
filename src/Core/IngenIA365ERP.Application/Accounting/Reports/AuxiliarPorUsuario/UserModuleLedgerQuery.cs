using FluentValidation;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Impresos;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Core.People.Services;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;
using A = IngenIA365ERP.Domain.Accounting.AuxiliarPorUsuario;

namespace IngenIA365ERP.Application.Accounting.Reports.AuxiliarPorUsuario;

/// <summary>
/// Feature 037: lo propio del «Auxiliar por usuario y módulo», encima de los filtros comunes (<see cref="FiltrosDeInforme"/>: fechas,
/// cuenta desde/hasta, oficina, tercero y tipo de comprobante). Las listas llegan separadas por coma, como en la dirección. (nuevo)
/// </summary>
public sealed record FiltrosDelAuxiliar
{
    public required FiltrosDeInforme Comunes { get; init; }
    /// <summary>Códigos de cuenta exactos (además del rango): «11050501,11050502».</summary>
    public string? Accounts { get; init; }
    /// <summary>Quien registró, tal como quedó guardado en el comprobante (lo que devuelve <c>options</c>).</summary>
    public string? Users { get; init; }
    /// <summary>Códigos de módulo (<see cref="ModuloContable"/>).</summary>
    public string? Modules { get; init; }
    /// <summary><c>include</c> (de fábrica) o <c>exclude</c>: «fuera de Recaudo y Comercial» es <c>modules=REC,INV&amp;modulesMode=exclude</c>.</summary>
    public string? ModulesMode { get; init; }
    /// <summary>Hasta tres de <see cref="A.Agrupamientos"/>, en orden; vacío = cuenta y módulo.</summary>
    public string? GroupBy { get; init; }
    public string? Detail { get; init; }
    /// <summary>Las columnas opcionales del detalle; nulo = las de por defecto, vacío = ninguna.</summary>
    public string? Columns { get; init; }
    public bool Summaries { get; init; }

    public IReadOnlyList<string> Agrupamientos => A.Partes(GroupBy) is { Count: > 0 } g ? g : [A.PorCuenta, A.PorModulo];
    public string Detalle => string.IsNullOrWhiteSpace(Detail) ? A.Resumen : Detail.Trim();
    public IReadOnlyList<string> Usuarios => A.Partes(Users);
    public IReadOnlyList<string> Modulos => A.Partes(Modules).Select(m => m.ToUpperInvariant()).ToList();
    public bool ExcluyeModulos => string.Equals(ModulesMode?.Trim(), A.Excluir, StringComparison.OrdinalIgnoreCase);
    public IReadOnlyList<string> Cuentas => A.Partes(Accounts);

    /// <summary>Si algún filtro recorta los movimientos de la cuenta: con él el saldo de la cuenta ya no sale de lo que se ve.</summary>
    public bool FiltraMovimientos => Usuarios.Count > 0 || Modulos.Count > 0 || Comunes.Person is not null || !string.IsNullOrWhiteSpace(Comunes.VoucherType);
}

/// <summary>Feature 037: el «Auxiliar por usuario y módulo» (<c>GET /api/reports/accounting/user-module-ledger</c>). (nuevo)</summary>
public sealed record UserModuleLedgerQuery(FiltrosDelAuxiliar Filtros) : IRequest<Result<TablaExportable>>;

public sealed class UserModuleLedgerQueryValidator : AbstractValidator<UserModuleLedgerQuery>
{
    private static readonly string[] Formatos = ["json", "xlsx", "pdf", "docx"];

    public UserModuleLedgerQueryValidator()
    {
        RuleFor(x => x.Filtros).NotNull();
        RuleFor(x => x.Filtros.Comunes.Format).Must(f => Formatos.Contains(f!.Trim().ToLowerInvariant()))
            .When(x => !string.IsNullOrWhiteSpace(x.Filtros.Comunes.Format)).WithMessage("El formato debe ser json, xlsx, pdf o docx.");
        RuleFor(x => x.Filtros.GroupBy).Must(g => A.Partes(g).All(A.EsAgrupamiento))
            .WithMessage("Los agrupamientos son: " + string.Join(", ", A.Agrupamientos.Select(a => a.Codigo)) + ".");
        RuleFor(x => x.Filtros.GroupBy).Must(g => A.Partes(g).Count <= A.MaximoDeAgrupamientos)
            .WithMessage($"Se agrupa hasta por {A.MaximoDeAgrupamientos} niveles.");
        RuleFor(x => x.Filtros.Detail).Must(d => string.IsNullOrWhiteSpace(d) || A.EsDetalle(d.Trim()))
            .WithMessage("El detalle es summary, voucher o line.");
        RuleFor(x => x.Filtros.Columns).Must(c => c?.Trim() == A.Ninguna || A.Partes(c).All(A.EsColumna))
            .WithMessage("Las columnas son: " + string.Join(", ", A.Columnas.Select(a => a.Codigo)) + ".");
        RuleFor(x => x.Filtros.Modules).Must(m => A.Partes(m).All(c => ModuloContable.EsValido(c.ToUpperInvariant())))
            .WithMessage("Los módulos son: " + string.Join(", ", ModuloContable.Codigos) + ".");
        RuleFor(x => x.Filtros.ModulesMode).Must(m => string.IsNullOrWhiteSpace(m) || m.Trim() is A.Incluir or A.Excluir)
            .WithMessage("El modo de los módulos es include o exclude.");
        RuleFor(x => x.Filtros.Accounts).Must(c => A.Partes(c).Count <= 50).WithMessage("Se eligen hasta 50 cuentas sueltas.");
        RuleFor(x => x.Filtros.Users).Must(u => A.Partes(u).Count <= 50).WithMessage("Se eligen hasta 50 usuarios.");
    }
}

public sealed class UserModuleLedgerQueryHandler(
    IApplicationDbContext db, IUserBranchScope alcance, IDateTimeService clock, ICurrentUserService user,
    AccountingAuditEmitter audit, UsuarioEnImpresos usuarios, IngenIA365ERP.Application.Common.Identidad.ClavesDeUsuario claves) : IRequestHandler<UserModuleLedgerQuery, Result<TablaExportable>>
{
    public const string Vista = "user-module-ledger";
    public const string Titulo = "Auxiliar por usuario y módulo";
    public const string Ubicacion = "Contabilidad › Informes › Auxiliar por usuario y módulo";

    /// <summary>Lo más de detalle que se pinta en pantalla; los archivos llevan todo.</summary>
    public const int TopeEnPantalla = 5000;

    public async Task<Result<TablaExportable>> Handle(UserModuleLedgerQuery request, CancellationToken ct)
    {
        var f = request.Filtros;
        var hoy = clock.HoyLocal;
        var meses = await RangoDelAuxiliar.MesesAsync(db, ct);
        if (f.Comunes.Hasta(hoy) >= f.Comunes.Desde(hoy).AddMonths(meses)) return Result.Failure<TablaExportable>(RangoDelAuxiliar.Error(meses));

        // El contexto de la cuenta: sin tercero ni tipo, que son filtros de movimiento (el saldo es de la cuenta).
        var deLaCuenta = f.Comunes with { Person = null, VoucherType = null, Origin = null, User = null, AccountPublicId = null, NiifItem = null };
        var preparado = await MovimientosContables.PrepararAsync(db, alcance, clock, deLaCuenta, ct, rangoMaximoEnAnios: 6);
        if (preparado.IsFailure) return Result.Failure<TablaExportable>(preparado.Error);
        var cCuenta = preparado.Value;
        var preparadoMov = await MovimientosContables.PrepararAsync(db, alcance, clock, f.Comunes with { Origin = null, User = null }, ct, rangoMaximoEnAnios: 6);
        if (preparadoMov.IsFailure) return Result.Failure<TablaExportable>(preparadoMov.Error);
        var cMov = preparadoMov.Value;

        var cuentasSueltas = f.Cuentas.ToList();
        IQueryable<Domain.Entities.Accounting.Transactions.JournalEntry> ConCuentas(IQueryable<Domain.Entities.Accounting.Transactions.JournalEntry> q) =>
            cuentasSueltas.Count == 0 ? q : q.Where(e => cuentasSueltas.Contains(e.Account!.Code));

        // 1) Saldos y movimiento total de cada cuenta (sin filtros de movimiento).
        var baseCuenta = ConCuentas(MovimientosContables.Base(db, cCuenta));
        var iniciales = await MovimientosContables.Iniciales(baseCuenta, cCuenta)
            .GroupBy(e => e.AccountId).Select(g => new { g.Key, D = g.Sum(e => e.Debit), C = g.Sum(e => e.Credit) }).ToListAsync(ct);
        var delRango = await MovimientosContables.DelRango(baseCuenta, cCuenta)
            .GroupBy(e => e.AccountId).Select(g => new { g.Key, D = g.Sum(e => e.Debit), C = g.Sum(e => e.Credit) }).ToListAsync(ct);
        var ids = iniciales.Select(i => i.Key).Concat(delRango.Select(r => r.Key)).Distinct().ToList();
        var plan = await db.ChartOfAccounts.AsNoTracking().Where(a => ids.Contains(a.Id))
            .Select(a => new { a.Id, a.Code, a.Name, a.Nature }).ToListAsync(ct);
        var cuentas = plan.Select(a =>
        {
            var ini = iniciales.FirstOrDefault(i => i.Key == a.Id);
            var ran = delRango.FirstOrDefault(r => r.Key == a.Id);
            var deb = a.Nature == AccountNature.Debit;
            var saldo = ini is null ? 0m : deb ? ini.D - ini.C : ini.C - ini.D;
            return new CuentaDelAuxiliar(a.Code, a.Name, deb, saldo, ran?.D ?? 0m, ran?.C ?? 0m);
        }).OrderBy(c => c.Codigo, StringComparer.Ordinal).ToList();

        // 2) Los movimientos del rango con todos los filtros.
        var q = MovimientosContables.DelRango(ConCuentas(MovimientosContables.Base(db, cMov)), cMov);
        var modulos = f.Modulos.ToList();
        if (modulos.Count > 0)
            q = f.ExcluyeModulos ? q.Where(e => !modulos.Contains(e.Document!.OriginModule)) : q.Where(e => modulos.Contains(e.Document!.OriginModule));
        // El usuario elegido se busca por todas sus formas guardadas (correo, usuario del documento y el nombre que guardaban los comprobantes de
        // otros módulos hasta el 2026-12-20): una persona es una sola aunque su texto varíe.
        if (f.Usuarios.Count > 0)
        {
            var formas = await claves.FormasGuardadasAsync(f.Usuarios, ct);
            q = q.Where(e => formas.Contains(e.Document!.RegisteredBy.ToLower()));
        }

        var exporta = f.Comunes.EsExportacion;
        var leidos = await q.OrderBy(e => e.Date).ThenBy(e => e.DocumentId).ThenBy(e => e.Id)
            .Select(e => new
            {
                e.Id, Cuenta = e.Account!.Code, e.Date, e.DocumentId, Comprobante = e.Document!.PublicId, Tipo = e.Document.VoucherType!.Code,
                TipoNombre = e.Document.VoucherType.Name, e.Document.Number, Modulo = e.Document.OriginModule, Usuario = e.Document.RegisteredBy,
                PersonaNombre = e.Person == null ? null : PersonFactory.NombreVisible(e.Person.FirstName, e.Person.OtherNames, e.Person.LastName, e.Person.SecondLastName, e.Person.BusinessName),
                PersonaDoc = e.Person == null ? null : e.Person.TaxId,
                DescDoc = e.Document.Description, DescLinea = e.Description,
                CruceTipo = e.CrossDocumentType == null ? null : e.CrossDocumentType.Code, e.CrossDocumentNumber,
                Centro = e.CostCenter == null ? null : e.CostCenter.Name, Oficina = e.Branch == null ? null : e.Branch.Name,
                e.Document.CreatedAt, e.Debit, e.Credit,
            })
            .ToListAsync(ct);

        var movimientos = leidos.Select(m => new MovimientoDelAuxiliar
        {
            Cuenta = m.Cuenta, Fecha = m.Date, Documento = m.DocumentId, ComprobantePublicId = m.Comprobante, Tipo = m.Tipo, TipoNombre = m.TipoNombre,
            Numero = m.Number, Modulo = m.Modulo, Usuario = m.Usuario ?? string.Empty,
            Tercero = m.PersonaNombre is null ? null : $"{m.PersonaNombre} ({m.PersonaDoc})",
            DescripcionDelComprobante = m.DescDoc, DescripcionDeLaLinea = m.DescLinea,
            DocumentoCruce = m.CruceTipo is null ? null : $"{m.CruceTipo} {m.CrossDocumentNumber}".Trim(),
            CentroDeCosto = m.Centro, Oficina = m.Oficina,
            RegistradoEl = m.CreatedAt == default ? null : new DateTimeOffset(DateTime.SpecifyKind(m.CreatedAt, DateTimeKind.Utc)).ToOffset(clock.AhoraLocal.Offset),
            Orden = m.Id, Debito = m.Debit, Credito = m.Credit,
        }).ToList();

        // Con filtro, sólo las cuentas que el filtro tocó (y su referencia); sin él, todas las del rango y las que tienen saldo.
        var tocadas = movimientos.Select(m => m.Cuenta).ToHashSet(StringComparer.Ordinal);
        if (f.FiltraMovimientos) cuentas = cuentas.Where(c => tocadas.Contains(c.Codigo)).ToList();

        // Se agrupa por usuario, no por texto: cada texto guardado pasa a la clave de su usuario antes de armar.
        var deUsuario = await claves.ResolverAsync(movimientos.Select(m => m.Usuario), ct);
        movimientos = movimientos.Select(m => deUsuario.TryGetValue(m.Usuario, out var u) ? m with { Usuario = u.Clave } : m).ToList();
        var formato = await usuarios.FormateadorAsync(movimientos.Select(m => m.Usuario).Concat(f.Usuarios), ct);
        var armado = ArmadorDelAuxiliar.Armar(movimientos, cuentas, new OpcionesDelArmador(
            f.Agrupamientos, f.Detalle, A.NormalizarColumnas(f.Columns), f.FiltraMovimientos, f.Summaries,
            u => formato.TextoONada(u) is { Length: > 0 } t ? t : u, ModuloContable.Nombre, exporta ? 0 : TopeEnPantalla));

        var notas = new List<string>(await EncabezadoDeInforme.NotasAsync(db, user, clock, f.Comunes with { Person = null, VoucherType = null }, cMov.PeriodoTexto, cMov, ct));
        notas[2] = "Filtros: " + Filtros(f, cMov, u => formato.TextoONada(u) is { Length: > 0 } t ? t : u);
        notas[^1] = "Neto = débitos − créditos. Los saldos son de la cuenta (todos los usuarios y módulos), con el signo de su naturaleza.";
        if (armado.Recortado) notas.Insert(0, $"En pantalla se ven los primeros {TopeEnPantalla:N0} renglones de detalle. Exporte a Excel o PDF para verlo completo.");
        notas.Add("El usuario es quien registró el comprobante (en Recaudo y Comercial, el cajero). El módulo es el que lo originó.");

        var encabezado = new List<DatoDeEncabezado>
        {
            new("Período", cMov.PeriodoTexto),
            new("Agrupado por", string.Join(" › ", f.Agrupamientos.Select(A.NombreDeAgrupamiento))),
            new("Detalle", A.Detalles.First(d => d.Codigo == f.Detalle).Nombre),
        };
        encabezado.AddRange(armado.Cifras);

        var tabla = new TablaExportable(Titulo, cMov.PeriodoTexto, armado.Columnas, armado.Filas, armado.Totales, notas)
        {
            Encabezado = encabezado,
            Bloques = armado.Bloques,
            Membrete = await MembreteAsync(ct),
            Ubicacion = Ubicacion,
            GeneradoEl = clock.AhoraLocal,
            Horizontal = f.Detalle != A.Resumen,
        };

        if (exporta) await audit.EmitirExportacionAsync(Vista, f, f.Comunes.FormatoNormalizado, armado.Filas.Count, ct);
        return Result.Success(tabla);
    }

    private static string Filtros(FiltrosDelAuxiliar f, MovimientosContables.Contexto c, Func<string, string> nombre)
    {
        var partes = new List<string>();
        var comunes = EncabezadoDeInforme.Filtros(f.Comunes with { Origin = null, User = null }, c);
        if (comunes != "ninguno") partes.Add(comunes);
        if (f.Cuentas.Count > 0) partes.Add("cuentas " + string.Join(", ", f.Cuentas));
        if (f.Usuarios.Count > 0) partes.Add("usuarios " + string.Join(", ", f.Usuarios.Select(nombre)));
        if (f.Modulos.Count > 0) partes.Add((f.ExcluyeModulos ? "fuera de " : "módulos ") + string.Join(", ", f.Modulos.Select(ModuloContable.Nombre)));
        return partes.Count == 0 ? "ninguno" : string.Join("; ", partes);
    }

    private async Task<MembreteDeInforme?> MembreteAsync(CancellationToken ct)
    {
        var empresa = await db.Companies.AsNoTracking().Where(c => !c.IsDeleted).OrderBy(c => c.Id)
            .Select(c => new { c.Name, c.TaxId, c.TaxIdCheckDigit }).FirstOrDefaultAsync(ct);
        if (empresa is null || string.IsNullOrWhiteSpace(empresa.Name)) return null;
        return new MembreteDeInforme(empresa.Name.Trim(),
            IngenIA365ERP.Application.Inventory.Reports.DailySalesReportQueryHandler.NitConPuntos(empresa.TaxId, empresa.TaxIdCheckDigit));
    }
}

/// <summary>
/// Feature 037: el tope del rango del auxiliar, por cooperativa (<c>Accounting.UserModuleLedger.MaxRangeMonths</c>, 12 de fábrica, de 1 a
/// 60). Se cambia en Parámetros del sistema; su fila la crea el sembrador paramétrico. Un valor que no se lee vale el de fábrica. (nuevo)
/// </summary>
public static class RangoDelAuxiliar
{
    public const string Clave = "Accounting.UserModuleLedger.MaxRangeMonths";
    public const int DeFabrica = 12;
    public const int Minimo = 1;
    public const int Maximo = 60;

    public static async Task<int> MesesAsync(IApplicationDbContext db, CancellationToken ct)
    {
        var valor = await db.SystemSettings.AsNoTracking().Where(s => s.SettingKey == Clave).Select(s => s.SettingValue).FirstOrDefaultAsync(ct);
        return Leer(valor);
    }

    public static int Leer(string? valor) =>
        int.TryParse(valor?.Trim(), out var n) && n is >= Minimo and <= Maximo ? n : DeFabrica;

    public static Error Error(int meses) => new(MovimientosContables.RangoDemasiadoLargoCodigo,
        meses == 1 ? "En este informe el rango no puede superar un mes." : $"En este informe el rango no puede superar {meses} meses.");
}
