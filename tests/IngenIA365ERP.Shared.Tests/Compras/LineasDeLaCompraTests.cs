using System.Text.RegularExpressions;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Compras;
using IngenIA365ERP.Shared.Components.Compras.ComprasConElKit;
using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Compras;

/// <summary>
/// Feature 036 (2026-12-16): en Compras con el kit una línea se vuelve a dibujar sólo si cambió su huella. Una fila que se queda vieja es
/// peor que una lenta: por cada dato que se ve, se cambia en una línea ya dibujada y lo que queda en pantalla tiene que ser lo mismo que si
/// se dibujara desde cero.
/// </summary>
public sealed class LineasDeLaCompraTests : PruebaDelKit
{
    private static readonly Guid Producto = Guid.NewGuid(), OtroProducto = Guid.NewGuid(), Unidad = Guid.NewGuid(), Caja = Guid.NewGuid();
    private static readonly Guid RecibidaA = Guid.NewGuid(), RecibidaB = Guid.NewGuid();

    private readonly EstadoDeLaFacturaDeProveedor _estado;

    public LineasDeLaCompraTests() : base(s => s.AddSingleton<INotificationService>(new NotificacionesGrabadas()))
    {
        _estado = new EstadoDeLaFacturaDeProveedor(null!, null!, Services.GetRequiredService<INotificationService>(), Services.GetRequiredService<NavigationManager>(), f => f(), () => { });
        _estado.Recepciones.Pendientes.Add(new(RecibidaA, Producto, "P1 · AZÚCAR", Unidad, "UND", "RC-1", 5m, 1000m));
        _estado.Recepciones.Pendientes.Add(new(RecibidaB, Producto, "P1 · AZÚCAR", Unidad, "UND", "RC-2", 8m, 1000m));
        _estado.Lineas.AddRange([Linea(), Linea()]);
    }

    private static LineaDeCompraEnPantalla Linea() => new()
    {
        ProductPublicId = Producto, Producto = "P1 · AZÚCAR", UnitPublicId = Unidad, Unidad = "UND", Cantidad = 5m, Precio = 1000m,
        Unidades = [new(Unidad, "UND", "94"), new(Caja, "CAJA", "BX")],
        DelXml = true, CodigoProveedor = "X-1", DescripcionXml = "AZUCAR KG", UnidadXml = "94", Emparejado = "Referencia",
    };

    private IRenderedComponent<LineasDeLaCompra> Dibujar() => Render<LineasDeLaCompra>(p => p
        .Add(t => t.Lineas, _estado.Lineas)
        .Add(t => t.Catalogo, _estado.Catalogo)
        .Add(t => t.Editable, true)
        .Add(t => t.Prefijo, "factura")
        .Add(t => t.NotaDeServicio, "servicio: no se recibe")
        .Add(t => t.HuellaDelOrigen, l => RecepcionDeLaLinea.Huella(_estado, l))
        .Add(t => t.Origen, l => b =>
        {
            b.OpenComponent<RecepcionDeLaLinea>(0);
            b.AddComponentParameter(1, nameof(RecepcionDeLaLinea.Estado), _estado);
            b.AddComponentParameter(2, nameof(RecepcionDeLaLinea.Linea), l);
            b.CloseComponent();
        }));

    /// <summary>Lo que se ve, sin los identificadores que cada dibujo numera aparte.</summary>
    private static string LoQueSeVe(IRenderedComponent<LineasDeLaCompra> cut) =>
        string.Join("\n", cut.FindAll("tbody tr[data-linea]").Select(f => f.ClassName + "|" + Regex.Replace(f.TextContent, @"\s+", " ") + "|"
            + string.Join(",", f.QuerySelectorAll("input").Select(i => $"{i.GetAttribute("aria-label")}={i.GetAttribute("value")}:{i.HasAttribute("checked")}"))
            + "|" + string.Join(",", f.QuerySelectorAll("select").Select(s => $"{s.GetAttribute("aria-label")}={s.GetAttribute("value")}"))));

    public static TheoryData<string> Datos => [.. Cambios.Keys];

