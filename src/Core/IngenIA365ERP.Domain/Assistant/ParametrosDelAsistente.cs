using IngenIA365ERP.Domain.Common.Parametros;
using static IngenIA365ERP.Domain.Common.Parametros.CatalogoDeParametros;
using static IngenIA365ERP.Domain.Common.Parametros.EntregaDelComercio;

namespace IngenIA365ERP.Domain.Assistant;

/// <summary>
/// Catálogo cerrado de las claves <c>ASISTENTE</c> (feature 041, FR-061): lo que cada cooperativa decide de su asistente. Ninguna sube por
/// encima de lo que el proveedor fijó para ella (<c>ADM_AssistantTenantSettings</c>): se toma siempre el menor de los dos.
/// </summary>
public static class ParametrosDelAsistente
{
    public const string Modulo = "ASISTENTE";

    public const string Encendido = "Asistente.Encendido";
    public const string NivelMaximo = "Asistente.NivelMaximo";
    public const string TopeMensualUsd = "Asistente.TopeMensualUsd";
    public const string PreguntasPorUsuarioAlDia = "Asistente.PreguntasPorUsuarioAlDia";
    public const string AlLlegarAlTope = "Asistente.AlLlegarAlTope";
    public const string GuardarTexto = "Asistente.GuardarTexto";
    public const string RetencionEnDias = "Asistente.RetencionEnDias";

    public const string SeguirEnNivel1 = "SeguirEnNivel1";
    public const string Detener = "Detener";

    /// <summary>El nivel más alto que existe en esta entrega (A1: guiar y explicar).</summary>
    public const int NivelMasAltoDisponible = 2;

    public static IReadOnlyList<DefinicionDeParametro> Definiciones { get; } =
    [
        SiNo(Modulo, Encendido,
            "Asistente encendido: con Sí, quien tenga el permiso de usarlo ve el botón «Asistente». Requiere que el proveedor haya habilitado el módulo.",
            false, I1),
        Eleccion(Modulo, NivelMaximo,
            "Hasta dónde ayuda el asistente: 1 guía de uso (no lee datos), 2 además explica los informes y el estado de cuenta que el usuario puede ver.",
            ["1", "2"], "2", I1),
        NumeroDecimal(Modulo, TopeMensualUsd,
            "Tope de gasto del asistente en el mes, en dólares. Al 80 % se avisa; al 100 % pasa lo que diga «Al llegar al tope».", "5", I1) with { Maximo = 10000 },
        Entero(Modulo, PreguntasPorUsuarioAlDia, "Cuántas preguntas puede hacer cada usuario al día.", "30", I1) with { Minimo = 1, Maximo = 1000 },
        Eleccion(Modulo, AlLlegarAlTope,
            "Al llegar al tope del mes: SeguirEnNivel1 (sigue guiando, pero deja de leer datos) o Detener (no responde hasta el mes siguiente).",
            [SeguirEnNivel1, Detener], SeguirEnNivel1, I1),
        SiNo(Modulo, GuardarTexto,
            "Guardar el texto de las conversaciones para que cada usuario vea su historial. Con No, sólo quedan las cifras de uso.", true, I1),
        Entero(Modulo, RetencionEnDias,
            "Días que se conserva el texto de las conversaciones. Al vencer se borra el texto y quedan las cifras de uso.", "90", I1) with { Minimo = 1, Maximo = 3650 },
    ];
}
