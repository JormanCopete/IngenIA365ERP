using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Enums.Adjustments;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>Lo que dejó la aplicación: el comprobante de la nota (nulo sin líneas contables). (nuevo)</summary>
public sealed record AplicacionDeLaNota(Guid? ComprobantePublicId, string? NumeroDeComprobante);

/// <summary>Lo que hizo una persona: su recibo sin caja (si tuvo partes) y el saldo de cada línea de saldo, por ordinal. (nuevo)</summary>
public sealed record AplicacionDeLaPersona(ReciboDeAjuste? Recibo, IReadOnlyDictionary<int, SaldoDeAjuste> Saldos);

/// <summary>
/// <b>Aplicar una nota de ajuste de cartera</b> (feature 035, FR-014): todo o nada, en la transacción del que llama. Primero los cerrojos de Recaudo de todos los
/// asociados (el orden global de la 015: Recaudo antes que Cartera y Contabilidad); después, asociado por asociado, su recibo sin caja con lo que abona a créditos,
/// cuentas, facturas y conceptos (clave <c>AJU:{nota}:{persona}</c>), y lo que crea o usa de saldos a favor y anticipos; al final el comprobante de la nota (módulo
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
    ComprobanteDeLaNota comprobante,
    AccountingPoster poster,
    IServiceProvider servicios)
{
    private const string CodigoEnsayo = "Lending.Adjustment.Simulation";

    /// <summary>La clave del recibo sin caja de una persona en una nota: una por nota y persona.</summary>
    public static string ClaveDelRecibo(Guid nota, Guid persona) => $"AJU:{nota:N}:{persona:N}";

    /// <summary>
    /// Aplica la nota cargada <paramref name="carga"/> (líneas con seguimiento: anota en cada una su recibo y su saldo) con el tipo de comprobante
    /// <paramref name="tipoDeComprobante"/>. Exige la transacción del que llama.
    /// </summary>
    public async Task<Result<AplicacionDeLaNota>> AplicarAsync(CargaDeLaNota carga, string? tipoDeComprobante, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(carga);
        var personas = PersonasEnOrden(carga);
        if (Toca(carga)) await recaudo.TomarCerrojosAsync(personas.Select(p => p.PublicId).ToList(), [], ct);

        foreach (var persona in personas)
        {
            var hecha = await PersonaAsync(recaudo, carga, persona, ct);
            if (hecha.IsFailure) return Result.Failure<AplicacionDeLaNota>(hecha.Error);
            foreach (var linea in carga.DeLaPersona(persona.Id))
            {
                if (hecha.Value.Recibo is { } recibo && ContenidoDeLaNota.VaEnElRecibo(linea.Kind))
                {
                    linea.ReceiptPublicId = recibo.ReceiptPublicId;
                    linea.ReceiptNumber = recibo.Number;
                }
                if (hecha.Value.Saldos.TryGetValue(linea.Ordinal, out var saldo))
                {
                    linea.CreditBalancePublicId = saldo.CreditBalancePublicId;
                    linea.CreditBalanceMovementPublicId = saldo.MovementPublicId;
                }
            }
        }

        if (!carga.Tiene(AdjustmentLineKind.LedgerAccount)) return Result.Success(new AplicacionDeLaNota(null, null));
        if (string.IsNullOrWhiteSpace(tipoDeComprobante)) return Result.Failure<AplicacionDeLaNota>(ReglasDeLaNotaDeAjuste.SinTipoDeComprobante());
        var armado = await comprobante.ArmarAsync(carga, tipoDeComprobante.Trim(), ct);
        if (armado.IsFailure) return Result.Failure<AplicacionDeLaNota>(armado.Error);
        if (armado.Value is not { } previsto) return Result.Success(new AplicacionDeLaNota(null, null));
        var documento = await poster.PrepareAsync(previsto.Solicitud, ct);
        if (documento.IsFailure) return Result.Failure<AplicacionDeLaNota>(documento.Error);
        return Result.Success(new AplicacionDeLaNota(documento.Value.PublicId, $"{tipoDeComprobante.Trim().ToUpperInvariant()}-{documento.Value.Number}"));
    }

    /// <summary>
    /// Ensaya la nota <paramref name="nota"/> (ya guardada) en un ámbito aparte cuya transacción se revierte siempre, y devuelve lo que rechazaron los contratos,
    /// asociado por asociado; <c>null</c> si no se pudo ensayar (sin ámbitos ni transacciones: las pruebas en memoria).
    /// </summary>
    public async Task<IReadOnlyList<ProblemaDeLaNotaDto>?> EnsayarAsync(Guid nota, CancellationToken ct)
    {
        if (servicios.GetService<IServiceScopeFactory>() is not { } ambitos) return null;
        await using var ambito = ambitos.CreateAsyncScope();
        var aparte = ambito.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        if (ReferenceEquals(aparte, db) || TransaccionExplicita.HayEnCurso(aparte))
            throw new InvalidOperationException("El ensayo de la nota de ajuste compartió el contexto o la transacción de la petición.");
        var recaudoAparte = ambito.ServiceProvider.GetRequiredService<IAjustesEnRecaudo>();

        var problemas = new List<ProblemaDeLaNotaDto>();
        var ensayada = false;
        await TransaccionExplicita.EjecutarAsync(aparte, async () =>
        {
            // Sin transacción real (InMemory) no hay cómo revertir: no se ensaya.
            if (!TransaccionExplicita.HayEnCurso(aparte)) return Result.Failure(new Error(CodigoEnsayo, "Sin transacción."));
            problemas.Clear();
            var carga = await CargaDeLaNota.LeerAsync(aparte, recaudoAparte, nota, seguimiento: false, ct);
            if (carga is null) return Result.Failure(new Error(CodigoEnsayo, "Sin nota."));
            var personas = PersonasEnOrden(carga);
            if (Toca(carga)) await recaudoAparte.TomarCerrojosAsync(personas.Select(p => p.PublicId).ToList(), [], ct);
            foreach (var persona in personas)
            {
                var punto = await TransaccionExplicita.PuntoDeGuardadoAsync(aparte, ct);
                var hecha = await PersonaAsync(recaudoAparte, carga, persona, ct);
                if (hecha.IsSuccess) continue;
                problemas.Add(new ProblemaDeLaNotaDto(PrimeraLinea(carga, persona.Id, hecha.Error), "simulation", hecha.Error.Code,
                    $"{persona.Name}: {hecha.Error.Message}"));
                await TransaccionExplicita.VolverAAsync(aparte, punto, ct);
                aparte.DescartarCambios();
            }
            ensayada = true;
            // Siempre se revierte: es un ensayo.
            return Result.Failure(new Error(CodigoEnsayo, "Ensayo."));
        }, ct);
        return ensayada ? problemas : null;
    }

    /// <summary>¿La nota toca Recaudo (recibos o saldos)?</summary>
    public static bool Toca(CargaDeLaNota carga) =>
        carga.Lineas.Any(l => ContenidoDeLaNota.VaEnElRecibo(l.Kind) || ContenidoDeLaNota.MueveSaldo(l.Kind));

    /// <summary>Las personas de la nota en el orden en que aparecen.</summary>
    public static IReadOnlyList<PersonaDeLaNota> PersonasEnOrden(CargaDeLaNota carga) =>
        carga.Lineas.GroupBy(l => l.PersonId).OrderBy(g => g.Min(l => l.Ordinal)).Select(g => carga.Persona(g.Key)).ToList();

    /// <summary>Las partes del recibo sin caja de una persona: sus líneas de crédito, cuenta, factura y concepto, en orden.</summary>
    public static IReadOnlyList<ParteDeAjuste> PartesDelRecibo(CargaDeLaNota carga, int persona) =>
        carga.DeLaPersona(persona).Where(l => ContenidoDeLaNota.VaEnElRecibo(l.Kind)).OrderBy(l => l.Ordinal).Select(l => Parte(carga, l)).ToList();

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

    /// <summary>El recibo y los saldos de una persona por el puerto <paramref name="puerto"/> (el de la petición o el del ensayo).</summary>
    private static async Task<Result<AplicacionDeLaPersona>> PersonaAsync(IAjustesEnRecaudo puerto, CargaDeLaNota carga, PersonaDeLaNota persona,
        CancellationToken ct)
    {
        var nota = carga.Nota;
        ReciboDeAjuste? recibo = null;
        var partes = PartesDelRecibo(carga, persona.Id);
        if (partes.Count > 0)
        {
            var emitido = await puerto.AplicarReciboAsync(new SolicitudDeReciboDeAjuste(ClaveDelRecibo(nota.PublicId, persona.PublicId), persona.PublicId,
                carga.OficinaPublicId, nota.ValueDate, partes, nota.PublicId, nota.Number), ct);
            if (emitido.IsFailure) return Result.Failure<AplicacionDeLaPersona>(emitido.Error);
            recibo = emitido.Value;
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
            if (movido.IsFailure) return Result.Failure<AplicacionDeLaPersona>(movido.Error);
            saldos[l.Ordinal] = movido.Value;
        }
        return Result.Success(new AplicacionDeLaPersona(recibo, saldos));
    }

    /// <summary>La línea a la que se pega el rechazo de una persona: la de saldo si fue un saldo, si no la primera del recibo.</summary>
    private static int? PrimeraLinea(CargaDeLaNota carga, int persona, Error error)
    {
        var lineas = carga.DeLaPersona(persona).OrderBy(l => l.Ordinal).ToList();
        var esDeSaldo = error.Code.StartsWith("Receipts.Adjustment.Insufficient", StringComparison.Ordinal)
                        || error.Code.StartsWith("Receipts.Adjustment.ConceptNot", StringComparison.Ordinal);
        return (esDeSaldo
            ? lineas.FirstOrDefault(l => ContenidoDeLaNota.MueveSaldo(l.Kind))
            : lineas.FirstOrDefault(l => ContenidoDeLaNota.VaEnElRecibo(l.Kind)) ?? lineas.FirstOrDefault())?.Ordinal;
    }
}
