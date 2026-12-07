using IngenIA365ERP.Domain.Enums.Integration;

namespace IngenIA365ERP.Application.Integration.Inbound;

/// <summary>Lo que se decidió del aviso al sistema externo y por qué no se avisa, si no se avisa.</summary>
public sealed record DecisionDeAviso(bool Avisar, string? Motivo)
{
    public static readonly DecisionDeAviso Si = new(true, null);

    public static DecisionDeAviso No(string motivo) => new(false, motivo);
}

/// <summary>Los motivos de «sin aviso» tal como los ve el integrador (contrato §3, <c>aviso.motivo</c>).</summary>
public static class MotivosDeSinAviso
{
    /// <summary><c>Transporte.AvisoAlSistemaExterno</c> está apagado en la cooperativa.</summary>
    public const string AvisoApagado = "AvisoApagado";

    /// <summary>El cliente está en «nunca avisar».</summary>
    public const string PoliticaDelCliente = "PoliticaDelCliente";

    /// <summary>El cliente deja decidir a la petición y ésta no lo pidió.</summary>
    public const string NoLoPidio = "NoLoPidio";

    /// <summary>El servicio no tiene un conector ligado: no hay a quién avisar.</summary>
    public const string ServicioSinConector = "ServicioSinConector";

    /// <summary>I5: un registro de recaudo no crea cargo de servicio, así que no hay aviso.</summary>
    public const string PorRecaudo = "PorRecaudo";

    /// <summary>El conector del servicio no tiene versión vigente o la venta no tiene oficina.</summary>
    public const string SinConector = "SinConector";

    /// <summary>El cargo no quedó pagado con la venta (no debería pasar con un medio de contado).</summary>
    public const string CargoNoPagado = "CargoNoPagado";
}

/// <summary>
/// Si una transacción entrante avisa al sistema externo (feature 033, FR-030 a FR-032; plan §3.5). <b>Pura y la única</b>: la usa el
/// procesador antes de confirmar la venta. El parámetro interno manda sobre la petición (decisión del dueño):
/// <list type="number">
/// <item>con el aviso apagado en la cooperativa, nunca;</item>
/// <item>con la política del cliente en <see cref="InboundNoticePolicy.Never"/> o <see cref="InboundNoticePolicy.Always"/>, lo que diga la
/// política, pida lo que pida la petición;</item>
/// <item>con <see cref="InboundNoticePolicy.PerRequest"/>, sólo si la petición trae <c>notificarSistemaExterno = true</c> (ausente es «no»).</item>
/// </list>
/// </summary>
public static class DecisionDeAvisoEntrante
{
    public static DecisionDeAviso Decidir(bool avisoEncendido, InboundNoticePolicy politica, bool? pedidoEnLaPeticion)
    {
        if (!avisoEncendido) return DecisionDeAviso.No(MotivosDeSinAviso.AvisoApagado);
        return politica switch
        {
            InboundNoticePolicy.Always => DecisionDeAviso.Si,
            InboundNoticePolicy.PerRequest => pedidoEnLaPeticion == true ? DecisionDeAviso.Si : DecisionDeAviso.No(MotivosDeSinAviso.NoLoPidio),
            _ => DecisionDeAviso.No(MotivosDeSinAviso.PoliticaDelCliente),
        };
    }
}

/// <summary>
/// La decisión del aviso de la transacción entrante que se está procesando en este ámbito (feature 033, research «Aviso»). Scoped: el
/// procesador la llena antes de confirmar la venta y <c>EmisionDeSolicitudDeConector</c> la lee en la misma unidad de trabajo; fuera de una
/// transacción entrante está vacía y todo sigue igual.
/// </summary>
public sealed class ContextoDeAvisoEntrante
{
    /// <summary>Nulo: no hay transacción entrante en curso o sí se avisa. Con valor: no se avisa, por este motivo.</summary>
    public string? NoAvisarPor { get; set; }
}
