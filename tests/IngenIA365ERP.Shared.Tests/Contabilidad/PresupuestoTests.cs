using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Tests.Cartera;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>Feature 042: armar el presupuesto sin perder lo digitado, tampoco cuando otra persona guarda a la vez.</summary>
public class PresupuestoTests : PruebaDelKit
{
    private static readonly Guid Papeleria = Guid.NewGuid(), Aseo = Guid.NewGuid(), Nueva = Guid.NewGuid();
    private readonly ServidorDeCartera _servidor;
    private readonly NotificacionesGrabadas _avisos = new();
    private readonly EstadoDelPresupuesto _estado;

    /// <summary>Lo que el servidor «tiene»: cuenta → enero. Y lo que recibió en el último guardado.</summary>
    private Dictionary<Guid, decimal> _guardado = new() { [Papeleria] = 100m, [Aseo] = 50m };
    private string _revision = "1.0", _status = "Draft";
    private JsonElement? _recibido;

    public PresupuestoTests() : this(new ServidorDeCartera()) { }

    private PresupuestoTests(ServidorDeCartera servidor)
    {
        _servidor = servidor;
        var (http, auth) = servidor.Sesion();
        servidor.Responder = Responder;
        _estado = new EstadoDelPresupuesto(new ContabilidadClient(http, auth), _avisos, http) { Anio = 2027 };
        _estado.CargarAsync(null).GetAwaiter().GetResult();
    }

