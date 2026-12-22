using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Reportes;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>
/// 2026-12-21: lo ya visto en el libro auxiliar se muestra sin volver a pedirlo hasta que se consulta de nuevo, y al subir se reconoce la fila
/// por la que se había entrado. Los filtros aplicados se leen en palabras con el panel plegado.
/// </summary>
public class MemoriaDelLibroTests
{
    private static readonly DateTime Hora = new(2026, 12, 21, 10, 32, 0);

    private static TablaReporteDto Tabla(params string?[] nodos) => new("Libro", "", [new("Código", "Texto", null), new("Nodo", "Texto", "_nodo")],
        [.. nodos.Select(n => new FilaReporteDto([JsonSerializer.SerializeToElement("x"), JsonSerializer.SerializeToElement(n)], null, false))], null, []);

    [Fact]
    public void Lo_visto_se_encuentra_por_su_consulta_y_consultar_lo_olvida()
    {
        var memoria = new MemoriaDelLibro();
        var tabla = Tabla("account:1");
        memoria.Guardar("a", tabla, Hora);

        memoria.Buscar("a")!.Tabla.Should().BeSameAs(tabla);
        memoria.Buscar("a")!.Hora.Should().Be(Hora);
        memoria.Buscar("a&node=account:1").Should().BeNull();
        memoria.Olvidar();
        memoria.Buscar("a").Should().BeNull();
    }

    [Fact]
    public void Lo_menos_usado_sale_primero_y_una_tabla_enorme_se_guarda_sola()
    {
        var memoria = new MemoriaDelLibro();
        for (var i = 0; i < MemoriaDelLibro.MaximoDeTablas; i++) memoria.Guardar($"c{i}", Tabla(), Hora);
        memoria.Buscar("c0").Should().NotBeNull();
        memoria.Guardar("nueva", Tabla(), Hora);
        memoria.Buscar("c1").Should().BeNull("era la que llevaba más tiempo sin verse");
        memoria.Buscar("c0").Should().NotBeNull();

        var fila = new FilaReporteDto([], null, false);
        memoria.Guardar("enorme", Tabla() with { Filas = [.. Enumerable.Repeat(fila, MemoriaDelLibro.MaximoDeFilas + 1)] }, Hora);
        memoria.Buscar("enorme").Should().NotBeNull();
        memoria.Buscar("c0").Should().BeNull();
    }

    [Fact]
    public void Al_subir_se_reconoce_la_fila_por_la_que_se_habia_entrado()
    {
        var camino = CaminoDelLibro.DesdeNodo("entries:11050501", "Cuentas de movimiento");
        var grupos = Tabla("account:12", "account:11", null);

        MemoriaDelLibro.FilaPorDondeSeEntro(grupos, camino).Should().BeSameAs(grupos.Filas[1]);
        var lista = Tabla("entries:11050401", "entries:11050501");
        MemoriaDelLibro.FilaPorDondeSeEntro(lista, camino).Should().BeSameAs(lista.Filas[1]);
        MemoriaDelLibro.FilaPorDondeSeEntro(Tabla("person:11050501|none"), camino).Should().BeNull("bajó, no subió");
        MemoriaDelLibro.FilaPorDondeSeEntro(lista, [new("Clases", null)]).Should().BeNull();
    }

    [Fact]
    public void Los_filtros_aplicados_se_leen_en_palabras()
    {
        var sucursal = Guid.NewGuid();
        var f = new FiltrosDeInformeModelo
        {
            AccountFrom = "1105", AccountTo = "1110", Branch = sucursal, CostCenter = Guid.NewGuid(), CrossDocumentType = "FV", CrossDocumentNumber = "001",
            Origin = "TES", ShowEntries = true, Person = Guid.NewGuid(), PersonTexto = "Ana Prueba · 1",
        };

        FiltrosAplicados.Textos(f, id => id == sucursal ? "Principal" : null, _ => null, m => m == "TES" ? "Tesorería" : null).Should().Equal(
            "Cuentas 1105 a 1110", "Tercero: Ana Prueba · 1", "Documento cruce FV 001", "Sucursal: Principal", "Centro de costo: el elegido",
            "Origen: Tesorería", "Movimientos de cada cuenta");
        FiltrosAplicados.Textos(new() { AccountFrom = "1105" }, _ => null, _ => null, _ => null).Should().Equal("Cuenta 1105");
        FiltrosAplicados.Textos(new(), _ => null, _ => null, _ => null).Should().BeEmpty();
        FiltrosAplicados.FaltaLaCuenta(new() { ShowEntries = true }).Should().BeTrue();
        FiltrosAplicados.FaltaLaCuenta(f).Should().BeFalse();
    }
}
