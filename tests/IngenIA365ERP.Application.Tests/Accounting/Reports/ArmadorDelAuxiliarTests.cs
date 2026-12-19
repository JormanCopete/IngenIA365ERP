using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Accounting.Reports.AuxiliarPorUsuario;
using IngenIA365ERP.Application.Common.Reports;
using A = IngenIA365ERP.Domain.Accounting.AuxiliarPorUsuario;

namespace IngenIA365ERP.Application.Tests.Accounting.Reports;

/// <summary>
/// Feature 037: el armador del «Auxiliar por usuario y módulo» con las cifras de los ejemplos que aprobó el dueño (datos de ficción):
/// caja principal 11050501 con saldo inicial 1.250.000 y final 3.730.000, y caja 2 11050502 con 300.000 y 490.000.
/// </summary>
public class ArmadorDelAuxiliarTests
{
    private static readonly DateOnly Dia = new(2026, 12, 18);
    private static long _doc;

    private static MovimientoDelAuxiliar M(string cuenta, string modulo, string usuario, decimal d, decimal c, DateOnly? fecha = null, string tipo = "RC") => new()
    {
        Cuenta = cuenta, Fecha = fecha ?? Dia, Documento = ++_doc, ComprobantePublicId = Guid.NewGuid(), Tipo = tipo, Numero = _doc,
        Modulo = modulo, Usuario = usuario, Debito = d, Credito = c, Orden = _doc, DescripcionDelComprobante = $"Comprobante {_doc}",
    };

    private static List<MovimientoDelAuxiliar> Ejemplo() =>
    [
        M("11050501", ModuloContable.Recaudo, "ana.ruiz", 4_830_000m, 0m),
        M("11050501", ModuloContable.Recaudo, "pedro.soto", 0m, 3_900_000m),
        M("11050501", ModuloContable.Inventario, "ana.ruiz", 1_620_000m, 0m),
        M("11050501", ModuloContable.Ajustes, "carlos.mena", 0m, 150_000m, tipo: "NA"),
        M("11050501", ModuloContable.Contabilidad, "laura.gil", 80_000m, 0m, tipo: "CG"),
        M("11050502", ModuloContable.Recaudo, "pedro.soto", 2_140_000m, 1_900_000m),
        M("11050502", ModuloContable.Contabilidad, "laura.gil", 0m, 50_000m, tipo: "CG"),
    ];

    private static CuentaDelAuxiliar Cuenta(string codigo, decimal inicial, IEnumerable<MovimientoDelAuxiliar> todos)
    {
        var propios = todos.Where(m => m.Cuenta == codigo).ToList();
        return new CuentaDelAuxiliar(codigo, codigo == "11050501" ? "Caja principal" : "Caja 2", true, inicial, propios.Sum(m => m.Debito), propios.Sum(m => m.Credito));
    }

    private static List<CuentaDelAuxiliar> Cuentas(List<MovimientoDelAuxiliar> todos) =>
        [Cuenta("11050501", 1_250_000m, todos), Cuenta("11050502", 300_000m, todos)];

    private static OpcionesDelArmador Opciones(string[] grupos, string detalle = A.Resumen, bool filtro = false, bool resumenes = false) =>
        new(grupos, detalle, [], filtro, resumenes, u => u, ModuloContable.Nombre);

    private static object? Valor(AuxiliarArmado a, FilaExportable f, string columna) =>
        f.Valores[a.Columnas.ToList().FindIndex(c => c.Nombre == columna)];

    private static int Indice(AuxiliarArmado a, string columna) => a.Columnas.ToList().FindIndex(c => c.Nombre == columna);

    [Fact]
    public void Por_cuenta_y_modulo_los_saldos_de_cada_caja_cuadran_con_su_movimiento()
    {
        var todos = Ejemplo();
        var a = ArmadorDelAuxiliar.Armar(todos, Cuentas(todos), Opciones([A.PorCuenta, A.PorModulo]));

        var cajas = a.Filas.Where(f => f.Clase == ClaseDeFila.Grupo && f.Nivel == 0).ToList();
        Assert.Equal(2, cajas.Count);
        Assert.Equal(1_250_000m, Valor(a, cajas[0], "Saldo inicial"));
        Assert.Equal(3_730_000m, Valor(a, cajas[0], "Saldo"));
        Assert.Equal(300_000m, Valor(a, cajas[1], "Saldo inicial"));
        Assert.Equal(490_000m, Valor(a, cajas[1], "Saldo"));

        // Los módulos de la caja principal: movimiento sin saldos.
        var modulos = a.Filas.SkipWhile(f => f != cajas[0]).Skip(1).TakeWhile(f => f.Nivel == 1).ToList();
        Assert.Equal(4, modulos.Count);
        Assert.All(modulos, f => Assert.Null(Valor(a, f, "Saldo")));
        var ajustes = modulos.Single(f => (string?)Valor(a, f, "Concepto") == "Ajustes de cartera");
        Assert.Equal(-150_000m, Valor(a, ajustes, "Neto"));
        Assert.Equal(2_480_000m, modulos.Sum(f => (decimal)Valor(a, f, "Neto")!));

        Assert.Equal(1_550_000m, a.Totales.Valores[Indice(a, "Saldo inicial")]);
        Assert.Equal(4_220_000m, a.Totales.Valores[Indice(a, "Saldo")]);
    }

