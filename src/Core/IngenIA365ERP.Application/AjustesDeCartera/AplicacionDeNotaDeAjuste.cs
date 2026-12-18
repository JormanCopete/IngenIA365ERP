using IngenIA365ERP.Application.Accounting.Ajustes;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Enums.Adjustments;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>Lo que dejó la aplicación: el comprobante de la nota (nulo sin líneas contables). (nuevo)</summary>
public sealed record AplicacionDeLaNota(Guid? ComprobantePublicId, string? NumeroDeComprobante);

/// <summary>
/// Lo que hizo una persona: su recibo sin caja (si tuvo partes), el saldo de cada línea de saldo y la operación de cada cuenta que bajó (2026-12-10), por ordinal.
/// (nuevo)
/// </summary>
public sealed record AplicacionDeLaPersona(ReciboDeAjuste? Recibo, IReadOnlyDictionary<int, SaldoDeAjuste> Saldos)
{
    public IReadOnlyDictionary<int, BajaDeCuentaAplicada> Bajas { get; init; } = new Dictionary<int, BajaDeCuentaAplicada>();
}

/// <summary>Lo que dijo el ensayo: lo que rechazaron los contratos y, con un solo comprobante, el comprobante completo que saldría (nulo si no se armó). (nuevo)</summary>
public sealed record EnsayoDeLaNota(IReadOnlyList<ProblemaDeLaNotaDto> Problemas, IReadOnlyList<LineaDeComprobanteDto>? Comprobante);

