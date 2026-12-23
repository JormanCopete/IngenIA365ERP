using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Common.Text;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Common.Identidad;

/// <summary>Un usuario para elegir en un filtro: <see cref="Clave"/> es lo que viaja y se busca; <see cref="Texto"/>, lo que se lee. (nuevo)</summary>
public sealed record UsuarioDeFiltro(string Clave, string Texto);

/// <summary>
/// El único sitio que sabe <b>cómo puede estar guardado un usuario</b> en una columna de «quién» y lo lleva a su clave (decisión del dueño del
/// 2026-12-20). Lo que se guarda es la clave —el correo; sin correo, el usuario del documento (<c>Actor.Clave</c>)—, pero en las bases quedan
/// textos de antes: el correo de la identidad central con otras mayúsculas, el usuario de ingreso y el nombre y apellido que hasta esa fecha
/// guardaban unos cuarenta sitios. Con esto:
/// <list type="bullet">
/// <item>los filtros muestran el nombre y el apellido y buscan por todas las formas del usuario elegido (<see cref="FormasGuardadasAsync"/>);</item>
/// <item>los informes agrupan por usuario y no por texto (<see cref="ResolverAsync"/>): una persona no sale dos veces;</item>
/// <item>quien contabiliza lo de otro módulo guarda la clave del usuario que lo originó (<see cref="DeIdentidadCentralAsync"/>).</item>
/// </list>
/// Lo que no corresponde a un usuario («Proceso de integración», «soporte…») se deja como está. Un nombre que comparten dos usuarios no se
/// resuelve a ninguno. (nuevo)
/// </summary>
public sealed class ClavesDeUsuario(IApplicationDbContext db)
{
    /// <summary>La clave de un usuario: su correo; sin correo, su usuario de ingreso.</summary>
    public static string Clave(string? correo, string? usuario) =>
        !string.IsNullOrWhiteSpace(correo) ? correo.Trim() : (usuario ?? string.Empty).Trim();

    /// <summary>El nombre y el apellido de la persona, como se lee en un filtro (y como lo guardaban los sitios de antes).</summary>
    public static string NombreYApellido(string? nombre, string? apellido) => $"{nombre?.Trim()} {apellido?.Trim()}".Trim();

    private sealed record Fila(int Id, string? Email, string? CentralEmail, string Username, Guid? CentralUserId, string? Nombre, string? Apellido, bool Activo)
    {
        public string Clave => ClavesDeUsuario.Clave(Email ?? CentralEmail, Username);
        public string NombreCompleto => NombreYApellido(Nombre, Apellido);

        public IEnumerable<string> Formas()
        {
            foreach (var f in new[] { Email, CentralEmail, Username, NombreCompleto })
                if (!string.IsNullOrWhiteSpace(f)) yield return f.Trim();
        }
    }

    private List<Fila>? _filas;

    private async Task<List<Fila>> FilasAsync(CancellationToken ct) =>
        _filas ??= await (
                from u in db.Users.AsNoTracking().IgnoreQueryFilters()
                join p in db.People.AsNoTracking().IgnoreQueryFilters() on u.PersonId equals (int?)p.Id into personas
                from p in personas.DefaultIfEmpty()
                select new Fila(u.Id, u.Email, u.CentralUserPublicEmail, u.Username, u.CentralUserId,
                    p == null ? null : p.FirstName, p == null ? null : p.LastName, u.IsActive))
            .ToListAsync(ct);

