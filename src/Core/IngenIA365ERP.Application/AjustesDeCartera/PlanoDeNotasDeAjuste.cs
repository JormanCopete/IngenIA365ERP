using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Personas;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Domain.Common.Identidad;
using IngenIA365ERP.Domain.Enums.Adjustments;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>
/// El plano de las notas de ajuste de cartera (feature 035, T020; pedido del dueño: «cargar desde un plano en Excel con todas sus condiciones»). Un archivo por
/// nota en borrador: la columna «nota» dice cuál; cada fila es una línea de la grilla. Aplicarlo <b>reemplaza las líneas del borrador</b> con las mismas
/// conversiones que la grilla (<see cref="NotasDeAjuste.ResolverAsync"/>); la nota queda sin revisión y la revisión de siempre la valida entera. Revisar el
/// archivo no guarda nada. (nuevo)
/// </summary>
public static class PlantillaDeNotasDeAjuste
{
    public const string Clave = "lending.adjustments";
    public const string Nombre = "Notas de ajuste de cartera";

    public static class C
    {
        public const string Nota = "nota";
        public const string Persona = "persona";
        public const string Clase = "clase";
        public const string Operacion = "operacion";
        public const string Valor = "valor";
        public const string Producto = "producto";
        public const string Concepto = "concepto";
        public const string Modalidad = "modalidad";
        public const string CuentaContable = "cuentaContable";
        public const string Tercero = "tercero";
        public const string CentroDeCosto = "centroDeCosto";
        public const string Sucursal = "sucursal";
        public const string DocumentoCruce = "documentoCruce";
        /// <summary>2026-12-09 (entrega E): el tipo del documento cruce; opcional, vacío = OT. (nuevo)</summary>
        public const string TipoDeCruce = "tipoDeCruce";
        public const string Detalle = "detalle";
    }

    /// <summary>Las clases de línea como se escriben en el plano.</summary>
    public static readonly IReadOnlyDictionary<string, AdjustmentLineKind> Clases = new Dictionary<string, AdjustmentLineKind>(StringComparer.OrdinalIgnoreCase)
    {
        ["Credito"] = AdjustmentLineKind.Loan,
        ["Cuenta"] = AdjustmentLineKind.Account,
        ["SaldoAFavor"] = AdjustmentLineKind.CreditBalance,
        ["Anticipo"] = AdjustmentLineKind.Advance,
        ["Factura"] = AdjustmentLineKind.Invoice,
        ["ConceptoVario"] = AdjustmentLineKind.MiscConcept,
        ["CuentaContable"] = AdjustmentLineKind.LedgerAccount,
    };

    /// <summary>Las operaciones como se escriben en el plano.</summary>
    public static readonly IReadOnlyDictionary<string, AdjustmentOperation> Operaciones = new Dictionary<string, AdjustmentOperation>(StringComparer.OrdinalIgnoreCase)
    {
        ["Abonar"] = AdjustmentOperation.Pay,
        ["Consignar"] = AdjustmentOperation.Pay,
        ["Pagar"] = AdjustmentOperation.Pay,
        ["Crear"] = AdjustmentOperation.Create,
        ["Usar"] = AdjustmentOperation.Use,
        ["Bajar"] = AdjustmentOperation.Withdraw,
        ["Debito"] = AdjustmentOperation.Debit,
        ["Credito"] = AdjustmentOperation.Credit,
    };

    /// <summary>Las modalidades de abono a un crédito como se escriben en el plano (vacío = valor libre).</summary>
    public static readonly IReadOnlyDictionary<string, ModalidadDePago> ModalidadesDeCredito = new Dictionary<string, ModalidadDePago>(StringComparer.OrdinalIgnoreCase)
    {
        ["ValorLibre"] = ModalidadDePago.FreeAmount,
        ["Vencido"] = ModalidadDePago.PastDue,
        ["CuotaDelCiclo"] = ModalidadDePago.CycleInstallment,
        ["Anticipo"] = ModalidadDePago.Advance,
        ["AbonoACapital"] = ModalidadDePago.ExtraordinaryPrincipal,
        ["Cancelacion"] = ModalidadDePago.FullPayoff,
    };