    private HttpResponseMessage Responder(HttpRequestMessage p)
    {
        if (p.Method != HttpMethod.Patch) return ServidorDeCartera.Json(HttpStatusCode.OK, Presupuesto());
        var cuerpo = JsonDocument.Parse(p.Content!.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement.Clone();
        _recibido = cuerpo;
        if (cuerpo.GetProperty("revision").GetString() != _revision)
            return ServidorDeCartera.Json(HttpStatusCode.Conflict, new { code = "Concurrency.BudgetChanged", message = "Otra persona guardó." });
        foreach (var c in cuerpo.GetProperty("changes").EnumerateArray())
        {
            var enero = c.GetProperty("amounts")[0].GetDecimal();
            var cuenta = c.GetProperty("accountPublicId").GetGuid();
            if (enero == 0m) _guardado.Remove(cuenta); else _guardado[cuenta] = enero;
        }
        _revision = "1." + (int.Parse(_revision[2..]) + 1);
        return ServidorDeCartera.Json(HttpStatusCode.OK, Presupuesto());
    }

    private object Presupuesto() => new
    {
        year = 2027, version = 1, status = _status, versions = Array.Empty<object>(), revision = _revision,
        groups = new[] { new { code = "5", name = "Gastos", level = 1, parentCode = (string?)null }, new { code = "51", name = "Personal", level = 2, parentCode = (string?)"5" } },
        lines = _guardado.Select(g => new
        {
            accountPublicId = g.Key, accountCode = g.Key == Papeleria ? "5101" : g.Key == Aseo ? "5102" : "5103", accountName = "Cuenta", parentCode = "51",
            amounts = new[] { g.Value }.Concat(new decimal[11]).ToArray(), total = g.Value, origin = "File",
        }).ToArray(),
    };

    /// <summary>Otra persona guarda mientras tanto.</summary>
    private void OtraPersonaGuarda(Guid cuenta, decimal enero)
    {
        if (enero == 0m) _guardado.Remove(cuenta); else _guardado[cuenta] = enero;
        _revision = "1." + (int.Parse(_revision[2..]) + 1);
    }

    private LineaDelPresupuesto Fila(Guid cuenta) => _estado.Lineas.Single(l => l.AccountPublicId == cuenta);

    [Fact]
    public async Task Guardar_manda_solo_lo_cambiado_y_lo_quitado_en_ceros()
    {
        _estado.CambiarMes(Fila(Papeleria), 0, 120m);
        _estado.Quitar(Fila(Aseo));
        _estado.Cambios.Should().Be(2);

        (await _estado.GuardarAsync(null)).Should().BeTrue();

        _recibido!.Value.GetProperty("changes").EnumerateArray().Select(c => (c.GetProperty("accountPublicId").GetGuid(), c.GetProperty("amounts")[0].GetDecimal()))
            .Should().BeEquivalentTo([(Papeleria, 120m), (Aseo, 0m)]);
        _estado.Sucio.Should().BeFalse();
        _estado.Lineas.Should().ContainSingle().Which.OrigenTexto.Should().Be("Archivo");
    }

    [Fact]
    public async Task Si_otra_persona_cambio_otra_fila_se_juntan_los_dos_trabajos()
    {
        _estado.CambiarMes(Fila(Papeleria), 0, 120m);
        OtraPersonaGuarda(Aseo, 70m);

        (await _estado.GuardarAsync(null)).Should().BeFalse();
        _estado.Choques.Should().Be(0);
        Fila(Papeleria).Total.Should().Be(120m, "lo digitado sigue en la grilla");
        Fila(Aseo).Total.Should().Be(70m, "y ya se ve lo de la otra persona");

        (await _estado.GuardarAsync(null)).Should().BeTrue();
        _guardado.Should().BeEquivalentTo(new Dictionary<Guid, decimal> { [Papeleria] = 120m, [Aseo] = 70m });
    }

    [Fact]
    public async Task Si_cambio_la_misma_fila_queda_marcada_con_lo_que_puso_la_otra_persona()
    {
        _estado.CambiarMes(Fila(Papeleria), 0, 120m);
        OtraPersonaGuarda(Papeleria, 300m);

        await _estado.GuardarAsync(null);

        var fila = Fila(Papeleria);
        (fila.Choca, fila.Total, fila.Leidos.Sum()).Should().Be((true, 120m, 300m));
        _guardado[Papeleria].Should().Be(300m, "no se pisó nada sin que alguien lo decida");
        _estado.Choques.Should().Be(1);
    }

    [Fact]
    public async Task Quitar_una_fila_que_otra_persona_cambio_no_la_borra_sin_avisar()
    {
        _estado.Quitar(Fila(Aseo));
        _estado.CambiarMes(Fila(Papeleria), 0, 1m);
        OtraPersonaGuarda(Aseo, 70m);

        await _estado.GuardarAsync(null);

        (Fila(Aseo).Choca, Fila(Aseo).Total).Should().Be((true, 70m));
    }

    [Fact]
    public async Task Deshacer_revierte_un_cambio_en_bloque_en_un_paso_y_devuelve_lo_quitado_y_lo_agregado()
    {
        _estado.Hacer(_estado.Filtradas, l => l.Repartir(0, 11, 1200m)).Should().Be(2);
        _estado.Quitar(Fila(Aseo));
        await _estado.AgregarAsync(new CuentaBuscadaDto(Nueva, "5103", "Otra", "Debit", false, false, false, false, false), null, null);
        _estado.Lineas.Should().HaveCount(2);

        _estado.Deshacer();
        _estado.Lineas.Should().ContainSingle("se fue la agregada");
        _estado.Deshacer();
        _estado.Lineas.Should().HaveCount(2, "volvió la quitada");
        _estado.Deshacer();
        _estado.Sucio.Should().BeFalse();
        _estado.Total.Should().Be(150m);
        _estado.PuedeDeshacer.Should().BeFalse();
    }

    [Fact]
    public async Task Quitar_y_volver_a_agregar_la_misma_cuenta_no_la_da_por_nueva()
    {
        var fila = Fila(Aseo);
        _estado.Quitar(fila);
        var vuelta = await _estado.AgregarAsync(new CuentaBuscadaDto(Aseo, "5102", "Aseo", "Debit", false, false, false, false, false), null, null);
        vuelta.Should().BeSameAs(fila);
        _estado.Sucio.Should().BeFalse("quedó como estaba guardada");
    }

    [Theory]
    [InlineData(0, 11)]
    [InlineData(3, 5)]
    public void Repartir_suma_exacto_conserva_la_proporcion_y_no_toca_los_demas_meses(int desde, int hasta)
    {
        for (var semilla = 1; semilla <= 100; semilla++)
        {
            var azar = new Random(semilla);
            var fila = Fila(Papeleria);
            for (var m = 0; m < 12; m++) fila.Amounts[m] = azar.Next(0, 3) == 0 ? 0m : azar.Next(1, 1_000_000);
            decimal[] antes = [.. fila.Amounts];
            var total = (decimal)azar.Next(0, 90_000_000);
            fila.Repartir(desde, hasta, total);
            fila.Amounts[desde..(hasta + 1)].Sum().Should().Be(total);
            fila.Amounts.Should().OnlyContain(v => v >= 0m);
            for (var m = 0; m < 12; m++) if (m < desde || m > hasta) fila.Amounts[m].Should().Be(antes[m]);
        }
    }

    [Fact]
    public void Los_porcentajes_reparten_el_total_exacto()
    {
        var fila = Fila(Papeleria);
        fila.PorPorcentajes(1000m, [33.33m, 33.33m, 33.34m, .. new decimal[9]]);
        fila.Total.Should().Be(1000m);
        fila.Amounts[3..].Should().OnlyContain(v => v == 0m, "un mes en 0 % sigue en cero");
    }

    [Fact]
    public void Los_niveles_suman_hacia_arriba_tambien_lo_que_falta_guardar()
    {
        _estado.CambiarMes(Fila(Papeleria), 4, 30m);
        var nodos = NodoDelPresupuesto.Armar(_estado.Presupuesto!.Groups, _estado.Lineas);
        nodos.Select(n => n.Nombre).Should().Equal("5 Gastos", "51 Personal", "5101 Cuenta", "5102 Cuenta");
        nodos.Where(n => n.Padre is null).Should().ContainSingle().Which.Total.Should().Be(180m);
        nodos.Single(n => n.Id == "51").T2.Should().Be(30m);
    }

    [Theory]
    [InlineData("5101\t1200\r\n5102\t50\r\n", "cuenta\ttotal\n5101\t1200\n5102\t50")]
    [InlineData("5101\t1\t2\t3", "cuenta\tenero\tfebrero\tmarzo\n5101\t1\t2\t3")]
    [InlineData("Cuenta\tsucursal\ttotal\n5101\tNorte\t9", "Cuenta\tsucursal\ttotal\n5101\tNorte\t9")]
    public void Lo_pegado_de_Excel_lleva_los_titulos_que_le_falten(string pegado, string esperado) =>
        Encoding.UTF8.GetString(PegadoDesdeExcel.ComoArchivo(pegado)!).Should().Be(esperado);

    [Fact]
    public void Sin_nada_pegado_no_hay_archivo() => PegadoDesdeExcel.ComoArchivo(" \r\n ").Should().BeNull();
}
