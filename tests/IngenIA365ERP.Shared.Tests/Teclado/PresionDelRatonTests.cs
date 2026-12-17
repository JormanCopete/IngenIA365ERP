using FluentAssertions;
using IngenIA365ERP.Shared.Services.Teclado;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Teclado;

/// <summary>2026-12-16: entre presionar y soltar un botón, la pantalla no se vuelve a dibujar; y nunca se queda detenida.</summary>
public class PresionDelRatonTests
{
    private static readonly MouseEventArgs Izquierdo = new() { Button = 0 };

    [Fact]
    public async Task El_clic_suelta_y_redibuja_una_sola_vez()
    {
        var veces = 0;
        var raton = new PresionDelRaton(() => veces++);

        await raton.AlPresionar.InvokeAsync(Izquierdo);
        raton.Presionado.Should().BeTrue();
        await raton.AlLevantar.InvokeAsync(Izquierdo);
        raton.Presionado.Should().BeTrue("el clic llega después de levantar: todavía no se redibuja");
        await raton.AlHacerClic.InvokeAsync(Izquierdo);

        raton.Presionado.Should().BeFalse();
        veces.Should().Be(1);
        await Task.Delay(PresionDelRaton.TrasLevantar * 4);
        veces.Should().Be(1, "lo que quedó esperando de esa vez ya no tiene nada que soltar");
    }

    [Fact]
    public async Task Sin_clic_suelta_al_levantar()
    {
        var suelto = new TaskCompletionSource();
        var raton = new PresionDelRaton(suelto.SetResult, TimeSpan.FromMinutes(5));

        await raton.AlPresionar.InvokeAsync(Izquierdo);
        await raton.AlLevantar.InvokeAsync(Izquierdo);

        await suelto.Task.WaitAsync(TimeSpan.FromSeconds(10));
        raton.Presionado.Should().BeFalse();
    }

    [Fact]
    public async Task Si_se_suelta_en_otra_parte_la_pantalla_no_se_queda_detenida()
    {
        var suelto = new TaskCompletionSource();
        var raton = new PresionDelRaton(suelto.SetResult, TimeSpan.FromMilliseconds(30));

        await raton.AlPresionar.InvokeAsync(Izquierdo);

        await suelto.Task.WaitAsync(TimeSpan.FromSeconds(10));
        raton.Presionado.Should().BeFalse();
    }

    [Fact]
    public async Task Lo_que_esperaba_de_una_vez_no_suelta_la_siguiente()
    {
        var raton = new PresionDelRaton(() => { }, TimeSpan.FromMinutes(5));

        await raton.AlPresionar.InvokeAsync(Izquierdo);
        await raton.AlLevantar.InvokeAsync(Izquierdo);
        await raton.AlHacerClic.InvokeAsync(Izquierdo);
        await raton.AlPresionar.InvokeAsync(Izquierdo);

        await Task.Delay(PresionDelRaton.TrasLevantar * 4);
        raton.Presionado.Should().BeTrue("el doble clic vuelve a presionar antes de que pase la espera del primero");
    }

    [Fact]
    public async Task El_boton_derecho_y_el_clic_en_un_campo_no_redibujan()
    {
        var veces = 0;
        var raton = new PresionDelRaton(() => veces++);

        await raton.AlPresionar.InvokeAsync(new MouseEventArgs { Button = 2 });
        raton.Presionado.Should().BeFalse();
        await raton.AlLevantar.InvokeAsync(Izquierdo);
        await raton.AlHacerClic.InvokeAsync(Izquierdo);

        veces.Should().Be(0);
    }
}
