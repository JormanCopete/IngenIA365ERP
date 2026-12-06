using IngenIA365ERP.Application.Common.Integration.Lending;

namespace IngenIA365ERP.Application.Common.Integration.Adjustments;

// 2026-12-04 (feature 035, T033; FR-018): cada movimiento que deja una nota de ajuste muestra el número de la nota y su motivo. Cartera y Captaciones ya guardan
// el número sin conocer la nota: el recibo sin caja de la nota paga con el medio de la clase Adjustment y su referencia es el número de la nota (la misma que
// cruza el puente; no se cambia). El motivo es de la nota y lo da este puerto, que implementan las notas (Application/AjustesDeCartera): así el contrato de
// obligaciones y el de cuentas no cambian (su huella incluye el recibo entero) y Cartera no lee tablas AJU_. (nuevo)

/// <summary>Lo que las notas de ajuste ofrecen a los módulos que muestran sus movimientos. (nuevo)</summary>
public interface INotasDeAjusteEnLosMovimientos
{
    /// <summary>
    /// El motivo de cada nota por su número: el nombre del motivo o, si la nota no tiene, su justificación recortada. Un número que no es de una nota no viene.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> MotivosAsync(IReadOnlyCollection<string> numeros, CancellationToken ct);
}

/// <summary>
/// Cómo se reconoce y se nombra el movimiento de una nota de ajuste en un libro (créditos y cuentas): la operación pagó con el medio de la clase
/// <see cref="ClaseDeMedioDeRecaudo.Adjustment"/> y la referencia del medio es el número de la nota; su reverso (la anulación de la nota) cita esa operación.
/// Pura. (nuevo)
/// </summary>
public static class MovimientosDeNotasDeAjuste
{
    /// <summary>La clase del medio tal como la guardan <c>LoanOperation</c> y <c>MemberAccountOperation</c> (<c>PaymentMeansClass</c>).</summary>
    public const string ClaseDelMedio = nameof(ClaseDeMedioDeRecaudo.Adjustment);

    /// <summary>El largo máximo de la justificación cuando la nota no tiene motivo.</summary>
    public const int LargoDeLaJustificacion = 120;

    /// <summary>Una operación del libro con lo que hace falta para reconocer la nota.</summary>
    public sealed record OperacionConMedio(long Id, string? ClaseDelMedio, string? ReferenciaDelMedio, long? Reversa);

    /// <summary>La nota de una operación: su número y si la operación es su anulación.</summary>
    public sealed record NotaDeLaOperacion(string Numero, bool Anulacion);

    /// <summary>¿La operación pagó con el medio de una nota? (la clase <c>Adjustment</c> y una referencia).</summary>
    public static bool EsDeNota(string? claseDelMedio, string? referencia) =>
        string.Equals(claseDelMedio, ClaseDelMedio, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(referencia);

    /// <summary>
    /// La nota de cada operación que la tiene: la propia si pagó con el medio de una nota, o la de la operación que reversa (la anulación de la nota), que se
    /// busca en <paramref name="originales"/> por su <c>Id</c>.
    /// </summary>
    public static IReadOnlyDictionary<long, NotaDeLaOperacion> Notas(IEnumerable<OperacionConMedio> operaciones,
        IReadOnlyDictionary<long, OperacionConMedio> originales)
    {
        ArgumentNullException.ThrowIfNull(operaciones);
        ArgumentNullException.ThrowIfNull(originales);
        var notas = new Dictionary<long, NotaDeLaOperacion>();
        foreach (var o in operaciones)
        {
            if (o.Reversa is { } r && originales.TryGetValue(r, out var original) && EsDeNota(original.ClaseDelMedio, original.ReferenciaDelMedio))
                notas[o.Id] = new NotaDeLaOperacion(original.ReferenciaDelMedio!.Trim(), Anulacion: true);
            else if (o.Reversa is null && EsDeNota(o.ClaseDelMedio, o.ReferenciaDelMedio))
                notas[o.Id] = new NotaDeLaOperacion(o.ReferenciaDelMedio!.Trim(), Anulacion: false);
        }
        return notas;
    }

    /// <summary>El texto del movimiento: «Nota de ajuste AJ-000012 · Motivo» o «Anulación de la nota de ajuste AJ-000012 · Motivo».</summary>
    public static string Texto(NotaDeLaOperacion nota, string? motivo)
    {
        ArgumentNullException.ThrowIfNull(nota);
        var cabeza = nota.Anulacion ? $"Anulación de la nota de ajuste {nota.Numero}" : $"Nota de ajuste {nota.Numero}";
        return string.IsNullOrWhiteSpace(motivo) ? cabeza : $"{cabeza} · {motivo.Trim()}";
    }

    /// <summary>El motivo que muestra el movimiento: el nombre del motivo o, sin motivo, la justificación recortada.</summary>
    public static string Motivo(string? nombreDelMotivo, string? justificacion)
    {
        if (!string.IsNullOrWhiteSpace(nombreDelMotivo)) return nombreDelMotivo.Trim();
        var texto = (justificacion ?? string.Empty).Trim();
        return texto.Length <= LargoDeLaJustificacion ? texto : string.Concat(texto.AsSpan(0, LargoDeLaJustificacion - 1), "…");
    }

    /// <summary>
    /// Los textos por operación: reconoce las notas (<see cref="Notas"/>), pide sus motivos al puerto una sola vez y arma cada texto. Sin notas no consulta.
    /// </summary>
    public static async Task<IReadOnlyDictionary<long, string>> TextosAsync(IEnumerable<OperacionConMedio> operaciones,
        IReadOnlyDictionary<long, OperacionConMedio> originales, INotasDeAjusteEnLosMovimientos puerto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(puerto);
        var notas = Notas(operaciones, originales);
        if (notas.Count == 0) return new Dictionary<long, string>();
        var motivos = await puerto.MotivosAsync(notas.Values.Select(n => n.Numero).Distinct(StringComparer.Ordinal).ToList(), ct);
        return notas.ToDictionary(n => n.Key, n => Texto(n.Value, motivos.GetValueOrDefault(n.Value.Numero)));
    }
}
