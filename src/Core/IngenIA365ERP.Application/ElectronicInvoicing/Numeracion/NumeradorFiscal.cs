using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Domain.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Dian;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.ElectronicInvoicing.Numeracion;

/// <summary>
/// Lo que pide numerar un documento fiscal electrónico (T705; contracts/dian.md §9). El canal, el software y el ambiente son los que se
/// <b>sellan</b> en el documento (la configuración vigente a la fecha): la resolución tiene que estar asociada a ese canal en esa fecha.
/// </summary>
/// <param name="Tipo">Factura, documento equivalente POS o documento soporte (las notas no numeran aquí).</param>
/// <param name="Prefijo">El prefijo fiscal del tipo de documento; en contingencia 03, el del tipo del rol de contingencia.</param>
/// <param name="Ambiente">El ambiente del canal sellado.</param>
/// <param name="ChannelCode">El canal sellado.</param>
/// <param name="SoftwareId">El software sellado (modo propio).</param>
/// <param name="Fecha">La fecha de operación.</param>
/// <param name="Contingencia03">Hay contingencia 03 abierta: numera con la resolución <c>Contingency</c> que respalda a <paramref name="Tipo"/>.</param>
public sealed record SolicitudDeNumeroFiscal(
    ElectronicDocumentKind Tipo,
    string Prefijo,
    DianEnvironment Ambiente,
    string ChannelCode,
    string? SoftwareId,
    DateOnly Fecha,
    bool Contingencia03 = false); // (nuevo)