    /// <summary>Las modalidades de consignación a una cuenta como se escriben en el plano (vacío = libre).</summary>
    public static readonly IReadOnlyDictionary<string, ModalidadDeConsignacion> ModalidadesDeCuenta =
        new Dictionary<string, ModalidadDeConsignacion>(StringComparer.OrdinalIgnoreCase)
        {
            ["Libre"] = ModalidadDeConsignacion.Free,
            ["Cuotas"] = ModalidadDeConsignacion.Installments,
        };

    public static DefinicionDePlantilla Definicion { get; } = new(Clave, Nombre, ModuloDeAuditoria.Lending,
    [
        new HojaDePlantilla("Datos",
        [
            new(C.Nota, TipoDeValor.Texto, Obligatoria: true, Largo: 20,
                Reglas: "número de la nota de ajuste (AJ-…) en borrador; todo el archivo es de una sola nota y reemplaza todas sus líneas", Ejemplo: "AJ-000001"),
            new(C.Persona, TipoDeValor.Persona, Obligatoria: true, Largo: 20,
                Reglas: "documento del asociado o tercero dueño del producto, sin puntos ni dígito de verificación; debe existir en Maestros › Personas (el plano no crea personas)",
                Ejemplo: "1010101010"),
            new(C.Clase, TipoDeValor.Enumeracion, Obligatoria: true,
                Reglas: "Credito, Cuenta (aportes o ahorro), SaldoAFavor, Anticipo (de un concepto), Factura (a crédito), ConceptoVario o CuentaContable",
                Ejemplo: "Credito"),
            new(C.Operacion, TipoDeValor.Enumeracion, Obligatoria: true,
                Reglas: "Credito, Factura y ConceptoVario: Abonar; Cuenta: Consignar; SaldoAFavor y Anticipo: Crear o Usar; CuentaContable: Debito o Credito",
                Ejemplo: "Abonar"),
            new(C.Valor, TipoDeValor.Monto, Obligatoria: true, Reglas: "mayor que cero, hasta dos decimales; cada persona cuadra: sus débitos igualan sus créditos (con «Ajustes.CrucesEntrePersonas» en «Sí», basta que cuadre la nota)",
                Ejemplo: "150000,00"),
            new(C.Producto, TipoDeValor.Texto, Largo: 40,
                Reglas: "Credito: número del crédito; Cuenta: número de la cuenta; Factura: número de la factura; vacío en las demás clases", Ejemplo: "CR-000123"),
            new(C.Concepto, TipoDeValor.Codigo, Largo: 20,
                Reglas: "ConceptoVario y Anticipo: código del concepto vario de Recaudo; vacío en las demás", Ejemplo: ""),
            new(C.Modalidad, TipoDeValor.Enumeracion,
                Reglas: "Credito: ValorLibre (vacío), Vencido, CuotaDelCiclo, Anticipo, AbonoACapital o Cancelacion; Cuenta: Libre (vacío) o Cuotas", Ejemplo: ""),
            new(C.CuentaContable, TipoDeValor.CuentaContable, Largo: 20,
                Reglas: "CuentaContable: código de una cuenta de movimiento, activa y habilitada para «Ajustes de cartera»; vacío = la que propone el motivo de la nota",
                Ejemplo: ""),
            new(C.Tercero, TipoDeValor.Persona, Largo: 20,
                Reglas: "CuentaContable: documento del tercero de la línea contable si no es la persona de la fila", Ejemplo: ""),
            new(C.CentroDeCosto, TipoDeValor.CentroDeCosto, Largo: 120, Reglas: "CuentaContable: código o nombre del centro de costo si la cuenta lo exige", Ejemplo: ""),
            new(C.Sucursal, TipoDeValor.Sucursal, Largo: 120, Reglas: "CuentaContable: código o nombre de la agencia; vacío = la oficina de la nota", Ejemplo: ""),
            new(C.DocumentoCruce, TipoDeValor.Texto, Largo: 40, Reglas: "CuentaContable: documento cruce si la cuenta lo exige", Ejemplo: ""),
            new(C.TipoDeCruce, TipoDeValor.Codigo, Largo: 10,
                Reglas: "CuentaContable: código del tipo de documento cruce de Contabilidad (FV, CC…); vacío = OT", Ejemplo: ""),
            new(C.Detalle, TipoDeValor.Texto, Largo: 200, Reglas: "texto libre de la línea", Ejemplo: "Abono por cruce de aportes"),
        ]),
    ]);

