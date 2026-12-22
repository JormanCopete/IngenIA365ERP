using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.ElectronicInvoicing.Numeracion;

/// <summary>Los prefijos de notas de un módulo; cada módulo que emite registra el suyo (feature 039, D2). (nuevo)</summary>
public interface IPrefijosDeUnModulo : IPrefijosDeModulos
{
    /// <summary>El <c>SourceModule</c> del módulo.</summary>
    string Modulo { get; }
}

/// <summary>
/// Los prefijos de notas de todos los módulos juntos (feature 039, D2): desde que Contabilidad también emite, una resolución o una nota nueva se
/// compara con lo de cada módulo sin que ninguno conozca al otro. (nuevo)
/// </summary>
public sealed class PrefijosDeLosModulos(IApplicationDbContext db, IEnumerable<IPrefijosDeUnModulo> modulos) : IPrefijosDeModulos
{
    public Task<PrefijoDeModulo?> UsoDeAsync(string prefijo, CancellationToken ct = default) => UsoAsync(prefijo, null, ct);

    /// <summary>
    /// <c>ElectronicInvoicing.Resolution.PrefixInUse</c> si <paramref name="prefijo"/> ya es de una resolución o de las notas de otro módulo; nulo si
    /// <paramref name="modulo"/> lo puede usar en las suyas.
    /// </summary>
    public async Task<Error?> OcupadoPorOtroAsync(string prefijo, string modulo, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(prefijo)) return null;
        var resolucion = await db.DianNumberingResolutions.AsNoTracking().Where(r => r.Prefix == prefijo).Select(r => r.ResolutionNumber).FirstOrDefaultAsync(ct);
        if (resolucion is not null) return ErroresDeNumeracionYConfiguracion.PrefixInUse(prefijo, $"la resolución DIAN {resolucion}");
        return await UsoAsync(prefijo, modulo, ct) is { } uso ? ErroresDeNumeracionYConfiguracion.PrefixInUse(prefijo, uso.UsadoPor) : null;
    }

    private async Task<PrefijoDeModulo?> UsoAsync(string prefijo, string? excepto, CancellationToken ct)
    {
        foreach (var modulo in modulos.Where(m => m.Modulo != excepto))
            if (await modulo.UsoDeAsync(prefijo, ct) is { } uso) return uso;
        return null;
    }
}