/// <summary>
/// <b>Aplicar una nota de ajuste de cartera</b> (feature 035, FR-014): todo o nada, en la transacción del que llama. Primero los cerrojos de Recaudo de todos los
/// asociados (el orden global de la 015: Recaudo antes que Cartera y Contabilidad); después, asociado por asociado, su recibo sin caja con lo que abona a créditos,
/// cuentas, facturas y conceptos (clave <c>AJU:{nota}:{persona}</c>), las cuentas de aportes o ahorro que baja (por <see cref="IAjustesEnCuentas"/>, una operación
/// por línea, 2026-12-10) y lo que crea o usa de saldos a favor y anticipos; al final el comprobante de la nota (módulo
/// <c>AJU</c>) con las cuentas elegidas y el puente. Cualquier falla devuelve el error y la transacción lo deshace todo.
/// <para>
/// <see cref="EnsayarAsync"/> hace lo mismo, sin el comprobante, en un <b>ámbito de servicios aparte</b> de la misma petición —la misma cooperativa y la misma
/// persona, otra conexión— cuya transacción siempre se revierte: así la revisión dice qué rechazarían los contratos de Cartera y Recaudo sin tocar el contexto de la
/// petición. Un punto de guardado por asociado deja seguir con los demás y juntar todos los rechazos. El comprobante no se ensaya allí (se valida aparte con
/// <see cref="AccountingPoster.ValidarAsync"/>): lo de Contabilidad audita directo a Mongo y quedaría un rastro de algo que no pasó. (nuevo)
/// </para>
/// </summary>
public sealed class AplicacionDeNotaDeAjuste(
    IApplicationDbContext db,
    IAjustesEnRecaudo recaudo,
    IAjustesEnCuentas cuentas,
    ComprobanteDeLaNota comprobante,
    AccountingPoster poster,
    IServiceProvider servicios,
    EmisorDeMensajes emisor,
    ComprobanteUnicoDeAjuste unico)
{
    private const string CodigoEnsayo = "Lending.Adjustment.Simulation";

    /// <summary>La clave del recibo sin caja de una persona en una nota: una por nota y persona.</summary>
    public static string ClaveDelRecibo(Guid nota, Guid persona) => $"AJU:{nota:N}:{persona:N}";

    /// <summary>
    /// Aplica la nota cargada <paramref name="carga"/> (líneas con seguimiento: anota en cada una su recibo y su saldo) con el tipo de comprobante
    /// <paramref name="tipoDeComprobante"/>. Con <paramref name="unSoloComprobante"/> (entrega D, <c>Ajustes.UnSoloComprobante</c>) guarda lo hecho dentro de la
    /// transacción y contabiliza la nota entera —sus líneas y los hechos que emitieron Recaudo y Cartera— en un comprobante. Exige la transacción del que llama.
    /// </summary>
    public async Task<Result<AplicacionDeLaNota>> AplicarAsync(CargaDeLaNota carga, string? tipoDeComprobante, bool unSoloComprobante, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(carga);
        var marca = emisor.Marca;
        var personas = PersonasEnOrden(carga);
        if (Toca(carga)) await recaudo.TomarCerrojosAsync(personas.Select(p => p.PublicId).ToList(), [], ct);

        foreach (var persona in personas)
        {
            var (hecha, _) = await PersonaAsync(recaudo, cuentas, carga, persona, ct);
            if (hecha.IsFailure) return Result.Failure<AplicacionDeLaNota>(hecha.Error);
            foreach (var linea in carga.DeLaPersona(persona.Id))
            {
                if (hecha.Value.Recibo is { } recibo && ContenidoDeLaNota.VaEnElRecibo(linea))
                {
                    linea.ReceiptPublicId = recibo.ReceiptPublicId;
                    linea.ReceiptNumber = recibo.Number;
                }
                // La cuenta que bajó: el número de su operación (no es un recibo: la anulación la reversa por su clave, no por el recibo).
                if (hecha.Value.Bajas.TryGetValue(linea.Ordinal, out var baja)) linea.ReceiptNumber = baja.OperationNumber;
                if (hecha.Value.Saldos.TryGetValue(linea.Ordinal, out var saldo))
                {
                    linea.CreditBalancePublicId = saldo.CreditBalancePublicId;
                    linea.CreditBalanceMovementPublicId = saldo.MovementPublicId;
                }
            }
        }

        if (unSoloComprobante && (Toca(carga) || ContenidoDeLaNota.LlevaComprobantePropio(carga.Lineas)))
        {
            if (string.IsNullOrWhiteSpace(tipoDeComprobante)) return Result.Failure<AplicacionDeLaNota>(ReglasDeLaNotaDeAjuste.SinTipoDeComprobante());
            var tipo = tipoDeComprobante.Trim().ToUpperInvariant();
            var propio = await PropioAsync(carga, tipo, ct);
            if (propio.IsFailure) return Result.Failure<AplicacionDeLaNota>(propio.Error);
            // Los hechos tienen que estar en la base (de esta transacción) para leerlos como los lee Contabilidad.
            await db.SaveChangesAsync(ct);
            var armado = await unico.ArmarAsync(propio.Value, emisor.AContabilidadDesde(marca), ct);
            if (armado.IsFailure) return Result.Failure<AplicacionDeLaNota>(armado.Error);
            if (armado.Value.Solicitud.Lines.Count == 0) return Result.Success(new AplicacionDeLaNota(null, null));
            var unido = await unico.ContabilizarAsync(armado.Value, ct);
            if (unido.IsFailure) return Result.Failure<AplicacionDeLaNota>(unido.Error);
            return Result.Success(new AplicacionDeLaNota(unido.Value.PublicId, $"{tipo}-{unido.Value.Number}"));
        }

        if (!ContenidoDeLaNota.LlevaComprobantePropio(carga.Lineas)) return Result.Success(new AplicacionDeLaNota(null, null));
        if (string.IsNullOrWhiteSpace(tipoDeComprobante)) return Result.Failure<AplicacionDeLaNota>(ReglasDeLaNotaDeAjuste.SinTipoDeComprobante());
        var armadoPropio = await comprobante.ArmarAsync(carga, tipoDeComprobante.Trim(), ct);
        if (armadoPropio.IsFailure) return Result.Failure<AplicacionDeLaNota>(armadoPropio.Error);
        if (armadoPropio.Value is not { } previsto) return Result.Success(new AplicacionDeLaNota(null, null));
        var documento = await poster.PrepareAsync(previsto.Solicitud, ct);
        if (documento.IsFailure) return Result.Failure<AplicacionDeLaNota>(documento.Error);
        return Result.Success(new AplicacionDeLaNota(documento.Value.PublicId, $"{tipoDeComprobante.Trim().ToUpperInvariant()}-{documento.Value.Number}"));
    }

    /// <summary>
    /// Las líneas propias de la nota (sus cuentas contables y el puente de cada persona) como solicitud con el tipo <paramref name="tipo"/>; sin líneas contables,
    /// la misma solicitud vacía (tipo, fecha, descripción y origen), para que los hechos de los módulos vayan detrás.
    /// </summary>
    public async Task<Result<PostingRequest>> PropioAsync(CargaDeLaNota carga, string tipo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(carga);
        var armado = await comprobante.ArmarAsync(carga, tipo, ct);
        if (armado.IsFailure) return Result.Failure<PostingRequest>(armado.Error);
        return Result.Success(armado.Value?.Solicitud ?? ComprobanteDeLaNota.Vacio(carga, tipo));
    }

    /// <summary>
    /// Ensaya la nota <paramref name="nota"/> (ya guardada) en un ámbito aparte cuya transacción se revierte siempre, y devuelve lo que rechazaron los contratos,
    /// asociado por asociado; <c>null</c> si no se pudo ensayar (sin ámbitos ni transacciones: las pruebas en memoria). Con <paramref name="unSoloComprobante"/> y
    /// sin rechazos, arma también el comprobante único con los hechos del ensayo y lo valida con el contrato contable (sin contabilizar).
    /// </summary>
    public async Task<EnsayoDeLaNota?> EnsayarAsync(Guid nota, string? tipoDeComprobante, bool unSoloComprobante, CancellationToken ct)
    {
        if (servicios.GetService<IServiceScopeFactory>() is not { } ambitos) return null;
        await using var ambito = ambitos.CreateAsyncScope();
        var aparte = ambito.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        if (ReferenceEquals(aparte, db) || TransaccionExplicita.HayEnCurso(aparte))
            throw new InvalidOperationException("El ensayo de la nota de ajuste compartió el contexto o la transacción de la petición.");
        var recaudoAparte = ambito.ServiceProvider.GetRequiredService<IAjustesEnRecaudo>();
        var cuentasAparte = ambito.ServiceProvider.GetRequiredService<IAjustesEnCuentas>();
        var emisorAparte = ambito.ServiceProvider.GetRequiredService<EmisorDeMensajes>();

        var problemas = new List<ProblemaDeLaNotaDto>();
        IReadOnlyList<LineaDeComprobanteDto>? vista = null;
        var ensayada = false;
        await TransaccionExplicita.EjecutarAsync(aparte, async () =>
        {
            // Sin transacción real (InMemory) no hay cómo revertir: no se ensaya.
            if (!TransaccionExplicita.HayEnCurso(aparte)) return Result.Failure(new Error(CodigoEnsayo, "Sin transacción."));
            problemas.Clear();
            var carga = await CargaDeLaNota.LeerAsync(aparte, recaudoAparte, nota, seguimiento: false, ct);
            if (carga is null) return Result.Failure(new Error(CodigoEnsayo, "Sin nota."));
            var marca = emisorAparte.Marca;
            var personas = PersonasEnOrden(carga);
            if (Toca(carga)) await recaudoAparte.TomarCerrojosAsync(personas.Select(p => p.PublicId).ToList(), [], ct);
            foreach (var persona in personas)
            {
                var punto = await TransaccionExplicita.PuntoDeGuardadoAsync(aparte, ct);
                var (hecha, linea) = await PersonaAsync(recaudoAparte, cuentasAparte, carga, persona, ct);
                if (hecha.IsSuccess) continue;
                problemas.Add(new ProblemaDeLaNotaDto(linea ?? PrimeraLinea(carga, persona.Id, hecha.Error), "simulation", hecha.Error.Code,
                    $"{persona.Name}: {hecha.Error.Message}"));
                await TransaccionExplicita.VolverAAsync(aparte, punto, ct);
                aparte.DescartarCambios();
            }
            ensayada = true;

            if (unSoloComprobante && problemas.Count == 0 && !string.IsNullOrWhiteSpace(tipoDeComprobante))
            {
                var deEsteAmbito = ambito.ServiceProvider.GetRequiredService<AplicacionDeNotaDeAjuste>();
                var propio = await deEsteAmbito.PropioAsync(carga, tipoDeComprobante.Trim().ToUpperInvariant(), ct);
                if (propio.IsSuccess)
                {
                    await aparte.SaveChangesAsync(ct);
                    var unicoAparte = ambito.ServiceProvider.GetRequiredService<ComprobanteUnicoDeAjuste>();
                    var armado = await unicoAparte.ArmarAsync(propio.Value, emisorAparte.AContabilidadDesde(marca), ct);
                    if (armado.IsFailure) problemas.Add(new ProblemaDeLaNotaDto(null, "voucher", armado.Error.Code, armado.Error.Message));
                    else
                    {
                        var validacion = await unicoAparte.ValidarAsync(armado.Value, ct);
                        // Las líneas propias ya las validó la revisión (con su línea de la nota): aquí sólo lo que trajeron los módulos.
                        foreach (var e in validacion.Errores.Where(e => e.LineNumber > armado.Value.LineasPropias))
                            problemas.Add(new ProblemaDeLaNotaDto(null, "voucher", e.Code, $"Comprobante único, línea {e.LineNumber}: {e.Message}"));
                        vista = await VistaAsync(aparte, armado.Value, ct);
                    }
                }
            }
            // Siempre se revierte: es un ensayo.
            return Result.Failure(new Error(CodigoEnsayo, "Ensayo."));
        }, ct);
        return ensayada ? new EnsayoDeLaNota(problemas, vista) : null;
    }

    /// <summary>La vista del comprobante único: cada línea con el código y el nombre de su cuenta y el nombre del tercero.</summary>
    private static async Task<IReadOnlyList<LineaDeComprobanteDto>> VistaAsync(IApplicationDbContext contexto, ComprobanteUnicoArmado armado, CancellationToken ct)
    {
        var lineas = armado.Solicitud.Lines;
        var ids = lineas.Where(l => l.AccountId is not null).Select(l => l.AccountId!.Value).Distinct().ToList();
        var codigos = lineas.Where(l => l.AccountId is null && !string.IsNullOrWhiteSpace(l.AccountCode)).Select(l => l.AccountCode!.Trim()).Distinct().ToList();
        var cuentas = await contexto.ChartOfAccounts.AsNoTracking().Where(c => ids.Contains(c.Id) || codigos.Contains(c.Code))
            .Select(c => new { c.Id, c.Code, c.Name }).ToListAsync(ct);
        var terceros = lineas.Where(l => l.PersonId is not null).Select(l => l.PersonId!.Value).Distinct().ToList();
        var nombres = await contexto.People.AsNoTracking().IgnoreQueryFilters().Where(p => terceros.Contains(p.Id))
            .Select(p => new { p.Id, p.BusinessName, p.FirstName, p.OtherNames, p.LastName, p.SecondLastName }).ToListAsync(ct);
        var nombreDe = nombres.ToDictionary(p => p.Id, p => CargaDeLaNota.NombreDePersona(p.BusinessName, p.FirstName, p.OtherNames, p.LastName, p.SecondLastName));
        return lineas.Select((l, i) =>
        {
            var cuenta = l.AccountId is { } id ? cuentas.FirstOrDefault(c => c.Id == id) : cuentas.FirstOrDefault(c => c.Code == l.AccountCode?.Trim());
            // En las propias, el puente es la que va como de Recaudo (ComprobanteDeLaNota); lo de los módulos se rotula con su módulo.
            var propia = i < armado.LineasPropias;
            return new LineaDeComprobanteDto(cuenta?.Code ?? l.AccountRef, cuenta?.Name ?? string.Empty, l.Debit, l.Credit,
                l.PersonId is { } p ? nombreDe.GetValueOrDefault(p) : null, l.CrossDocumentNumber,
                propia ? l.Detail : $"{(l.Module == ModuloContable.Cartera ? "Cartera" : "Recaudo")} · {l.Detail}".TrimEnd(' ', '·'),
                propia && l.Module == ModuloContable.Recaudo);
        }).ToList();
    }

    /// <summary>
    /// ¿La nota toca los módulos (recibos, saldos o cuentas que baja)? Entonces toma los cerrojos de Recaudo de sus personas, se ensaya y, con un solo
    /// comprobante, lleva los hechos de los módulos. La baja de una cuenta cuenta aunque no sea de Recaudo: su contrapartida es el puente de ajustes.
    /// </summary>
    public static bool Toca(CargaDeLaNota carga) =>
        carga.Lineas.Any(l => ContenidoDeLaNota.VaEnElRecibo(l) || ContenidoDeLaNota.MueveSaldo(l.Kind) || ContenidoDeLaNota.EsBaja(l));

    /// <summary>La clave de la baja de una línea de cuenta (una por nota y línea).</summary>
    public static string ClaveDeLaBaja(Guid nota, int ordinal) => IAjustesEnCuentas.Clave(nota, ordinal);

    /// <summary>Las personas de la nota en el orden en que aparecen.</summary>
    public static IReadOnlyList<PersonaDeLaNota> PersonasEnOrden(CargaDeLaNota carga) =>
        carga.Lineas.GroupBy(l => l.PersonId).OrderBy(g => g.Min(l => l.Ordinal)).Select(g => carga.Persona(g.Key)).ToList();

    /// <summary>Las partes del recibo sin caja de una persona: sus líneas de crédito, cuenta, factura y concepto, en orden.</summary>
    public static IReadOnlyList<ParteDeAjuste> PartesDelRecibo(CargaDeLaNota carga, int persona) =>
        carga.DeLaPersona(persona).Where(ContenidoDeLaNota.VaEnElRecibo).OrderBy(l => l.Ordinal).Select(l => Parte(carga, l)).ToList();

    private static ParteDeAjuste Parte(CargaDeLaNota carga, AdjustmentNoteLine l) => l.Kind switch
    {
        AdjustmentLineKind.Loan => new ParteDeAjuste(ApplicationTarget.Loan, l.ProductPublicId, l.Amount,
            LoanModality: l.LoanModality is { } m ? (ModalidadDePago)m : ModalidadDePago.FreeAmount),
        AdjustmentLineKind.Account => new ParteDeAjuste(ApplicationTarget.Account, l.ProductPublicId, l.Amount,
            AccountModality: l.AccountModality is { } a ? (ModalidadDeConsignacion)a : ModalidadDeConsignacion.Free),
        AdjustmentLineKind.Invoice => new ParteDeAjuste(ApplicationTarget.CommercialReceivable, null, l.Amount, CrossDocument: l.ProductNumber),
        AdjustmentLineKind.MiscConcept => new ParteDeAjuste(ApplicationTarget.MiscConcept, null, l.Amount,
            MiscConceptPublicId: l.MiscConceptId is { } c && carga.Conceptos.TryGetValue(c, out var concepto) ? concepto.PublicId : null,
            CrossDocument: string.IsNullOrWhiteSpace(l.CrossDocument) ? null : l.CrossDocument.Trim()),
        _ => throw new InvalidOperationException($"La línea {l.Ordinal} no va en el recibo."),
    };

    /// <summary>
    /// El recibo, las cuentas que baja y los saldos de una persona por los puertos <paramref name="puerto"/> y <paramref name="cuentasDeLaPersona"/> (los de la
    /// petición o los del ensayo). Con una falla, la línea que la causó si se sabe (la de una baja).
    /// </summary>
    private static async Task<(Result<AplicacionDeLaPersona> Resultado, int? Linea)> PersonaAsync(IAjustesEnRecaudo puerto, IAjustesEnCuentas cuentasDeLaPersona,
        CargaDeLaNota carga, PersonaDeLaNota persona, CancellationToken ct)
    {
        var nota = carga.Nota;
        ReciboDeAjuste? recibo = null;
        var partes = PartesDelRecibo(carga, persona.Id);
        if (partes.Count > 0)
        {
            var emitido = await puerto.AplicarReciboAsync(new SolicitudDeReciboDeAjuste(ClaveDelRecibo(nota.PublicId, persona.PublicId), persona.PublicId,
                carga.OficinaPublicId, nota.ValueDate, partes, nota.PublicId, nota.Number), ct);
            if (emitido.IsFailure) return (Result.Failure<AplicacionDeLaPersona>(emitido.Error), null);
            recibo = emitido.Value;
        }

        // 2026-12-10: las cuentas que baja, después del recibo (lo que el recibo consigna en otra cuenta de aportes ya cuenta para el mínimo del asociado).
        var bajas = new Dictionary<int, BajaDeCuentaAplicada>();
        foreach (var l in carga.DeLaPersona(persona.Id).Where(ContenidoDeLaNota.EsBaja).OrderBy(l => l.Ordinal))
        {
            if (l.ProductPublicId is not { } cuenta)
                return (Result.Failure<AplicacionDeLaPersona>(new Error(ReglasDeLaNotaDeAjuste.CodigoRegla, $"La línea {l.Ordinal} no dice la cuenta.")), l.Ordinal);
            var bajada = await cuentasDeLaPersona.BajarAsync(new SolicitudDeBajaDeCuenta(ClaveDeLaBaja(nota.PublicId, l.Ordinal), cuenta, l.Amount, nota.ValueDate,
                nota.Number, carga.OficinaPublicId, carga.Motivo?.Name ?? nota.Description), ct);
            if (bajada.IsFailure) return (Result.Failure<AplicacionDeLaPersona>(bajada.Error), l.Ordinal);
            bajas[l.Ordinal] = bajada.Value;
        }

        var saldos = new Dictionary<int, SaldoDeAjuste>();
        // Primero lo que se usa y después lo que se crea: así una nota que usa un saldo viejo y crea otro no depende del orden de la grilla.
        foreach (var l in carga.DeLaPersona(persona.Id).Where(l => ContenidoDeLaNota.MueveSaldo(l.Kind))
                     .OrderBy(l => l.Operation == AdjustmentOperation.Use ? 0 : 1).ThenBy(l => l.Ordinal))
        {
            Guid? concepto = l.Kind == AdjustmentLineKind.Advance && l.MiscConceptId is { } c && carga.Conceptos.TryGetValue(c, out var leido)
                ? leido.PublicId
                : null;
            var movido = await puerto.MoverSaldoAsync(new SolicitudDeSaldoDeAjuste(persona.PublicId, concepto, l.Operation == AdjustmentOperation.Create,
                l.Amount, nota.ValueDate, carga.OficinaPublicId, nota.PublicId, nota.Number), ct);
            if (movido.IsFailure) return (Result.Failure<AplicacionDeLaPersona>(movido.Error), l.Ordinal);
            saldos[l.Ordinal] = movido.Value;
        }
        return (Result.Success(new AplicacionDeLaPersona(recibo, saldos) { Bajas = bajas }), null);
    }

    /// <summary>La línea a la que se pega el rechazo de una persona: la de saldo si fue un saldo, si no la primera del recibo.</summary>
    private static int? PrimeraLinea(CargaDeLaNota carga, int persona, Error error)
    {
        var lineas = carga.DeLaPersona(persona).OrderBy(l => l.Ordinal).ToList();
        var esDeSaldo = error.Code.StartsWith("Receipts.Adjustment.Insufficient", StringComparison.Ordinal)
                        || error.Code.StartsWith("Receipts.Adjustment.ConceptNot", StringComparison.Ordinal);
        return (esDeSaldo
            ? lineas.FirstOrDefault(l => ContenidoDeLaNota.MueveSaldo(l.Kind))
            : lineas.FirstOrDefault(ContenidoDeLaNota.VaEnElRecibo) ?? lineas.FirstOrDefault())?.Ordinal;
    }
}
