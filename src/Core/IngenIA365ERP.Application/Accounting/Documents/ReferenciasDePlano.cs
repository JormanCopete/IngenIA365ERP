using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Personas;
using IngenIA365ERP.Domain.Common.Identidad;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Documents;

/// <summary>Lo que una celda nombra (una persona, un centro, una sucursal), ya encontrado.</summary>
public sealed record ReferenciaDePlano(int Id, Guid PublicId, string Nombre);

/// <summary>El resultado de buscar una celda: la referencia, o por qué no se pudo (código y mensaje para esa fila y columna).</summary>
public sealed record BusquedaDePlano(ReferenciaDePlano? Encontrada, string? Codigo = null, string? Mensaje = null);

/// <summary>
/// Las personas, los centros y las sucursales que nombra un archivo contable (feature 038): los comparten la importación de la apertura y la carga de un
/// comprobante, para que las dos busquen igual y digan lo mismo. Se consulta una vez para todo el archivo; no guarda nada.
/// </summary>
public sealed class ReferenciasDePlano
{
    private sealed record Persona(int Id, Guid PublicId, string TaxId, string Username, string Nombre);
    private sealed record Catalogo(int Id, Guid PublicId, string Name, string? ShortName, string? LegacyCode);

    private readonly IndiceDePersonas<Persona> _personas;
    private readonly List<Catalogo> _sucursales;
    private readonly List<Catalogo> _centros;

    private ReferenciasDePlano(IndiceDePersonas<Persona> personas, List<Catalogo> sucursales, List<Catalogo> centros)
    {
        _personas = personas;
        _sucursales = sucursales;
        _centros = centros;
    }

    public static async Task<ReferenciasDePlano> CargarAsync(IApplicationDbContext db, IEnumerable<string?> documentos, CancellationToken ct)
    {
        // Feature 017: el número solo puede ser de dos personas (CC y CE); el índice lo resuelve con el tipo de la fila o lo marca ambiguo.
        var escritos = documentos.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!.Trim()).Distinct().ToList();
        var buscados = escritos.Concat(escritos.Select(d => UsuarioDeDocumento.NormalizarNumero(d))).Distinct().ToList();
        var personas = buscados.Count == 0
            ? []
            : await db.People.AsNoTracking().Where(p => !p.IsDeleted && buscados.Contains(p.TaxId))
                .Select(p => new Persona(p.Id, p.PublicId, p.TaxId, p.Username, p.BusinessName ?? (p.FirstName + " " + p.LastName))).ToListAsync(ct);
        var sucursales = await db.Branches.AsNoTracking().Where(b => !b.IsDeleted)
            .Select(b => new Catalogo(b.Id, b.PublicId, b.Name, b.ShortName, b.LegacyCode)).ToListAsync(ct);
        var centros = await db.CostCenters.AsNoTracking().Where(c => !c.IsDeleted)
            .Select(c => new Catalogo(c.Id, c.PublicId, c.Name, null, c.LegacyCode)).ToListAsync(ct);
        return new ReferenciasDePlano(ResolutorDePersonaPorDocumento.Indexar(personas, p => p.Username, p => p.TaxId), sucursales, centros);
    }

    /// <param name="columnaDelTipo">Cómo se llama en la plantilla la columna del tipo de documento, para decirla cuando hace falta.</param>
    public BusquedaDePlano Tercero(string? tipo, string documento, string columnaDelTipo)
    {
        if (_personas.TryGet(tipo, documento, out var persona, out var ambigua))
            return new(new ReferenciaDePlano(persona.Id, persona.PublicId, persona.Nombre.Trim()));
        return ambigua
            ? new(null, ResolutorDePersonaPorDocumento.CodigoAmbiguo, $"Hay varias personas con el documento {documento}; agregue la columna {columnaDelTipo} con el tipo de documento.")
            : new(null, "Accounting.Line.ThirdPartyInvalid", $"No hay una persona con documento {documento}; créela en Personas antes de importar.");
    }

    public BusquedaDePlano Centro(string texto) =>
        Buscar(_centros, texto) is { } c ? new(c) : new(null, "Accounting.Line.CostCenterInvalid", $"No hay un centro de costo con código o nombre «{texto}».");

    public BusquedaDePlano Sucursal(string texto) =>
        Buscar(_sucursales, texto) is { } s ? new(s) : new(null, "Accounting.Line.BranchInvalid", $"No hay una sucursal con código, sigla o nombre «{texto}».");

    private static ReferenciaDePlano? Buscar(List<Catalogo> catalogo, string texto) =>
        catalogo.FirstOrDefault(x => Igual(x.LegacyCode, texto) || Igual(x.ShortName, texto) || Igual(x.Name, texto)) is { } x
            ? new ReferenciaDePlano(x.Id, x.PublicId, x.Name)
            : null;

    private static bool Igual(string? valor, string texto) => string.Equals(valor, texto, StringComparison.OrdinalIgnoreCase);
}
