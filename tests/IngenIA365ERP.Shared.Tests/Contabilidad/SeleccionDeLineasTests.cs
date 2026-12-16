using FluentAssertions;
using IngenIA365ERP.Shared.Components.Contabilidad;
using IngenIA365ERP.Shared.Models.Contabilidad;
using IngenIA365ERP.Shared.Services.Contabilidad;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>
/// La línea activa del comprobante y la fila de saldos que va bajo ella (feature 036, 2026-12-16): con el mouse presionado la fila no cambia de sitio,
/// para que el navegador dé el clic sobre el botón de esa línea; y seleccionar con Shift y Ctrl sigue igual.
/// </summary>
public sealed class SeleccionDeLineasTests
{
    private readonly Pantalla _pantalla = new();
    private readonly SeleccionDeLineas _seleccion;

    public SeleccionDeLineasTests()
    {
        _seleccion = new SeleccionDeLineas(_pantalla, new FocoDeLasLineas(_pantalla, null!));
        _seleccion.Marcar(0);
    }

    private IEnumerable<int> ConSaldos => Enumerable.Range(0, _pantalla.Lineas.Count).Where(_seleccion.MuestraSaldos);

    private void Presionar(int i, bool shift = false, bool ctrl = false)
    {
        _seleccion.AlPresionar(new MouseEventArgs { ShiftKey = shift, CtrlKey = ctrl }, i);
        _seleccion.AlEnfocar(i);
    }

    [Fact]
    public void La_fila_de_saldos_espera_a_que_se_suelte_el_mouse()
    {
        Presionar(2);
        _seleccion.Indice.Should().Be(2, "los botones y las teclas ya actúan sobre la línea presionada");
        ConSaldos.Should().Equal(0);
        _seleccion.AlSoltar();
        ConSaldos.Should().Equal(2);
    }

    [Fact]
    public void Si_el_mouse_se_suelta_fuera_la_fila_de_saldos_sigue_al_teclado()
    {
        Presionar(2);
        _seleccion.AlEnfocar(1);
        ConSaldos.Should().Equal(1);
        Presionar(3);
        _seleccion.AlTeclear(new KeyboardEventArgs { Key = "Tab" }, "Detail");
        ConSaldos.Should().Equal(3);
    }

    [Fact]
    public void Lo_que_hace_el_boton_lleva_la_fila_de_saldos_a_su_linea()
    {
        Presionar(1);
        _pantalla.Lineas.Insert(2, new LineaDeComprobanteModelo());
        _seleccion.Marcar(2);
        ConSaldos.Should().Equal(2);
    }

    [Fact]
    public void Shift_y_Ctrl_seleccionan_como_antes()
    {
        Presionar(0);
        Presionar(2, shift: true);
        _seleccion.Claves.Should().Equal(_pantalla.Lineas.Take(3).Select(l => l.Clave));
        Presionar(1, ctrl: true);
        _seleccion.Claves.Should().Equal(_pantalla.Lineas[0].Clave, _pantalla.Lineas[2].Clave);
        Presionar(3);
        _seleccion.Claves.Should().Equal(_pantalla.Lineas[3].Clave);
    }

    private sealed class Pantalla : IPantallaDeLineas
    {
        public List<LineaDeComprobanteModelo> Lineas { get; } = [new(), new(), new(), new()];
        public IReadOnlyList<ErrorDeLineaDto> Errores => [];
        public IReadOnlyList<ItemDeCatalogo> Sucursales => [];
        public IReadOnlyList<ItemDeCatalogo> Centros => [];
        public IReadOnlyList<TipoCruceDto> TiposDeCruce => [];
        public bool SoloLectura => false;
        public bool BuscaEnVentana => false;
        public Guid? SucursalPropuesta => null;
        public Task AvisarCambioAsync() => Task.CompletedTask;
        public void Redibujar() { }
    }
}