    /// <summary>
    /// Texto guardado → usuario (sin distinguir mayúsculas). Un nombre compartido por dos usuarios queda fuera: no se adivina.
    /// </summary>
    private async Task<Dictionary<string, Fila>> IndiceAsync(CancellationToken ct)
    {
        var filas = await FilasAsync(ct);
        var indice = new Dictionary<string, Fila>(StringComparer.OrdinalIgnoreCase);
        var ambiguos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in filas)
        {
            foreach (var forma in f.Formas())
            {
                if (ambiguos.Contains(forma)) continue;
                if (indice.TryGetValue(forma, out var otra) && otra.Id != f.Id) { indice.Remove(forma); ambiguos.Add(forma); continue; }
                indice[forma] = f;
            }
        }
        return indice;
    }

    /// <summary>La clave del usuario de la cooperativa con esa identidad central; nula si no está.</summary>
    public async Task<string?> DeIdentidadCentralAsync(Guid centralUserId, CancellationToken ct) =>
        (await FilasAsync(ct)).Where(f => f.CentralUserId == centralUserId).Select(f => f.Clave).FirstOrDefault(c => c.Length > 0);

    /// <summary>
    /// Todas las formas en que pueden estar guardados los usuarios de <paramref name="claves"/> (en minúsculas, para comparar con
    /// <c>columna.ToLower()</c>). Una clave que no es de ningún usuario se busca tal cual.
    /// </summary>
    public async Task<IReadOnlyList<string>> FormasGuardadasAsync(IEnumerable<string> claves, CancellationToken ct)
    {
        var indice = await IndiceAsync(ct);
        var formas = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in claves.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()))
        {
            formas.Add(c.ToLowerInvariant());
            if (indice.TryGetValue(c, out var f))
                foreach (var forma in f.Formas()) formas.Add(forma.ToLowerInvariant());
        }
        return formas.ToList();
    }

    /// <summary>
    /// Para un filtro de usuario que también admite texto libre: si <paramref name="texto"/> es un usuario (su correo, su usuario o su nombre y
    /// apellido), todas sus formas guardadas en minúsculas; si no, nulo y el filtro sigue buscando el texto como siempre.
    /// </summary>
    public async Task<IReadOnlyList<string>?> FormasSiEsUsuarioAsync(string? texto, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var indice = await IndiceAsync(ct);
        return indice.TryGetValue(texto.Trim(), out var f) ? f.Formas().Select(x => x.ToLowerInvariant()).Distinct().ToList() : null;
    }

    /// <summary>
    /// Para las tablas que guardan el usuario por su número y tienen un filtro de texto: el usuario cuya clave, usuario o nombre y apellido es
    /// <paramref name="texto"/>; si ninguno lo es, los que lo contienen en su correo, su usuario o su nombre (sin distinguir mayúsculas).
    /// </summary>
    public async Task<IReadOnlyList<int>> IdsDeFiltroAsync(string texto, CancellationToken ct)
    {
        var t = texto.Trim();
        if ((await IndiceAsync(ct)).TryGetValue(t, out var exacto)) return [exacto.Id];
        return (await FilasAsync(ct)).Where(f => f.Formas().Any(x => x.Contains(t, StringComparison.OrdinalIgnoreCase))).Select(f => f.Id).ToList();
    }

    /// <summary>Los <c>SEC_Users.Id</c> de los usuarios de <paramref name="claves"/>, para las tablas que guardan el usuario por su número.</summary>
    public async Task<IReadOnlyList<int>> IdsAsync(IEnumerable<string> claves, CancellationToken ct)
    {
        var indice = await IndiceAsync(ct);
        return claves.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => indice.TryGetValue(c.Trim(), out var f) ? f.Id : (int?)null)
            .OfType<int>().Distinct().ToList();
    }

    /// <summary>
    /// Cada texto guardado con el usuario al que corresponde (su clave y su nombre y apellido); lo que no es de un usuario, consigo mismo.
    /// Sirve para agrupar por persona y para armar la lista de un filtro con sólo los usuarios que aparecen en los datos.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, UsuarioDeFiltro>> ResolverAsync(IEnumerable<string?> guardados, CancellationToken ct)
    {
        var indice = await IndiceAsync(ct);
        var resultado = new Dictionary<string, UsuarioDeFiltro>(StringComparer.Ordinal);
        foreach (var g in guardados.Where(g => !string.IsNullOrWhiteSpace(g)).Select(g => g!).Distinct(StringComparer.Ordinal))
        {
            resultado[g] = indice.TryGetValue(g.Trim(), out var f)
                ? new UsuarioDeFiltro(f.Clave, Texto(f))
                : new UsuarioDeFiltro(g.Trim(), g.Trim());
        }
        return Desambiguar(resultado);
    }

    /// <summary>Todos los usuarios de la cooperativa para un filtro: primero los activos, por nombre.</summary>
    public async Task<IReadOnlyList<UsuarioDeFiltro>> UsuariosAsync(bool incluirInactivos, CancellationToken ct)
    {
        var filas = (await FilasAsync(ct)).Where(f => f.Clave.Length > 0 && (incluirInactivos || f.Activo)).ToList();
        var lista = filas.DistinctBy(f => f.Clave, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(f => f.Clave, f => new UsuarioDeFiltro(f.Clave, Texto(f)), StringComparer.OrdinalIgnoreCase);
        var inactivos = filas.Where(f => !f.Activo).Select(f => f.Clave).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Desambiguar(lista).Values
            .Select(u => inactivos.Contains(u.Clave) ? u with { Texto = u.Texto + " (inactivo)" } : u)
            .OrderBy(u => u.Texto, StringComparer.Create(FormatoDelProducto.Cultura, true)).ToList();
    }

    private static string Texto(Fila f) => f.NombreCompleto.Length > 0 ? f.NombreCompleto : f.Clave;

    /// <summary>Dos usuarios distintos con el mismo nombre y apellido se leen con su clave al lado.</summary>
    private static Dictionary<string, UsuarioDeFiltro> Desambiguar(Dictionary<string, UsuarioDeFiltro> lista)
    {
        var repetidos = lista.Values.DistinctBy(u => u.Clave, StringComparer.OrdinalIgnoreCase)
            .GroupBy(u => u.Texto, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (repetidos.Count == 0) return lista;
        return lista.ToDictionary(kv => kv.Key,
            kv => repetidos.Contains(kv.Value.Texto) && kv.Value.Texto != kv.Value.Clave ? kv.Value with { Texto = $"{kv.Value.Texto} ({kv.Value.Clave})" } : kv.Value,
            lista.Comparer);
    }
}

/// <summary>
/// Los usuarios de la cooperativa para el selector común de los filtros (2026-12-20): se leen con su nombre y apellido y viaja su clave. Con
/// <see cref="IncluirInactivos"/>, también los inactivos (para consultar lo que hicieron antes). (nuevo)
/// </summary>
public sealed record UsuariosParaFiltroQuery(bool IncluirInactivos = true) : MediatR.IRequest<Models.Result<IReadOnlyList<UsuarioDeFiltro>>>;

public sealed class UsuariosParaFiltroQueryHandler(ClavesDeUsuario claves)
    : MediatR.IRequestHandler<UsuariosParaFiltroQuery, Models.Result<IReadOnlyList<UsuarioDeFiltro>>>
{
    public async Task<Models.Result<IReadOnlyList<UsuarioDeFiltro>>> Handle(UsuariosParaFiltroQuery request, CancellationToken ct) =>
        Models.Result.Success(await claves.UsuariosAsync(request.IncluirInactivos, ct));
}