    [Fact]
    public void Por_cuenta_usuario_y_modulo_el_neto_de_cada_usuario_suma_el_de_la_caja()
    {
        var todos = Ejemplo();
        var a = ArmadorDelAuxiliar.Armar(todos, Cuentas(todos), Opciones([A.PorCuenta, A.PorUsuario, A.PorModulo]));

        var deLaPrincipal = a.Filas.Where(f => f.Nivel == 1 && (string?)Valor(a, f, "Padre") == "/0").ToList();
        Assert.Equal(["ana.ruiz", "carlos.mena", "laura.gil", "pedro.soto"], deLaPrincipal.Select(f => (string)Valor(a, f, "Concepto")!));
        Assert.Equal(6_450_000m, Valor(a, deLaPrincipal[0], "Neto"));
        Assert.Equal(2_480_000m, deLaPrincipal.Sum(f => (decimal)Valor(a, f, "Neto")!));
        Assert.All(a.Filas.Where(f => f.Nivel == 2), f => Assert.Equal(ClaseDeFila.Grupo, f.Clase));
    }

    [Fact]
    public void El_detalle_por_comprobante_de_una_caja_lleva_saldo_corrido_hasta_el_final()
    {
        var todos = Ejemplo().Where(m => m.Cuenta == "11050502").ToList();
        var a = ArmadorDelAuxiliar.Armar(todos, [Cuenta("11050502", 300_000m, todos)], Opciones([A.PorCuenta], A.PorComprobante));

        var detalle = a.Filas.Where(f => f.Clase == ClaseDeFila.Detalle).ToList();
        Assert.Equal(2, detalle.Count);
        Assert.Equal(250_000m, Valor(a, detalle[0], "Saldo")); // el mismo día va primero el CG (crédito de 50.000)
        Assert.Equal(490_000m, Valor(a, detalle[1], "Saldo"));
        Assert.All(detalle, f => Assert.True(Guid.TryParse((string)Valor(a, f, "Comprobante")!, out _)));
    }

    [Fact]
    public void Fuera_de_recaudo_y_comercial_no_hay_saldos_y_trae_la_referencia_de_las_cuentas()
    {
        var todos = Ejemplo();
        var fuera = todos.Where(m => m.Modulo is not (ModuloContable.Recaudo or ModuloContable.Inventario)).ToList();
        var cuentas = Cuentas(todos);
        var a = ArmadorDelAuxiliar.Armar(fuera, cuentas, Opciones([A.PorUsuario], A.PorComprobante, filtro: true));

        Assert.DoesNotContain(a.Columnas, c => c.Nombre is "Saldo" or "Saldo inicial");
        Assert.Equal(-120_000m, a.Totales.Valores[Indice(a, "Neto")]);
        var referencia = Assert.Single(a.Bloques);
        var principal = referencia.Filas[0];
        Assert.Equal(1_250_000m, principal.Valores[1]);
        Assert.Equal(-70_000m, principal.Valores[2]);
        Assert.Equal(2_550_000m, principal.Valores[3]);
        Assert.Equal(3_730_000m, principal.Valores[4]);
    }

    [Fact]
    public void Por_cuenta_y_dia_los_saldos_de_los_dias_se_encadenan()
    {
        var todos = new List<MovimientoDelAuxiliar>
        {
            M("11050501", ModuloContable.Recaudo, "ana.ruiz", 500_000m, 0m, Dia),
            M("11050501", ModuloContable.Recaudo, "ana.ruiz", 0m, 200_000m, Dia.AddDays(1)),
        };
        var a = ArmadorDelAuxiliar.Armar(todos, [Cuenta("11050501", 1_000_000m, todos)], Opciones([A.PorCuenta, A.PorDia]));

        var dias = a.Filas.Where(f => f.Nivel == 1).ToList();
        Assert.Equal(1_000_000m, Valor(a, dias[0], "Saldo inicial"));
        Assert.Equal(1_500_000m, Valor(a, dias[0], "Saldo"));
        Assert.Equal(1_500_000m, Valor(a, dias[1], "Saldo inicial"));
        Assert.Equal(1_300_000m, Valor(a, dias[1], "Saldo"));
    }

    [Fact]
    public void Los_resumenes_por_modulo_y_usuario_suman_el_total()
    {
        var todos = Ejemplo();
        var a = ArmadorDelAuxiliar.Armar(todos, Cuentas(todos), Opciones([A.PorCuenta], resumenes: true));

        Assert.Equal(["Resumen por módulo", "Resumen por usuario"], a.Bloques.Select(b => b.Titulo));
        foreach (var b in a.Bloques) Assert.Equal(2_670_000m, b.Totales!.Valores[4]);
    }

    [Fact]
    public void En_pantalla_el_detalle_se_corta_en_el_tope_y_lo_avisa()
    {
        var todos = Ejemplo();
        var a = ArmadorDelAuxiliar.Armar(todos, Cuentas(todos), Opciones([A.PorCuenta], A.PorLinea) with { TopeDeFilas = 3 });

        Assert.True(a.Recortado);
        Assert.Equal(3, a.Filas.Count(f => f.Clase == ClaseDeFila.Detalle));
        Assert.Equal(2_670_000m, a.Totales.Valores[Indice(a, "Neto")]);
    }

    [Theory]
    [InlineData("[{\"nombre\":\"Fuera de caja\",\"consulta\":\"modules=REC,INV&modulesMode=exclude&groupBy=user\"}]", true)]
    [InlineData("[{\"nombre\":\"Con fecha\",\"consulta\":\"from=2026-12-01\"}]", false)]
    [InlineData("[{\"nombre\":\"<b>x</b>\",\"consulta\":\"groupBy=user\"}]", false)]
    public void Las_consultas_de_las_vistas_solo_admiten_sus_claves(string json, bool valida)
    {
        var vistas = System.Text.Json.JsonSerializer.Deserialize<List<Vista>>(json, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal(valida, vistas.All(v => A.EsNombreDeVista(v.Nombre) && A.EsConsultaDeVista(v.Consulta)));
    }

    private sealed record Vista(string Nombre, string Consulta);
}
