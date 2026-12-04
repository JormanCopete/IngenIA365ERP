namespace IngenIA365ERP.Application.Receipts.Common;

/// <summary>
/// Lleva, dentro de una unidad de trabajo, qué niveles de Recaudo y de Tesorería ya se tomaron, para que los dos cerrojos respeten el orden
/// global de data-model §0.5 (feature 015, T0038; R-12; FR-170; CH16): <b>Recaudo antes que Tesorería</b>, cada módulo en el orden de sus
/// niveles, y la numeración al final. Es de ámbito (una instancia por petición o por unidad del proceso): la comparten
/// <c>CerrojoDeRecaudo</c> y <c>CerrojoDeTesoreria</c>.
///
/// <para>
/// Un nivel igual al último tomado se admite (otra tabla del mismo nivel, o la misma con filas nuevas); uno menor lanza con un mensaje que dice
/// cuál se pidió después de cuál. Pedir una fila de Recaudo después de una de Tesorería lanza: es la dirección Tesorería → Recaudo, que tiene que
/// pasar antes por <c>TomarCerrojosAsync</c> del puerto. La numeración (<see cref="Numeracion"/>) siempre se admite y, una vez tomada, cierra el
/// orden: nada se bloquea después. Un error de orden es un defecto del programa, no del usuario. (nuevo)
/// </para>
/// </summary>
public sealed class OrdenDeCerrojos
{
    /// <summary>La posición de la numeración: la última de todas.</summary>
    public const int Numeracion = 1000;

    private const int BaseDeTesoreria = 100;

    private int _ultimo;
    private string _ultimoNombre = "ninguno";
    private Guid _transaccion;
    private readonly Dictionary<string, bool> _filasUnicas = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<long, bool>> _filas = new(StringComparer.Ordinal);

    /// <summary>
    /// Ata el orden a la transacción en curso: si es otra que la de los cerrojos anotados, empieza de cero. El orden rige dentro de una transacción;
    /// una que ya confirmó o revirtió soltó sus filas. Sin esto, dos comandos seguidos en la misma petición —la caja única cierra la caja del punto
    /// de venta y entra lo recibido antes del arqueo de Recaudo, 2026-11-24— o el reintento de la estrategia tras un interbloqueo lanzaban
    /// «pidió RCD_Setup después de RCD_CashSessions» sin que nada estuviera fuera de orden.
    /// </summary>
    public void EnLaTransaccion(Guid transaccion)
    {
        if (transaccion == _transaccion) return;
        _transaccion = transaccion;
        _ultimo = 0;
        _ultimoNombre = "ninguno";
        _filasUnicas.Clear();
        _filas.Clear();
    }

    /// <summary>La posición global de un nivel de Recaudo.</summary>
    public static int DeRecaudo(NivelDeRecaudo nivel) => (int)nivel;

    /// <summary>La posición global de un nivel de Tesorería: siempre después de todos los de Recaudo.</summary>
    public static int DeTesoreria(Treasury.Common.NivelDeTesoreria nivel) => BaseDeTesoreria + (int)nivel;

    /// <summary>Anota el nivel; lanza si llega fuera de orden.</summary>
    public void Tomar(int posicion, string nombre)
    {
        if (_ultimo == Numeracion && posicion != Numeracion)
            throw new InvalidOperationException($"El cerrojo pidió {nombre} después de la numeración: la numeración va al final (data-model §0.5).");
        if (posicion < _ultimo)
        {
            var direccion = posicion < BaseDeTesoreria && _ultimo >= BaseDeTesoreria && _ultimo != Numeracion
                ? " Una fila de Recaudo después de una de Tesorería: llame antes a TomarCerrojosAsync del puerto (CH16)."
                : string.Empty;
            throw new InvalidOperationException($"El cerrojo pidió {nombre} después de {_ultimoNombre}: va contra el orden fijo de data-model §0.5.{direccion}");
        }
        _ultimo = posicion;
        _ultimoNombre = nombre;
    }

    /// <summary>
    /// Para la configuración de un módulo (una tabla de una sola fila): <c>true</c> si ya se tomó en esta unidad con al menos ese modo. Volver a
    /// pedirla es entonces re-entrante —la transacción ya tiene la fila— y vale aun después de la numeración: así quien toma la configuración de
    /// Tesorería antes de numerar (el reverso del canal, feature 021) puede llamar después a un servicio que la vuelve a pedir. (nuevo)
    /// </summary>
    public bool YaTieneLaFilaUnica(string nombre, bool exclusivo) => _filasUnicas.TryGetValue(nombre, out var era) && (era || !exclusivo);

    /// <summary>Anota la configuración tomada y su modo (ver <see cref="YaTieneLaFilaUnica"/>). (nuevo)</summary>
    public void AnotarFilaUnica(string nombre, bool exclusivo) =>
        _filasUnicas[nombre] = exclusivo || (_filasUnicas.TryGetValue(nombre, out var era) && era);

    /// <summary>
    /// Feature 034 (2026-12-04, error del egreso directo en producción): <c>true</c> si la transacción ya tiene todas esas filas de la tabla con al
    /// menos ese modo —las bloqueó antes o las creó ella—. Volver a pedirlas es re-entrante, como la configuración: no espera a nadie, así que no puede
    /// cruzarse con otra transacción y vale aun después de la numeración. Lo necesita una operación compuesta, que corre varios comandos enteros en una
    /// sola transacción: el egreso directo numera la orden y después arma el lote, que vuelve a pedir la cuenta de origen y la orden. Pedir en
    /// exclusivo una fila que se tomó compartida no es re-entrante. (nuevo)
    /// </summary>
    public bool YaTieneLasFilas(string tabla, IReadOnlyCollection<long> ids, bool exclusivo) =>
        ids.Count > 0 && _filas.TryGetValue(tabla, out var tomadas) && ids.All(id => tomadas.TryGetValue(id, out var era) && (era || !exclusivo));

    /// <summary>
    /// Anota las filas que la transacción ya tiene (ver <see cref="YaTieneLasFilas"/>): las que bloqueó o las que acaba de crear, que son suyas en exclusivo
    /// hasta confirmar. (nuevo)
    /// </summary>
    public void AnotarFilas(string tabla, IEnumerable<long> ids, bool exclusivo)
    {
        if (!_filas.TryGetValue(tabla, out var tomadas)) _filas[tabla] = tomadas = [];
        foreach (var id in ids) tomadas[id] = exclusivo || (tomadas.TryGetValue(id, out var era) && era);
    }

    /// <summary>La última posición tomada (cero si ninguna).</summary>
    public int Ultimo => _ultimo;
}
