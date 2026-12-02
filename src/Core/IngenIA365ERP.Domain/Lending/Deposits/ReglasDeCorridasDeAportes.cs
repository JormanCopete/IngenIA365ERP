using IngenIA365ERP.Domain.Enums.Lending;

namespace IngenIA365ERP.Domain.Lending.Deposits;

/// <summary>
/// Las reglas puras de las corridas masivas de aportes (2026-12-01, pedido del dueño): el mes desde el que rige una actualización, la cuota nueva de cada
/// cuenta según la acción y los motivos por los que una cuenta o un asociado queda fuera. Sin base de datos: las usan la vista previa, la aplicación y las
/// pruebas. (nuevo)
/// </summary>
public static class ReglasDeCorridasDeAportes
{
    public const string CodigoRigeDesdeInvalido = "Lending.ContributionBulk.EffectiveFromInvalid";
    public const string CodigoDatosInvalidos = "Lending.ContributionBulk.InvalidData";

    /// <summary>El tope del porcentaje de una actualización (en puntos, hacia arriba o hacia abajo).</summary>
    public const decimal PorcentajeMaximo = 100m;

    /// <summary>Los motivos de una cuenta o un asociado que queda fuera (códigos cortos; la pantalla los traduce).</summary>
    public static class Motivos
    {
        public const string SinCambio = "NoChange";
        public const string SigueLaLinea = "FollowsLine";
        public const string NoCobra = "NoInstallment";
        public const string CuentaCerrada = "AccountClosed";
        public const string CuentaInexistente = "AccountNotFound";
        public const string OtraLinea = "OtherLine";
        public const string Repetida = "Duplicated";
        public const string Cambiada = "ChangedSincePreview";
        public const string EnOtraProgramada = "ScheduledInOtherRun";
        public const string FueraDeAlcance = "OutOfScope";
        public const string ConCuotaNueva = "InstallmentGenerated";
        public const string YaTieneCuenta = "AlreadyHasAccount";
        public const string NumeroEnUso = "NumberInUse";
        public const string SinOficina = "NoOffice";
        public const string SinDatos = "MemberDataIncomplete";
        public const string NoAsociado = "NotAssociate";
        public const string Retirado = "Withdrawn";
        public const string Fallecido = "Deceased";
        public const string RetiroEnTramite = "WithdrawalInProgress";
    }

    /// <summary>El primer día del mes de <paramref name="fecha"/>.</summary>
    public static DateOnly InicioDelMes(DateOnly fecha) => new(fecha.Year, fecha.Month, 1);

    /// <summary>«Rige desde» es el primer día de un mes, no anterior al mes en curso.</summary>
    public static ProblemaDeCartera? ValidarRigeDesde(DateOnly desde, DateOnly hoy)
    {
        if (desde.Day != 1)
            return ProblemaDeCartera.Con(CodigoRigeDesdeInvalido, "La actualización rige desde el primer día de un mes.", "effectiveFrom", desde);
        return desde < InicioDelMes(hoy)
            ? ProblemaDeCartera.Con(CodigoRigeDesdeInvalido, $"La actualización no puede regir desde un mes anterior al actual ({InicioDelMes(hoy):MM/yyyy}).",
                "effectiveFrom", desde)
            : null;
    }

    /// <summary>¿Queda programada? Sí, si el mes todavía no empieza.</summary>
    public static bool Programada(DateOnly desde, DateOnly hoy) => desde > InicioDelMes(hoy);

    /// <summary>Los datos de una actualización: el valor de «poner» (≥ 0), el porcentaje de «subir o bajar» (distinto de cero, dentro del tope) y el canal de «sólo el canal».</summary>
    public static ProblemaDeCartera? ValidarActualizacion(ContributionInstallmentAction accion, decimal? valor, decimal? porcentaje, RepaymentChannel? canal) =>
        accion switch
        {
            ContributionInstallmentAction.SetAmount when valor is not { } v || v < 0m =>
                ProblemaDeCartera.Con(CodigoDatosInvalidos, "Diga la cuota nueva: cero o más (cero = la cuenta no cobra cuota).", "amount", valor),
            ContributionInstallmentAction.ChangePercent when porcentaje is not { } p || p == 0m || Math.Abs(p) > PorcentajeMaximo =>
                ProblemaDeCartera.Con(CodigoDatosInvalidos, $"Diga el porcentaje: distinto de cero y entre -{PorcentajeMaximo:0} y {PorcentajeMaximo:0}.", "percent",
                    porcentaje),
            ContributionInstallmentAction.KeepAmount when canal is null =>
                ProblemaDeCartera.Con(CodigoDatosInvalidos, "Para cambiar sólo el canal de pago, elija el canal nuevo.", "repaymentChannel", null),
            _ when !Enum.IsDefined(accion) => ProblemaDeCartera.Con(CodigoDatosInvalidos, "La acción no existe.", "action", accion),
            _ => null,
        };

    /// <summary>Lo que una actualización decide de una cuenta: su cuota propia nueva (nula = sigue la línea) y su canal, o el motivo por el que queda fuera.</summary>
    public sealed record CuotaNueva(decimal? Propia, RepaymentChannel? Canal, string? Omision);

    /// <summary>
    /// La cuota propia nueva de una cuenta (<paramref name="actual"/> nula = sigue la línea) y su canal. Poner un valor lo deja como cuota propia; el
    /// porcentaje se aplica sólo a una cuota propia mayor que cero, con el redondeo de la línea; seguir la línea quita la cuota propia; «sólo el canal» no
    /// toca la cuota. Si nada cambia, queda fuera como <see cref="Motivos.SinCambio"/>.
    /// </summary>
    public static CuotaNueva Decidir(ContributionInstallmentAction accion, decimal? actual, RepaymentChannel? canalActual, decimal? valor, decimal? porcentaje,
        RepaymentChannel? canalNuevo, decimal unidadDeRedondeo, RoundingMode redondeo)
    {
        var canal = canalNuevo ?? canalActual;
        decimal? propia;
        switch (accion)
        {
            case ContributionInstallmentAction.SetAmount:
                propia = valor;
                break;
            case ContributionInstallmentAction.ChangePercent:
                if (actual is null) return new CuotaNueva(actual, canalActual, Motivos.SigueLaLinea);
                if (actual == 0m) return new CuotaNueva(actual, canalActual, Motivos.NoCobra);
                propia = CuotasDeAportes.Redondear(actual.Value * (1m + porcentaje!.Value / 100m), unidadDeRedondeo, redondeo);
                if (propia < 0m) propia = 0m;
                break;
            case ContributionInstallmentAction.FollowLine:
                propia = null;
                break;
            default:
                propia = actual;
                break;
        }
        return propia == actual && canal == canalActual
            ? new CuotaNueva(actual, canalActual, Motivos.SinCambio)
            : new CuotaNueva(propia, canal, null);
    }
}
