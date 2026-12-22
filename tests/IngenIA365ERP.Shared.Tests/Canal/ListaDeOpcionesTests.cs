using FluentAssertions;
using IngenIA365ERP.Shared.Services.Canal;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Canal;

/// <summary>
/// Feature 039 (T025): la lista de opciones de una empresa mientras se arregla. Lo que se manda es la lista entera en el orden en que quedó, y
/// sólo hay algo por guardar si de verdad cambió.
/// </summary>
public class ListaDeOpcionesTests
{
    internal static OpcionDeEmpresaDto DelCatalogo(string codigo, string nombre, bool encendida = true, bool rapida = false, bool disponible = true, string? falta = null) =>
        new(codigo, null, TiposDeOpcion.DelCatalogo, nombre, null, nombre, "wallet", "Lo que hace.", null, null, encendida, rapida, disponible, falta,
            encendida && disponible && falta is null);

    internal static OpcionDeEmpresaDto Enlace(Guid id, string nombre) =>
        new(null, id, TiposDeOpcion.Enlace, nombre, nombre, null, "link", null, "https://entidad.example", null, true, false, true, null, true);

    [Fact]
    public void Mover_cambia_el_orden_que_se_manda_y_volver_deja_todo_como_estaba()
    {
        var lista = new ListaDeOpciones([DelCatalogo("products", "Mis productos"), DelCatalogo("pay", "Pagar en línea"), DelCatalogo("payments", "Mis pagos")]);
        var pagos = lista.Opciones[2];
        lista.HayCambios.Should().BeFalse();

        lista.Mover(pagos, -1);
        lista.ParaGuardar().Select(o => o.Code).Should().Equal("products", "payments", "pay");
        lista.HayCambios.Should().BeTrue();
        lista.Puesto(pagos).Should().Be(2);

        lista.Mover(pagos, 1);
        lista.HayCambios.Should().BeFalse("quedó como estaba");
        lista.PuedeMover(pagos, 1).Should().BeFalse("es la última");
        lista.PuedeMover(lista.Opciones[0], -1).Should().BeFalse("es la primera");
        lista.PuedeMover(null, 1).Should().BeFalse();
    }

    [Fact]
    public void Apagar_una_opcion_le_quita_su_puesto_en_la_barra()
    {
        var lista = new ListaDeOpciones([DelCatalogo("pay", "Pagar en línea", rapida: true)]);
        lista.AccesosRapidos.Should().Be(1);

        ListaDeOpciones.Alternar(lista.Opciones[0]);

        lista.AccesosRapidos.Should().Be(0);
        lista.ParaGuardar().Single().Should().Match<OpcionDeEmpresaRequest>(o => !o.IsEnabled && !o.QuickAccess && o.Kind == "System");
    }

    [Fact]
    public void Solo_se_quita_lo_que_agrego_la_empresa()
    {
        var id = Guid.NewGuid();
        var lista = new ListaDeOpciones([DelCatalogo("pay", "Pagar en línea"), Enlace(id, "Nuestra página")]);

        lista.Quitar(lista.Opciones[0]).Should().BeFalse("una opción de la app se apaga");
        lista.Quitar(lista.Opciones[1]).Should().BeTrue();

        lista.ParaGuardar().Should().ContainSingle(o => o.Code == "pay");
    }

    [Fact]
    public void Cada_tipo_manda_solo_lo_suyo()
    {
        var lista = new ListaDeOpciones();
        lista.Agregar(new OpcionEnEdicion { Tipo = TiposDeOpcion.Enlace, NombrePropio = " Convenios ", Direccion = " https://entidad.example/c ", Contenido = "sobra" });
        lista.Agregar(new OpcionEnEdicion { Tipo = TiposDeOpcion.Pagina, NombrePropio = "Horarios", Direccion = "https://sobra.example", Contenido = "# Horarios" });

        lista.ParaGuardar().Should().SatisfyRespectively(
            e => e.Should().Match<OpcionDeEmpresaRequest>(o => o.Kind == "Link" && o.Name == "Convenios" && o.Url == "https://entidad.example/c" && o.Content == null),
            p => p.Should().Match<OpcionDeEmpresaRequest>(o => o.Kind == "Page" && o.Url == null && o.Content == "# Horarios"));
    }

    [Theory]
    [InlineData(false, true, null, "No se muestra: está apagada")]
    [InlineData(true, false, null, "No se muestra: no está en el plan de la empresa")]
    [InlineData(true, true, "Publique al menos un concepto.", "No se muestra. Publique al menos un concepto.")]
    [InlineData(true, true, null, "Se muestra")]
    public void Dice_por_que_el_asociado_no_la_ve(bool encendida, bool disponible, string? falta, string dice) =>
        OpcionEnEdicion.Desde(DelCatalogo("pay", "Pagar", encendida, disponible: disponible, falta: falta)).EnLaApp.Should().Be(dice);

    [Theory]
    [InlineData("https://www.ejemplo.com", true)]
    [InlineData("http://www.ejemplo.com", false)]
    [InlineData("www.ejemplo.com", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https://banco.example@otro.example", false)]
    [InlineData("", false)]
    public void La_direccion_de_un_enlace_va_completa_y_con_https(string direccion, bool sirve)
    {
        var ficha = new FichaDeOpcion { Tipo = TiposDeOpcion.Enlace, Nombre = "Sitio", Icono = "link", Direccion = direccion };
        ficha.Revisar().Should().Be(sirve);
        (ficha.ErrorDeLaDireccion is null).Should().Be(sirve);
    }

    [Fact]
    public void Una_opcion_de_la_app_puede_quedar_sin_nombre_propio_y_una_pagina_no()
    {
        new FichaDeOpcion { Tipo = TiposDeOpcion.DelCatalogo, NombreDelCatalogo = "Mis pagos", Icono = "receipt" }.Revisar().Should().BeTrue();

        var pagina = new FichaDeOpcion { Tipo = TiposDeOpcion.Pagina, Icono = "info" };
        pagina.Revisar().Should().BeFalse();
        pagina.ErrorDelNombre.Should().NotBeNull();
        pagina.ErrorDelContenido.Should().NotBeNull();
    }
}
