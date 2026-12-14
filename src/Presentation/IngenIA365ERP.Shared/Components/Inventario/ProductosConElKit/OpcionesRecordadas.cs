using IngenIA365ERP.Shared.Components.Kit;

namespace IngenIA365ERP.Shared.Components.Inventario.ProductosConElKit;

/// <summary>
/// Feature 036 (T416): las opciones de una <see cref="CampoLista{TItem, TValor}"/> armadas desde una lista de la clase de estado, una
/// sola vez por cada lista que llega. La clase de estado reemplaza la lista entera al leerla de nuevo; mientras sea la misma (y la misma
/// <c>clave</c>, cuando lo que se deja afuera depende de otra cosa, como la unidad base), la lista desplegable recibe las mismas opciones
/// y no se vuelven a armar en cada pintado.
/// </summary>
internal sealed class OpcionesRecordadas<T, TValor>(Func<T, OpcionDeLista<TValor>> crear)
{
    private IEnumerable<T>? _fuente;
    private object? _clave;
    private List<OpcionDeLista<TValor>> _opciones = [];

    /// <param name="fuente">La lista de la clase de estado, tal cual.</param>
    /// <param name="incluir">Cuáles entran (las activas, las que no son la unidad base…); todas si es nulo.</param>
    /// <param name="clave">De qué más depende <paramref name="incluir"/>; si cambia, se arman de nuevo.</param>
    public List<OpcionDeLista<TValor>> De(IEnumerable<T> fuente, Func<T, bool>? incluir = null, object? clave = null)
    {
        if (ReferenceEquals(fuente, _fuente) && Equals(clave, _clave)) return _opciones;
        _fuente = fuente;
        _clave = clave;
        _opciones = [.. (incluir is null ? fuente : fuente.Where(incluir)).Select(crear)];
        return _opciones;
    }
}
