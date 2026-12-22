namespace IngenIA365ERP.Domain.Assistant;

/// <summary>Lo que consumió una llamada al modelo, en tokens, tal como lo informa el proveedor (feature 041, FR-062).</summary>
/// <param name="Entrada">Entrada sin caché.</param>
/// <param name="EscrituraDeCache">Entrada que quedó guardada en la caché.</param>
/// <param name="LecturaDeCache">Entrada servida desde la caché.</param>
/// <param name="Salida">Salida, con lo que el modelo pensó incluido.</param>
public readonly record struct ConsumoDelModelo(int Entrada, int EscrituraDeCache, int LecturaDeCache, int Salida)
{
    /// <summary>Todo lo que entró: decide el tramo de la tarifa.</summary>
    public int EntradaTotal => Entrada + EscrituraDeCache + LecturaDeCache;

    public static ConsumoDelModelo operator +(ConsumoDelModelo a, ConsumoDelModelo b) =>
        new(a.Entrada + b.Entrada, a.EscrituraDeCache + b.EscrituraDeCache, a.LecturaDeCache + b.LecturaDeCache, a.Salida + b.Salida);
}

/// <summary>Los precios de un modelo por millón de tokens, en dólares, con su tramo de peticiones largas.</summary>
public sealed record TarifaDelModelo(
    decimal Entrada, decimal EscrituraDeCache, decimal LecturaDeCache, decimal Salida,
    int? DesdeTokensLargos = null, decimal FactorDeLargos = 1m)
{
    private const decimal Millon = 1_000_000m;

    /// <summary>El costo de <b>una</b> llamada: el tramo se juzga por petición, así que el de varias es la suma de cada una.</summary>
    public decimal Costo(ConsumoDelModelo c)
    {
        var bruto = (c.Entrada * Entrada + c.EscrituraDeCache * EscrituraDeCache + c.LecturaDeCache * LecturaDeCache + c.Salida * Salida) / Millon;
        return decimal.Round(DesdeTokensLargos is { } desde && c.EntradaTotal > desde ? bruto * FactorDeLargos : bruto, 8);
    }
}

/// <summary>Por qué el asistente responde en un nivel menor o no responde.</summary>
public enum LimiteDelAsistente
{
    Ninguno = 0,
    TopeDelMes = 1,
    TopeDelProveedor = 2,
    TopeDeLaPlataforma = 3,
    PreguntasDelDia = 4,
}

/// <summary>Con qué nivel se responde una pregunta, o por qué no se responde.</summary>
public sealed record DecisionDeUso(int Nivel, LimiteDelAsistente Limite)
{
    public bool Responde => Nivel > 0;
}

/// <summary>Lo que hace falta para decidir el nivel de una pregunta.</summary>
public sealed record SituacionDeUso(
    int NivelDeLaCooperativa, int NivelDelProveedor, bool PuedeLeerDatos,
    decimal GastoDelMes, decimal TopeDeLaCooperativa, decimal? TopeDelProveedor, bool DetenerAlTope,
    decimal GastoDeLaPlataforma, decimal? TopeDeLaPlataforma,
    int PreguntasDeHoy, int PreguntasPorDia);

/// <summary>
/// Decide el nivel efectivo y aplica los topes, de adentro hacia afuera (feature 041, FR-060 a FR-064). Puro. El tope de la cooperativa hace
/// lo que ella eligió; el del proveedor y el de la plataforma detienen.
/// </summary>
public static class ReglasDeUsoDelAsistente
{
    public const decimal FraccionDeAviso = 0.8m;

    public static DecisionDeUso Decidir(SituacionDeUso s)
    {
        if (s.TopeDeLaPlataforma is { } global && s.GastoDeLaPlataforma >= global) return new(0, LimiteDelAsistente.TopeDeLaPlataforma);
        if (s.TopeDelProveedor is { } duro && s.GastoDelMes >= duro) return new(0, LimiteDelAsistente.TopeDelProveedor);
        if (s.PreguntasDeHoy >= s.PreguntasPorDia) return new(0, LimiteDelAsistente.PreguntasDelDia);

        var nivel = Math.Min(ParametrosDelAsistente.NivelMasAltoDisponible, Math.Min(s.NivelDeLaCooperativa, s.NivelDelProveedor));
        if (!s.PuedeLeerDatos) nivel = Math.Min(nivel, 1);
        nivel = Math.Max(nivel, 1);

        if (s.GastoDelMes < s.TopeDeLaCooperativa) return new(nivel, LimiteDelAsistente.Ninguno);
        return s.DetenerAlTope ? new(0, LimiteDelAsistente.TopeDelMes) : new(1, LimiteDelAsistente.TopeDelMes);
    }

    /// <summary>¿El gasto cruzó el 80 % del tope de la cooperativa sin llegar a él?</summary>
    public static bool CercaDelTope(decimal gasto, decimal tope) => tope > 0 && gasto >= tope * FraccionDeAviso && gasto < tope;
}
