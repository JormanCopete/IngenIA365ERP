namespace IngenIA365ERP.Domain.Accounting.Budgeting;

/// <summary>A qué cuentas, sucursal y centro aplica algo del presupuesto: una regla de proyección o un responsable (feature 042).</summary>
public readonly record struct AlcanceDeCuentas(string Prefijo, int? Sucursal, int? Centro)
{
    public bool Cubre(string cuenta, int? sucursal, int? centro) =>
        cuenta.StartsWith(Prefijo, StringComparison.Ordinal) && (Sucursal is null || Sucursal == sucursal) && (Centro is null || Centro == centro);

    /// <summary>
    /// De lo general a lo particular: manda el código más largo; a igual código, primero la que dice sucursal y centro, después sucursal y por último centro.
    /// Es un orden total: sólo empatan dos con el mismo alcance, y ésas se rechazan al guardar.
    /// </summary>
    public int Especificidad => Prefijo.Length * 4 + (Sucursal is null ? 0 : 2) + (Centro is null ? 0 : 1);
}

public static class SeleccionDeRegla
{
    /// <summary>La que gana para una cuenta, o nulo si ninguna aplica.</summary>
    public static T? Para<T>(IEnumerable<T> reglas, Func<T, AlcanceDeCuentas> alcance, string cuenta, int? sucursal, int? centro) where T : class =>
        reglas.Where(r => alcance(r).Cubre(cuenta, sucursal, centro)).MaxBy(r => alcance(r).Especificidad);

    /// <summary>El primer alcance que está dos veces, o nulo.</summary>
    public static AlcanceDeCuentas? Repetido(IEnumerable<AlcanceDeCuentas> alcances)
    {
        var vistos = new HashSet<AlcanceDeCuentas>();
        foreach (var a in alcances) if (!vistos.Add(a)) return a;
        return null;
    }
}
