using IngenIA365ERP.Shared.Components.Kit;

namespace IngenIA365ERP.Shared.Components.Recaudo.SesionesDeCajaConElKit;

/// <summary>
/// Cómo se escriben los pesos de una tabla de la caja (feature 036, T426): enteros si todos lo son, que es lo de siempre, y con centavos en toda la
/// columna si alguno los tiene. Nunca se esconden.
/// </summary>
public static class PesosDeLaCaja
{
    public static FormatoDeColumna De(IEnumerable<decimal?> valores) =>
        valores.Any(v => v is { } x && x != decimal.Truncate(x)) ? FormatoDeColumna.Dinero : FormatoDeColumna.Entero;
}

/// <summary>
/// Las opciones de una lista que se arman al pintar: devuelve la misma lista mientras digan lo mismo, para que el kit no la vuelva a cargar en cada
/// repintado.
/// </summary>
public sealed class OpcionesDeLaCaja
{
    private IReadOnlyList<OpcionDeLista<string>> _opciones = [];

    public IReadOnlyList<OpcionDeLista<string>> De(IEnumerable<OpcionDeLista<string>> opciones)
    {
        var nuevas = opciones.ToList();
        if (!_opciones.SequenceEqual(nuevas)) _opciones = nuevas;
        return _opciones;
    }
}