    private static readonly Dictionary<string, Action<List<LineaDeCompraEnPantalla>>> Cambios = new()
    {
        ["la cantidad"] = l => l[0].Cantidad = 7m,
        ["el precio"] = l => l[0].Precio = 1500m,
        ["el descuento"] = l => l[0].Descuento = 100m,
        ["el producto"] = l => (l[0].ProductPublicId, l[0].Producto) = (OtroProducto, "P2 · ARROZ"),
        ["el nombre del producto"] = l => l[0].Producto = "P1 · AZÚCAR MORENA",
        ["sin producto"] = l => l[0].ProductPublicId = null,
        ["la unidad elegida"] = l => (l[0].UnitPublicId, l[0].Unidad) = (Caja, "CAJA"),
        ["las unidades, en la misma lista"] = l => { l[0].Unidades.Clear(); l[0].Unidades.Add(new(Unidad, "KILO", null)); l[0].Unidad = "KILO"; },
        ["una unidad más, en la misma lista"] = l => { var bulto = Guid.NewGuid(); l[0].Unidades.Add(new(bulto, "BULTO", null)); (l[0].UnitPublicId, l[0].Unidad) = (bulto, "BULTO"); },
        ["Recordar"] = l => l[0].Recordar = true,
        ["cómo se reconoció"] = l => l[0].Emparejado = ReglasDeLineasDeCompra.AMano,
        ["sin la unidad del proveedor"] = l => l[0].SinUnidad = true,
        ["es un servicio"] = l => l[0].Kind = LineaDeCompraEnPantalla.ClaseServicio,
        ["ya no es del XML"] = l => l[0].DelXml = false,
        ["el código del proveedor"] = l => l[0].CodigoProveedor = null,
        ["la descripción del XML"] = l => l[0].DescripcionXml = "OTRA",
        ["la unidad del XML"] = l => l[0].UnidadXml = "KGM",
        ["la recepción"] = l => (l[0].ReceiptLinePublicId, l[0].Origen) = (RecibidaA, "RC-1"),
        ["la diferencia con la recepción"] = l => (l[0].ReceiptLinePublicId, l[0].Origen, l[0].Cantidad) = (RecibidaA, "RC-1", 2m),
        ["una línea menos arriba"] = l => l.RemoveAt(0),
        ["otro orden"] = l => { l[1].Cantidad = 9m; l.Reverse(); },
        ["una línea más"] = l => l.Add(Linea()),
    };

    [Theory]
    [MemberData(nameof(Datos))]
    public void Al_cambiar_se_ve_lo_mismo_que_dibujada_desde_cero(string dato)
    {
        var cut = Dibujar();
        var antes = LoQueSeVe(cut);

        Cambios[dato](_estado.Lineas);
        cut.Render();

        var despues = LoQueSeVe(cut);
        despues.Should().NotBe(antes, $"«{dato}» se ve en la línea");
        despues.Should().Be(LoQueSeVe(Dibujar()), $"al cambiar «{dato}» la línea no puede quedarse vieja");
    }

    [Fact]
    public void La_recepcion_que_toma_una_linea_deja_de_ofrecerse_en_la_otra_y_vuelve_al_soltarla()
    {
        var cut = Dibujar();
        OpcionesDe(cut, 1).Should().HaveCount(3, "sin recepción y las dos pendientes");

        (_estado.Lineas[0].ReceiptLinePublicId, _estado.Lineas[0].Origen) = (RecibidaA, "RC-1");
        cut.Render();
        OpcionesDe(cut, 1).Should().HaveCount(2).And.NotContain(o => o.Contains("RC-1"));

        (_estado.Lineas[0].ReceiptLinePublicId, _estado.Lineas[0].Origen) = (null, null);
        cut.Render();
        OpcionesDe(cut, 1).Should().HaveCount(3);
    }

    [Fact]
    public void Las_recepciones_que_llegan_despues_se_ofrecen()
    {
        var cut = Dibujar();
        _estado.Recepciones.Pendientes.Add(new(Guid.NewGuid(), Producto, "P1 · AZÚCAR", Unidad, "UND", "RC-3", 1m, 1000m));
        cut.Render();
        OpcionesDe(cut, 0).Should().Contain(o => o.Contains("RC-3"));
    }

    [Fact]
    public void Al_dejar_de_ser_borrador_ninguna_linea_queda_editable()
    {
        var cut = Dibujar();
        cut.Render(p => p.Add(t => t.Editable, false));
        cut.FindAll("tbody input[data-valor], tbody input[type=checkbox]").Should().BeEmpty();
    }

    private static List<string> OpcionesDe(IRenderedComponent<LineasDeLaCompra> cut, int linea) =>
        [.. cut.FindComponents<RecepcionDeLaLinea>()[linea].FindAll("option").Select(o => o.TextContent)];
}
