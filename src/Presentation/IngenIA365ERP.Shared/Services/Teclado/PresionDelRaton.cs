using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace IngenIA365ERP.Shared.Services.Teclado;

/// <summary>
/// 2026-12-16: entre presionar y soltar un botón, la pantalla no se vuelve a dibujar. Presionarlo le quita el cursor a otro campo y eso mueve cosas: el
/// renglón de la línea activa cambia de sitio, la validación pone o quita un aviso. Si el botón se corre, el navegador no da el clic. Al soltar, la
/// pantalla se pone al día.
/// <para>
/// La pantalla devuelve <c>!Presionado</c> en <c>ShouldRender</c>, pone <see cref="AlPresionar"/> en el <c>onmousedown</c> de las zonas que sólo tienen
/// botones (no en campos ni listas) y <see cref="AlLevantar"/> y <see cref="AlHacerClic"/> en lo que las contiene. Los tres son de este objeto, no de la
/// pantalla: el ratón en un campo no la redibuja.
/// </para>
/// </summary>
public sealed class PresionDelRaton
{
    /// <summary>El clic llega justo después de levantar: se le da paso antes de redibujar.</summary>
    public static readonly TimeSpan TrasLevantar = TimeSpan.FromMilliseconds(50);

    /// <summary>Quien suelta en otra parte no deja la pantalla detenida.</summary>
    public static readonly TimeSpan Tope = TimeSpan.FromSeconds(2);

    private readonly Action _redibujar;
    private readonly TimeSpan _tope;
    private int _vez;

    public PresionDelRaton(Action redibujar, TimeSpan? tope = null)
    {
        _redibujar = redibujar;
        _tope = tope ?? Tope;
        AlPresionar = new(null, (Action<MouseEventArgs>)Presionar);
        AlLevantar = new(null, (Action<MouseEventArgs>)(_ => SoltarTras(TrasLevantar)));
        AlHacerClic = new(null, (Action<MouseEventArgs>)(_ => Soltar()));
    }

    public bool Presionado { get; private set; }
    public EventCallback<MouseEventArgs> AlPresionar { get; }
    public EventCallback<MouseEventArgs> AlLevantar { get; }
    public EventCallback<MouseEventArgs> AlHacerClic { get; }

    private void Presionar(MouseEventArgs e)
    {
        if (e.Button != 0) return;
        Presionado = true;
        _vez++;
        SoltarTras(_tope);
    }

    private void Soltar()
    {
        if (!Presionado) return;
        Presionado = false;
        _redibujar();
    }

    private void SoltarTras(TimeSpan espera)
    {
        if (Presionado) _ = EsperarAsync(_vez);

        async Task EsperarAsync(int vez)
        {
            await Task.Delay(espera);
            if (vez == _vez) Soltar();
        }
    }
}
