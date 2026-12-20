using IngenIA365ERP.Shared.Services.Recaudo;

namespace IngenIA365ERP.Shared.Services.Cartera;

/// <summary>Un rubro de la cuota, como lo lee la persona.</summary>
public enum RubroDeCuota
{
    Capital,
    Corriente,
    Mora,
    Seguro,
    Administracion,
    Otros,
}

/// <summary>
/// 2026-12-20 (pedido del dueño): en el estado de cuenta de la nota de ajuste, «Ver cuotas» muestra todos los rubros de las cuotas pendientes y deja marcar
/// los rubros y las cuotas que se quieren; la línea toma la suma de lo marcado como valor libre. Cartera la reparte en la prelación del crédito, como
/// siempre: marcar no aplica rubro por rubro. Por defecto van marcados todos los rubros y las cuotas vencidas (o que vencen hoy). Pura.
/// </summary>
public sealed class SeleccionDeRubros
{
    public static readonly IReadOnlyList<(RubroDeCuota Rubro, string Nombre)> Rubros =
    [
        (RubroDeCuota.Capital, "Capital"), (RubroDeCuota.Corriente, "Interés corriente"), (RubroDeCuota.Mora, "Interés de mora"),
        (RubroDeCuota.Seguro, "Seguro"), (RubroDeCuota.Administracion, "Administración"), (RubroDeCuota.Otros, "Otros"),
    ];

    /// <summary>Una cuota pendiente con sus rubros.</summary>
    public sealed record Cuota(CuotaDeObligacionDto Dto, RubrosDeCuota Rubros)
    {
        public bool Vencida => Dto.Status is "PastDue" or "DueToday";
    }

    private readonly HashSet<RubroDeCuota> _rubros = [.. Rubros.Select(r => r.Rubro)];
    private readonly HashSet<int> _cuotas;

    public SeleccionDeRubros(IEnumerable<CuotaDeObligacionDto> cuotas)
    {
        ArgumentNullException.ThrowIfNull(cuotas);
        Cuotas = [.. cuotas.Where(q => q.Status is not ("Paid" or "Covered")).OrderBy(q => q.Number).Select(q => new Cuota(q, RubrosDeCuota.De(q)))];
        _cuotas = [.. Cuotas.Where(c => c.Vencida).Select(c => c.Dto.Number)];
    }

    /// <summary>Las cuotas pendientes (vencidas, que vencen hoy y por vencer), en orden.</summary>
    public IReadOnlyList<Cuota> Cuotas { get; }

    public bool RubroMarcado(RubroDeCuota rubro) => _rubros.Contains(rubro);

    public void MarcarRubro(RubroDeCuota rubro, bool marcado)
    {
        if (marcado) _rubros.Add(rubro);
        else _rubros.Remove(rubro);
    }

    public bool CuotaMarcada(int numero) => _cuotas.Contains(numero);

    public void MarcarCuota(int numero, bool marcada)
    {
        if (marcada) _cuotas.Add(numero);
        else _cuotas.Remove(numero);
    }

    /// <summary>Lo marcado de una cuota: la suma de sus rubros marcados (cero si la cuota no va).</summary>
    public decimal DeLaCuota(Cuota cuota)
    {
        ArgumentNullException.ThrowIfNull(cuota);
        return CuotaMarcada(cuota.Dto.Number) ? _rubros.Sum(cuota.Rubros.Valor) : 0m;
    }

    /// <summary>Lo que va a la línea: los rubros marcados de las cuotas marcadas.</summary>
    public decimal Suma => Cuotas.Sum(DeLaCuota);

    /// <summary>Un rubro en las cuotas marcadas (lo que sumaría si se marca).</summary>
    public decimal DelRubro(RubroDeCuota rubro) => Cuotas.Where(c => CuotaMarcada(c.Dto.Number)).Sum(c => c.Rubros.Valor(rubro));
}