    /// <summary>Los pasos para cargar el plano: los muestra la ventana «Cargar desde plano» y la guía en PDF.</summary>
    public static IReadOnlyList<string> Pasos { get; } =
    [
        "Cree la nota en Cartera › Notas de ajuste con su fecha valor, oficina, motivo y descripción, y copie su número (AJ-…).",
        "Descargue la plantilla desde la ventana «Cargar desde plano». Llene una fila por línea en la hoja «Datos»; la hoja de instrucciones dice qué admite cada columna.",
        "En «nota» escriba el número de la nota en todas las filas: un archivo es de una sola nota y reemplaza todas sus líneas.",
        "Cada persona debe cuadrar (con «Ajustes.CrucesEntrePersonas» en «Sí», basta que cuadre la nota): lo que abona a sus créditos, cuentas, facturas y conceptos, más los saldos a favor y anticipos que crea, iguala lo que usa de saldos a favor y anticipos más las cuentas contables que van al débito.",
        "Suba el archivo y pulse «Revisar archivo»: no guarda nada y lista los errores por fila y columna. Corríjalos en el Excel y vuelva a revisarlo.",
        "Sin errores, pulse «Cargar en la nota»: las filas llenan la grilla de la nota.",
        "En la nota pulse «Revisar»: se aplican todas las reglas (saldos, cuadre, parámetros, matriz contable y una simulación de los recibos). Sin bloqueos, envíela a aprobar.",
        "Quien aprueba la ve tal como se revisó; al aprobarla se aplica entera o no se aplica nada.",
    ];

    /// <summary>La guía del plano: los pasos y las columnas (la ventana la muestra y <c>GET …/plano/guide.pdf</c> la imprime).</summary>
    public static GuiaDePlantillaDto Guia { get; } = GuiaDePlantilla.Armar(Definicion, Pasos);
}

