using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Domain.Accounting.Budgeting;

/// <summary>Desde cuánto se señala una diferencia: porcentajes de lo presupuestado y un mínimo en pesos.</summary>
public sealed record UmbralesDePresupuesto(decimal Atencion, decimal Desviacion, decimal MinimoEnPesos);

/// <summary>Lo que dice el semáforo de una cuenta. <see cref="Tono"/>: <c>ok</c>, <c>aviso</c>, <c>alerta</c> o vacío.</summary>
public sealed record SenalDePresupuesto(string Estado, string Efecto, string Tono)
{
    public bool PideAtencion => Tono is SemaforoDePresupuesto.Aviso or SemaforoDePresupuesto.Alerta;
}

/// <summary>
/// Si lo ejecutado va bien o mal contra lo presupuestado (feature 042, H10): vender más es favorable y gastar más no, así que el signo de la diferencia
/// no basta. Sólo una diferencia desfavorable enciende el semáforo; en las cuentas de balance, que no son ni ingreso ni gasto, cualquiera de las dos. (nuevo)
/// </summary>
public static class SemaforoDePresupuesto
{
    public const string Bien = "ok", Aviso = "aviso", Alerta = "alerta";
    public const string EnLoPrevisto = "En lo previsto", Atencion = "Atención", Desviada = "Desviada", SinPresupuesto = "Sin presupuesto";
    public const string Favorable = "Favorable", Desfavorable = "Desfavorable";

    /// <summary>+1 si más es mejor (ingresos), −1 si menos es mejor (gastos y costos), 0 si no aplica. Una devolución resta: va al revés que su clase.</summary>
    public static int Sentido(string codigo, AccountNature naturaleza) => codigo.Length == 0 ? 0 : codigo[0] switch
    {
        '4' or '5' or '6' or '7' => naturaleza == AccountNature.Credit ? 1 : -1,
        _ => 0,
    };

    public static decimal? PorcentajeDeDiferencia(decimal presupuestado, decimal ejecutado) =>
        presupuestado == 0m ? null : Math.Round((ejecutado - presupuestado) / Math.Abs(presupuestado) * 100m, 2, MidpointRounding.AwayFromZero);

    public static SenalDePresupuesto Evaluar(int sentido, decimal presupuestado, decimal ejecutado, UmbralesDePresupuesto umbrales)
    {
        var diferencia = ejecutado - presupuestado;
        if (presupuestado == 0m && ejecutado == 0m) return new(string.Empty, string.Empty, string.Empty);
        var efecto = diferencia == 0m || sentido == 0 ? string.Empty : diferencia * sentido > 0m ? Favorable : Desfavorable;
        var chica = Math.Abs(diferencia) < umbrales.MinimoEnPesos;
        // Un 0 % diría que no se ha gastado nada; aquí se gastó sin haberlo previsto.
        if (presupuestado == 0m) return new(SinPresupuesto, efecto, efecto == Favorable || chica ? string.Empty : Aviso);
        var porcentaje = Math.Abs(diferencia) / Math.Abs(presupuestado) * 100m;
        if (efecto == Favorable || diferencia == 0m || chica || porcentaje < umbrales.Atencion) return new(EnLoPrevisto, efecto, Bien);
        return porcentaje >= umbrales.Desviacion ? new(Desviada, efecto, Alerta) : new(Atencion, efecto, Aviso);
    }
}