/// <summary>
/// El número asignado: prefijo, consecutivo y la resolución con que se numeró. <see cref="AvisarPorAgotar"/> dice si con este número
/// se cruzó el umbral de <c>Dian.AvisoResolucionPorcentaje</c> (lo levanta quien confirma, después del guardado). (nuevo)
/// </summary>
public sealed record NumeroFiscal(
    int ResolutionId,
    Guid ResolutionPublicId,
    string ResolutionNumber,
    ResolutionKind ResolutionKind,
    string Prefijo,
    long Consecutivo,
    string? TechnicalKey,
    long Disponibles)
{
    /// <summary>El número completo, prefijo + consecutivo.</summary>
    public string Numero => Prefijo + Consecutivo.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>El número propio de un evento RADIAN (I5, T802): prefijo fijo por tipo y consecutivo. (nuevo)</summary>
public sealed record NumeroDeEvento(string Prefijo, long Consecutivo)
{
    /// <summary>El número completo, prefijo + consecutivo.</summary>
    public string Numero => Prefijo + Consecutivo.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// El <b>único</b> escritor de <c>COR_DianNumberingResolutions.LastIssuedNumber</c> (feature 012, I4, T705; T15, T16; FR-038, FR-065;
/// contracts/dian.md §9; <c>SoloElNumeradorNumera</c>). Lo llama la confirmación del documento fiscal electrónico <b>después</b> del
/// cerrojo de existencias —la fila de la resolución es la última del orden canónico de <see cref="ICerrojoDeInventario"/>— y dentro de
/// la misma transacción: el <c>SaveChanges</c> de la confirmación guarda el número del documento y el de la resolución juntos, sin huecos
/// ni repetidos, y el borrador nunca consume.
///
/// <para>
/// Busca por (<c>Kind</c>, <c>Prefix</c>, <c>Environment</c> del canal sellado) la resolución vigente a la fecha de operación <b>y</b>
/// asociada al canal sellado en esa fecha; en contingencia 03, la <c>Contingency</c> cuyo <c>BacksUpKind</c> es el tipo. Rechaza:
/// vencida → <c>ElectronicInvoicing.Resolution.Expired</c>; agotada → <c>ElectronicInvoicing.Resolution.Exhausted</c>; sin resolución,
/// de otro ambiente o no asociada → <c>Inventory.Numbering.ResolutionUnavailable</c>. Nunca numera fuera de una resolución vigente ni
/// renumera un documento ya numerado. La única excepción es <see cref="ReutilizarNumeroParaReemplazo"/>, la vía del caso b.
/// </para>
/// </summary>
public sealed class NumeradorFiscal(IApplicationDbContext db, ICerrojoDeInventario cerrojo, ICerrojoPorClave? cerrojoPorClave = null)
{
    /// <summary>El código del error cuando el catálogo DIAN vigente no trae el prefijo de un evento RADIAN. (nuevo)</summary>
    public const string EventPrefixMissingCode = "ElectronicInvoicing.Numbering.EventPrefixMissing";

    /// <summary>La clave del candado de la numeración propia de un evento RADIAN: ambiente y prefijo (I5, T802). (nuevo)</summary>
    public static string ClaveDeEvento(DianEnvironment ambiente, string prefijo) => $"COR_ElectronicDocuments:{ambiente}:{prefijo}";

    /// <summary>
    /// La numeración propia de los eventos RADIAN 030 y 032 (feature 012, I5, T802; contracts/dian.md §4.3 «la define I5»; T2): prefijo
    /// <b>fijo por tipo</b> de <see cref="Catalogs.CatalogoDian"/> (<c>prefijoDeEvento</c>, vigente a la fecha) y consecutivo por
    /// (<c>Environment</c>, <c>Prefix</c>) = el mayor de <c>COR_ElectronicDocuments</c> más uno, <b>bajo el candado</b> de esa pareja, dentro
    /// de la transacción de quien pide. Sin tabla nueva: el número vive en <c>COR_ElectronicDocuments (Environment, Prefix, Consecutive)</c>,
    /// cuyo índice único es la última defensa. No consume ninguna resolución (el evento no la tiene). Un evento rechazado que se reintenta
    /// conserva su número (versión siguiente, como el caso a). (nuevo)
    /// </summary>
    public async Task<Result<NumeroDeEvento>> NumerarEventoAsync(ElectronicDocumentKind tipo, DianEnvironment ambiente, DateOnly fecha, CancellationToken ct = default)
    {
        if (tipo is not (ElectronicDocumentKind.RadianEvent030 or ElectronicDocumentKind.RadianEvent032))
            throw new InvalidOperationException($"El tipo {tipo} no es un evento RADIAN: numera con su resolución o su consecutivo propio.");
        var prefijo = Catalogs.CatalogoDian.Embebido.TipoDeDocumento(tipo, null, fecha)?.PrefijoDeEvento;
        if (string.IsNullOrWhiteSpace(prefijo))
            return Result.Failure<NumeroDeEvento>(EventPrefixMissingCode,
                $"El catálogo DIAN vigente el {fecha:dd/MM/yyyy} no trae el prefijo de la numeración de {tipo}.");
        prefijo = ReglasDeResolucion.Prefijo(prefijo);

        return Result.Success(new NumeroDeEvento(prefijo, await SiguienteAsync(ambiente, prefijo, ct)));
    }

    /// <summary>
    /// La nota de ajuste de un documento soporte de Contabilidad (feature 039, D2): las notas no tienen resolución, así que lleva el prefijo que la
    /// empresa eligió y el consecutivo que sigue al mayor emitido con él, bajo el mismo candado de los eventos. El índice único de
    /// <c>COR_ElectronicDocuments (Environment, Prefix, Consecutive)</c> es la última defensa. (nuevo)
    /// </summary>
    public async Task NumerarNotaDeAjusteAsync(IDocumentoConNumeroFiscal nota, DianEnvironment ambiente, string prefijo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(nota);
        if (nota.TieneNumeroFiscal)
            throw new InvalidOperationException($"La nota {nota.PublicId} ya tiene número: un documento numerado no se renumera.");
        prefijo = ReglasDeResolucion.Prefijo(prefijo);
        nota.AsignarNumeroFiscal(prefijo, await SiguienteAsync(ambiente, prefijo, ct));
    }

    /// <summary>El que sigue al mayor de (ambiente, prefijo), bajo el candado de esa pareja y dentro de la transacción de quien pide.</summary>
    private async Task<long> SiguienteAsync(DianEnvironment ambiente, string prefijo, CancellationToken ct)
    {
        if (cerrojoPorClave is not null) await cerrojoPorClave.BloquearAsync(ClaveDeEvento(ambiente, prefijo), ct);
        var guardado = await db.ElectronicDocuments.AsNoTracking()
            .Where(d => d.Environment == ambiente && d.Prefix == prefijo)
            .MaxAsync(d => (long?)d.Consecutive, ct) ?? 0;
        var local = db.ElectronicDocuments.Local.Where(d => d.Environment == ambiente && d.Prefix == prefijo)
            .Select(d => (long?)d.Consecutive).Max() ?? 0;
        return Math.Max(guardado, local) + 1;
    }

    /// <summary>Numera <paramref name="documento"/> (sin número todavía) y le copia prefijo y consecutivo.</summary>
    public async Task<Result<NumeroFiscal>> NumerarDocumentoAsync(IDocumentoConNumeroFiscal documento, SolicitudDeNumeroFiscal solicitud, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        if (documento.TieneNumeroFiscal)
            throw new InvalidOperationException($"El documento {documento.PublicId} ya tiene número: un documento numerado no se renumera.");

        var numero = await NumerarAsync(solicitud, ct);
        if (numero.IsFailure) return numero;
        documento.AsignarNumeroFiscal(numero.Value.Prefijo, numero.Value.Consecutivo);
        return numero;
    }

    /// <summary>Toma el siguiente número de la resolución que corresponde, bajo el cerrojo, e incrementa <c>LastIssuedNumber</c> por EF.</summary>
    public async Task<Result<NumeroFiscal>> NumerarAsync(SolicitudDeNumeroFiscal solicitud, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        var tipoBase = ReglasDeResolucion.TipoDeResolucion(solicitud.Tipo)
            ?? throw new InvalidOperationException($"El tipo {solicitud.Tipo} no numera con resolución: las notas llevan su consecutivo propio.");
        var tipo = solicitud.Contingencia03 ? ResolutionKind.Contingency : tipoBase;
        var prefijo = ReglasDeResolucion.Prefijo(solicitud.Prefijo);
        var canal = ReglasDeResolucion.Canal(solicitud.ChannelCode);
        var fecha = solicitud.Fecha;

        var candidatas = await db.DianNumberingResolutions.AsNoTracking()
            .Include(r => r.Channels)
            .Where(r => r.IsActive && r.Kind == tipo && r.Prefix == prefijo && r.Environment == solicitud.Ambiente)
            .Where(r => !solicitud.Contingencia03 || r.BacksUpKind == tipoBase)
            .ToListAsync(ct);

        var asociadas = candidatas
            .Where(r => r.VigenteEn(fecha) && ReglasDeResolucion.AsociacionVigente(r, canal, solicitud.SoftwareId, fecha) is not null)
            .OrderBy(r => r.Agotada)
            .ThenBy(r => r.ValidFrom) // los rangos se consumen en orden: primero la más antigua que tenga números
            .ThenBy(r => r.RangeFrom)
            .ToList();

        if (asociadas.Count == 0) return Result.Failure<NumeroFiscal>(SinResolucion(candidatas, solicitud, tipo, prefijo, canal));

        // La fila de la resolución, al final del orden canónico y en exclusivo; cargada ya bloqueada lee el LastIssuedNumber del último
        // que confirmó. Si al leerla bloqueada resulta agotada, pasa a la siguiente candidata.
        Domain.Entities.ElectronicInvoicing.DianNumberingResolution? resolucion = null;
        foreach (var candidata in asociadas)
        {
            await cerrojo.BloquearResolucionFiscalAsync(candidata.Id, ct);
            var bloqueada = await db.DianNumberingResolutions.Include(r => r.Channels).FirstAsync(r => r.Id == candidata.Id, ct);
            if (bloqueada.Agotada) continue;
            resolucion = bloqueada;
            break;
        }
        if (resolucion is null)
        {
            var ultima = asociadas[^1];
            return Result.Failure<NumeroFiscal>(ErroresDeNumeracionYConfiguracion.ResolutionExhausted(ultima.ResolutionNumber, ultima.Prefix, ultima.RangeTo));
        }

        // 2026-11-13: el número vive en COR_ElectronicDocuments (ambiente, prefijo, consecutivo) sin el tipo. Si otra resolución con el mismo
        // prefijo ya lo usó (resoluciones cruzadas registradas antes de que se validara el cruce entre tipos), se responde qué corregir en vez
        // de dejar que el índice único lo rechace como «error inesperado» al guardar. El número no se consume.
        var siguiente = resolucion.LastIssuedNumber + 1;
        var ocupado = db.ElectronicDocuments.Local
                          .FirstOrDefault(d => d.Environment == solicitud.Ambiente && d.Prefix == resolucion.Prefix && d.Consecutive == siguiente)?.Kind
                      ?? await db.ElectronicDocuments.AsNoTracking()
                          .Where(d => d.Environment == solicitud.Ambiente && d.Prefix == resolucion.Prefix && d.Consecutive == siguiente)
                          .Select(d => (ElectronicDocumentKind?)d.Kind).FirstOrDefaultAsync(ct);
        if (ocupado is { } tipoQueLoUsa)
            return Result.Failure<NumeroFiscal>(ErroresDeNumeracionYConfiguracion.NumberTaken(resolucion.ResolutionNumber, resolucion.Prefix, siguiente,
                $"un {ReglasDeResolucion.Nombre(tipoQueLoUsa)}"));

        resolucion.LastIssuedNumber = siguiente;
        var asociacion = ReglasDeResolucion.AsociacionVigente(resolucion, canal, solicitud.SoftwareId, fecha);
        return Result.Success(new NumeroFiscal(resolucion.Id, resolucion.PublicId, resolucion.ResolutionNumber, resolucion.Kind,
            resolucion.Prefix, resolucion.LastIssuedNumber, asociacion?.TechnicalKey, resolucion.Disponibles));
    }

    /// <summary>
    /// La vía <b>exclusiva</b> del caso b (T705, FR-066): el documento de reemplazo toma el mismo prefijo y consecutivo del rechazado, sin
    /// consumir la resolución. Sólo la invoca <c>ReplaceRejectedDocumentCommand</c> (lo vigila <c>SoloElNumeradorNumera</c>). A diferencia
    /// de la nómina electrónica, un número rechazado se reusa. (nuevo)
    /// </summary>
    public static void ReutilizarNumeroParaReemplazo(IDocumentoConNumeroFiscal reemplazo, string prefijo, long consecutivo)
    {
        ArgumentNullException.ThrowIfNull(reemplazo);
        if (reemplazo.TieneNumeroFiscal)
            throw new InvalidOperationException($"El reemplazo {reemplazo.PublicId} ya tiene número: un documento numerado no se renumera.");
        if (consecutivo < 1) throw new ArgumentOutOfRangeException(nameof(consecutivo), consecutivo, "El consecutivo del rechazado es 1 o mayor.");
        reemplazo.AsignarNumeroFiscal(ReglasDeResolucion.Prefijo(prefijo), consecutivo);
    }

    /// <summary>Por qué no hay resolución: vencida si alguna asociada al canal ya pasó su vigencia; si no, no disponible.</summary>
    private static Error SinResolucion(IReadOnlyList<DianNumberingResolution> candidatas, SolicitudDeNumeroFiscal s, ResolutionKind tipo,
        string prefijo, string canal)
    {
        var vencida = candidatas
            .Where(r => r.ValidTo < s.Fecha)
            .Where(r => r.Channels.Any(c => !c.IsDeleted && string.Equals(c.ChannelCode, canal, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(r => r.ValidTo)
            .FirstOrDefault();
        if (vencida is not null && !candidatas.Any(r => r.VigenteEn(s.Fecha)))
            return ErroresDeNumeracionYConfiguracion.ResolutionExpired(vencida.ResolutionNumber, vencida.Prefix, vencida.ValidTo);

        return ErroresDeNumeracionYConfiguracion.ResolutionUnavailable(ReglasDeResolucion.Nombre(tipo), prefijo,
            ReglasDeResolucion.Nombre(s.Ambiente), s.Fecha, canal);
    }
}
