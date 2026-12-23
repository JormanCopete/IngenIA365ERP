using IngenIA365ERP.Domain.Common.Parametros;
using static IngenIA365ERP.Domain.Common.Parametros.CatalogoDeParametros;
using static IngenIA365ERP.Domain.Common.Parametros.EntregaDelComercio;

namespace IngenIA365ERP.Domain.Accounting.Budgeting;

/// <summary>
/// Catálogo cerrado de las claves <c>PRE</c> (feature 042, plan §7): quién aprueba, si hay responsables por área y desde cuánto una diferencia es
/// una desviación. Todo nace como funcionaba antes: una sola persona elabora y aprueba, y sin responsables. (nuevo)
/// </summary>
public static class ParametrosDePresupuesto
{
    public const string Modulo = "PRE";
    public const string Permiso = "Accounting.Budget.Configure";

    public const string ExigeOtroAprobador = "Presupuesto.ExigeOtroAprobador";
    public const string UsaResponsables = "Presupuesto.UsaResponsables";
    public const string UmbralDeAtencion = "Presupuesto.UmbralDeAtencion";
    public const string UmbralDeDesviacion = "Presupuesto.UmbralDeDesviacion";
    public const string DesviacionMinima = "Presupuesto.DesviacionMinima";
    public const string Redondeo = "Presupuesto.Redondeo";

    public static IReadOnlyList<DefinicionDeParametro> Definiciones { get; } =
    [
        SiNo(Modulo, ExigeOtroAprobador, "Quien elaboró o envió el presupuesto no puede aprobarlo: tiene que ser otra persona.", false, I1) with { PermisoAdicional = Permiso },
        SiNo(Modulo, UsaResponsables,
            "Cada responsable sólo cambia sus cuentas, sucursal o centro, y el presupuesto se envía para que lo aprueben o lo devuelvan. Apagado, se elabora y se aprueba sin ese paso.",
            false, I1) with { PermisoAdicional = Permiso },
        NumeroDecimal(Modulo, UmbralDeAtencion, "Desde qué porcentaje de diferencia con lo presupuestado una cuenta sale en «Atención».", "5", I1) with { PermisoAdicional = Permiso },
        NumeroDecimal(Modulo, UmbralDeDesviacion, "Desde qué porcentaje de diferencia con lo presupuestado una cuenta sale como «Desviada».", "10", I1) with { PermisoAdicional = Permiso },
        NumeroDecimal(Modulo, DesviacionMinima, "Diferencias de menos de estos pesos no se señalan, sea cual sea su porcentaje.", "0", I1) with { PermisoAdicional = Permiso },
        Eleccion(Modulo, Redondeo, "A cuántos pesos se redondean los meses de una proyección nueva.", ["1", "1000"], "1", I1) with { PermisoAdicional = Permiso },
    ];
}
