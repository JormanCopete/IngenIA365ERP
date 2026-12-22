using IngenIA365ERP.Domain.Common.Parametros;
using static IngenIA365ERP.Domain.Common.Parametros.CatalogoDeParametros;
using static IngenIA365ERP.Domain.Common.Parametros.EntregaDelComercio;

namespace IngenIA365ERP.Domain.Transport;

/// <summary>
/// Catálogo cerrado de las claves <c>TRN</c> (pedido del dueño del 2026-11-18, puesta en marcha de COOFLOPAL): el interruptor del aviso al
/// sistema externo. Con <see cref="AvisoAlSistemaExterno"/> apagado (el defecto) los cargos de servicios se registran y se pagan igual, pero
/// <b>no nace ningún aviso</b>: lo pagado mientras estuvo apagado no se avisa nunca, ni al encenderlo. Encendido, avisa cada cargo que quede
/// pagado desde ese momento. Lo lee un solo sitio, <c>EmisionDeSolicitudDeConector</c>. 2026-12-21 (feature 039): la referencia de la obligación
/// (<see cref="ReferenciaDeLaObligacion"/>), que lee <c>FacturadorDeVehiculo</c> al facturar. (nuevo)
/// </summary>
public static class ParametrosDeTransporte
{
    public const string Modulo = "TRN";

    public const string AvisoAlSistemaExterno = "Transporte.AvisoAlSistemaExterno";

    /// <summary>Las partes de la referencia de las obligaciones de la facturación mensual, en su orden (<see cref="Transport.ReferenciaDeLaObligacion"/>).</summary>
    public const string ReferenciaDeLaObligacion = "Transporte.ReferenciaDeLaObligacion";

    public static IReadOnlyList<DefinicionDeParametro> Definiciones { get; } =
    [
        SiNo(Modulo, AvisoAlSistemaExterno,
            "Avisar al sistema externo del proveedor (por su conector) cuando el servicio de un vehículo queda pagado. Apagado, no se avisa nada y lo pagado mientras tanto no se avisa después.",
            false, I1),
        new DefinicionDeParametro
        {
            Modulo = Modulo,
            Clave = ReferenciaDeLaObligacion,
            Tipo = TipoDeParametro.Text,
            DefectoSeguro = Transport.ReferenciaDeLaObligacion.PorDefecto,
            AdmiteVacio = true,
            Patron = Transport.ReferenciaDeLaObligacion.Patron,
            OpcionesMultiples = Transport.ReferenciaDeLaObligacion.Partes,
            OpcionesConOrden = true,
            MuestrasDeOpciones = Transport.ReferenciaDeLaObligacion.Muestras,
            DisponibleDesde = I1,
            Descripcion = "Con qué se reconoce, en el estado de cuenta y en la caja, cada obligación que nace de la facturación mensual de servicios: qué partes y en qué "
                + "orden (la placa, el lateral o número interno, el período facturado y el número de la factura). Queda escrita en la obligación al facturar: un cambio "
                + "rige para las facturas que se hagan desde su fecha y no toca las anteriores. Sin partes, las obligaciones salen sin referencia.",
        },
    ];
}