/// <summary><c>POST /api/lending/adjustments/plano/import?mode=review|apply</c> (<c>Lending.Adjustments.Import</c>): el plano de una nota en borrador. (nuevo)</summary>
public sealed record ImportAdjustmentNoteLinesCommand(ModoDeImportacion? Mode, ArchivoDeImportacion File, string Reason = "")
    : IRequest<Result<ImportResultDto>>, IComandoDeImportacion, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ImportAdjustmentNoteLinesCommandHandler(
    IApplicationDbContext db,
    EjecutorDeImportacion ejecutor,
    NotasDeAjuste notas,
    IActorActual actorActual,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj) : IRequestHandler<ImportAdjustmentNoteLinesCommand, Result<ImportResultDto>>
{
    private static class C
    {
        public const string Nota = PlantillaDeNotasDeAjuste.C.Nota;
        public const string Persona = PlantillaDeNotasDeAjuste.C.Persona;
        public const string Clase = PlantillaDeNotasDeAjuste.C.Clase;
        public const string Operacion = PlantillaDeNotasDeAjuste.C.Operacion;
        public const string Valor = PlantillaDeNotasDeAjuste.C.Valor;
        public const string Producto = PlantillaDeNotasDeAjuste.C.Producto;
        public const string Concepto = PlantillaDeNotasDeAjuste.C.Concepto;
        public const string Modalidad = PlantillaDeNotasDeAjuste.C.Modalidad;
        public const string CuentaContable = PlantillaDeNotasDeAjuste.C.CuentaContable;
        public const string Tercero = PlantillaDeNotasDeAjuste.C.Tercero;
        public const string CentroDeCosto = PlantillaDeNotasDeAjuste.C.CentroDeCosto;
        public const string Sucursal = PlantillaDeNotasDeAjuste.C.Sucursal;
        public const string DocumentoCruce = PlantillaDeNotasDeAjuste.C.DocumentoCruce;
        public const string TipoDeCruce = PlantillaDeNotasDeAjuste.C.TipoDeCruce;
        public const string Detalle = PlantillaDeNotasDeAjuste.C.Detalle;
    }

    /// <summary>La columna del plano de cada campo que dice <see cref="NotasDeAjuste.ResolverAsync"/>.</summary>
    private static readonly IReadOnlyDictionary<string, string> ColumnaDelCampo = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["person"] = C.Persona, ["kind"] = C.Clase, ["operation"] = C.Operacion, ["amount"] = C.Valor, ["product"] = C.Producto,
        ["concept"] = C.Concepto, ["account"] = C.CuentaContable, ["thirdParty"] = C.Tercero, ["costCenter"] = C.CentroDeCosto, ["branch"] = C.Sucursal,
        ["crossDocumentType"] = C.TipoDeCruce,
    };

    public Task<Result<ImportResultDto>> Handle(ImportAdjustmentNoteLinesCommand request, CancellationToken ct) =>
        ejecutor.EjecutarAsync(PlantillaDeNotasDeAjuste.Definicion, request, (ctx, c) => ProcesarAsync(ctx, c), ct);

    private async Task ProcesarAsync(ContextoDeImportacion ctx, CancellationToken ct)
    {
        var filas = ctx.Datos.Filas;
        if (filas.Count == 0) return;
        var numeros = filas.Select(f => f.Crudo(C.Nota)).OfType<string>().Select(n => n.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToList();
        if (numeros.Count > 1)
        {
            foreach (var f in filas) f.Error(C.Nota, ImportErrors.CellFormat, $"El archivo mezcla notas ({string.Join(", ", numeros)}): suba un archivo por nota.");
            return;
        }
        var numero = numeros.FirstOrDefault();
        var nota = numero is null ? null : await db.AdjustmentNotes.FirstOrDefaultAsync(n => n.Number == numero && !n.IsDeleted, ct);
        var problema = nota switch
        {
            null => $"No hay una nota de ajuste «{numero}».",
            { EsBorrador: false } n => $"La nota {numero} está «{n.Status}»: el plano sólo se carga mientras está en borrador.",
            _ => null,
        };
        if (problema is not null || nota is null)
        {
            foreach (var f in filas) f.Error(C.Nota, ImportErrors.CellNotFound, problema ?? "La nota no existe.");
            return;
        }

        // Personas (dueña y tercero) por documento, por el resolutor de siempre.
        var documentos = filas.SelectMany(f => new[] { f.Crudo(C.Persona), f.Crudo(C.Tercero) }).OfType<string>().Select(d => d.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        documentos = documentos.Concat(documentos.Select(d => UsuarioDeDocumento.NormalizarNumero(d))).Distinct().ToList();
        var encontradas = await db.People.AsNoTracking().Where(p => documentos.Contains(p.TaxId) && !p.IsDeleted)
            .Select(p => new { p.PublicId, p.TaxId, p.Username }).ToListAsync(ct);
        var personas = ResolutorDePersonaPorDocumento.Indexar(encontradas, p => p.Username, p => p.TaxId);
        var centros = await db.CostCenters.AsNoTracking().Where(c => !c.IsDeleted).Select(c => new { c.PublicId, Code = c.LegacyCode, c.Name }).ToListAsync(ct);
        var sucursales = await db.Branches.AsNoTracking().Where(b => !b.IsDeleted).Select(b => new { b.PublicId, Code = b.LegacyCode, b.Name }).ToListAsync(ct);

        var entradas = new List<AdjustmentLineInput>();
        var filaDeEntrada = new List<FilaDeImportacion>();
        foreach (var fila in filas)
        {
            fila.Requerido(C.Persona);
            fila.Requerido(C.Clase);
            fila.Requerido(C.Operacion);
            fila.Requerido(C.Valor);
            var clase = fila.Enumeracion(C.Clase, PlantillaDeNotasDeAjuste.Clases);
            var operacion = fila.Enumeracion(C.Operacion, PlantillaDeNotasDeAjuste.Operaciones);
            var valor = fila.Monto(C.Valor);
            var producto = fila.Texto(C.Producto, 40);
            var concepto = fila.Codigo(C.Concepto, 20);
            var cuenta = fila.Texto(C.CuentaContable, 20);
            var cruce = fila.Texto(C.DocumentoCruce, 40);
            var tipoDeCruce = fila.Codigo(C.TipoDeCruce, 10)?.ToUpperInvariant();
            var detalle = fila.Texto(C.Detalle, 200);
            int? modalidadDeCredito = null, modalidadDeCuenta = null;
            if (clase == AdjustmentLineKind.Loan) modalidadDeCredito = (int?)fila.Enumeracion(C.Modalidad, PlantillaDeNotasDeAjuste.ModalidadesDeCredito);
            else if (clase == AdjustmentLineKind.Account) modalidadDeCuenta = (int?)fila.Enumeracion(C.Modalidad, PlantillaDeNotasDeAjuste.ModalidadesDeCuenta);
            else if (!fila.EstaVacia(C.Modalidad)) fila.Error(C.Modalidad, ImportErrors.CellFormat, "La modalidad sólo aplica a créditos y cuentas.");

            Guid? Persona(string columna)
            {
                var documento = fila.Texto(columna, 20);
                if (documento is null) return null;
                if (personas.TryGet(null, documento, out var encontrada, out var ambigua)) return encontrada.PublicId;
                fila.Error(columna, ambigua ? ResolutorDePersonaPorDocumento.CodigoAmbiguo : ImportErrors.CellNotFound, ambigua
                    ? $"Hay varias personas con el documento «{documento}» y el plano no trae el tipo de documento: no se puede saber a cuál corresponde."
                    : $"No hay una persona viva con documento «{documento}». Créela en Maestros › Personas: el plano no crea personas.");
                return null;
            }
            var persona = Persona(C.Persona);
            var tercero = Persona(C.Tercero);
            Guid? centro = null, sucursal = null;
            if (fila.Texto(C.CentroDeCosto, 120) is { } cc)
            {
                centro = (centros.FirstOrDefault(c => string.Equals(c.Code, cc, StringComparison.OrdinalIgnoreCase))
                    ?? centros.FirstOrDefault(c => string.Equals(c.Name, cc, StringComparison.OrdinalIgnoreCase)))?.PublicId;
                if (centro is null) fila.Error(C.CentroDeCosto, ImportErrors.CellNotFound, $"No hay un centro de costo «{cc}».");
            }
            if (fila.Texto(C.Sucursal, 120) is { } su)
            {
                sucursal = (sucursales.FirstOrDefault(b => string.Equals(b.Code, su, StringComparison.OrdinalIgnoreCase))
                    ?? sucursales.FirstOrDefault(b => string.Equals(b.Name, su, StringComparison.OrdinalIgnoreCase)))?.PublicId;
                if (sucursal is null) fila.Error(C.Sucursal, ImportErrors.CellNotFound, $"No hay una sucursal «{su}».");
            }
            if (fila.TieneErrores || persona is null || clase is null || operacion is null || valor is null) continue;

            entradas.Add(new AdjustmentLineInput(persona.Value, clase.Value, operacion.Value, valor.Value,
                ProductNumber: producto, MiscConceptCode: concepto, LoanModality: modalidadDeCredito, AccountModality: modalidadDeCuenta, AccountCode: cuenta,
                ThirdPartyPersonPublicId: tercero, CostCenterPublicId: centro, AccountBranchPublicId: sucursal, CrossDocument: cruce, Detail: detalle,
                CrossDocumentType: tipoDeCruce));
            filaDeEntrada.Add(fila);
        }
        if (ctx.HayErrores || entradas.Count == 0) return;

        // Las mismas conversiones que la grilla; sus errores vuelven a su fila y su columna.
        var resueltas = await notas.ResolverAsync(nota, entradas, ct);
        if (resueltas.IsFailure)
        {
            if (resueltas.Error is ErrorConDatos { Data: var datos } && ErroresDeFila(datos) is { } errores)
                foreach (var e in errores)
                    filaDeEntrada[e.Row - 1].Error(ColumnaDelCampo.GetValueOrDefault(e.Column, C.Clase), resueltas.Error.Code, e.Message);
            else ctx.ErrorSinFila(null, C.Nota, resueltas.Error.Code, resueltas.Error.Message);
            return;
        }
        for (var i = 0; i < filaDeEntrada.Count; i++)
            ctx.Registrar(filaDeEntrada[i], $"{numero}#{i + 1}", AccionDeImportacion.Create);

        var actor = await actorActual.ObtenerAsync(ct);
        await LineasDeLaNota.ReemplazarAsync(db, nota, resueltas.Value, actor.UserId, actor.Clave, reloj.UtcNow, ct);
        if (ctx.Modo == ModoDeImportacion.Apply)
            await auditoria.EmitirNotaDeAjusteAsync(AuditEventTypes.LendingAdjustmentLinesSaved, nota.PublicId,
                new { number = nota.Number, lines = resueltas.Value.Count, total = nota.TotalAmount, source = "plano", by = actor.Clave }, ct);
    }

    private static IReadOnlyList<ErrorDeFilaDeAjuste>? ErroresDeFila(object? datos) =>
        datos?.GetType().GetProperty("errors")?.GetValue(datos) as IReadOnlyList<ErrorDeFilaDeAjuste>;
}
