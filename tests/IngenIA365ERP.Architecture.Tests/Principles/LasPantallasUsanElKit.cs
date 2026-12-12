using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 036 (etapa 2, T221): una pantalla se arma con los componentes del estándar, no con tablas, campos, listas, áreas de
/// texto ni botones escritos directo. Al medir había 734 tablas a mano, 2.039 <c>&lt;input&gt;</c> y 1.074 <c>&lt;select&gt;</c> en
/// 613 archivos, cada uno con su ancho, su teclado y su manera de avisar un error.
///
/// <para>
/// Qué cuenta, según la tabla de <c>tools/scripts/estandar-de-interfaz.json</c>: <c>&lt;table&gt;</c>, <c>&lt;input&gt;</c>,
/// <c>&lt;select&gt;</c>, <c>&lt;textarea&gt;</c>, <c>&lt;button&gt;</c>, los campos de formulario de Blazor (<c>&lt;InputText&gt;</c>…)
/// y el motor de Syncfusion de un componente del kit que <b>ya existe</b>. Desde el cierre de la etapa 3 existen todos, así que
/// cuenta todo el motor de la tabla (<c>SfGrid</c>, <c>SfDialog</c>, <c>SfTextBox</c>…). La marca «existe» de cada fila sigue en la
/// tabla por si un componente nuevo entra a ella: se exige desde el mismo cambio en que se marca.
/// </para>
///
/// <para>
/// La lista de pendientes (<c>Pendientes/LasPantallasUsanElKit.txt</c>) trae la cuenta de cada archivo y sólo se encoge: ver
/// <see cref="EstandarDeInterfaz.Comprobar"/>. Si esta prueba falla, <c>node tools/scripts/revisar-pantalla.mjs &lt;archivo&gt;</c>
/// dice línea por línea qué va en vez de lo encontrado. Una excepción se resuelve en el kit
/// (<c>Shared/Components/Kit/</c>, que esta regla no mira), nunca en la pantalla.
/// </para>
/// </summary>
public class LasPantallasUsanElKit
{
    private const string Regla = nameof(LasPantallasUsanElKit);

    [Fact]
    public void Ninguna_pantalla_suma_tablas_campos_listas_ni_botones_directos()
    {
        var hallazgos = EstandarDeInterfaz.Pantallas
            .Select(p => (p.Ruta, Hallazgos: EstandarDeInterfaz.DelKit(p)))
            .Where(x => x.Hallazgos.Count > 0)
            .ToDictionary(x => x.Ruta, x => x.Hallazgos, StringComparer.Ordinal);

        var problemas = EstandarDeInterfaz.Comprobar(
            Regla,
            "pantallas que escriben tablas, campos, listas o botones directos en vez de los componentes del estándar.",
            "elemento(s) directo(s)",
            hallazgos.ToDictionary(x => x.Key, x => x.Value.Count, StringComparer.Ordinal),
            ruta => EstandarDeInterfaz.Muestra(hallazgos[ruta]));

        Assert.True(problemas.Count == 0, EstandarDeInterfaz.Mensaje(Regla, problemas));
    }

    /// <summary>Sin esto la regla podría quedar en verde por no mirar nada: una raíz mal escrita o una tabla vacía.</summary>
    [Fact]
    public void La_regla_mira_las_pantallas_y_la_tabla_del_estandar_es_coherente()
    {
        var tabla = EstandarDeInterfaz.LaTabla;
        var raiz = RepoPath.FindRepoRoot();

        Assert.True(EstandarDeInterfaz.Pantallas.Count > 400, $"Sólo se encontraron {EstandarDeInterfaz.Pantallas.Count} pantallas: revise «ambito.raices».");
        Assert.True(tabla.Componentes.Count >= 16, "La tabla del estándar perdió necesidades.");
        Assert.True(tabla.Directos.Count >= 5 && tabla.Medidas.Count >= 4, "La tabla del estándar perdió patrones.");
        Assert.Equal(400, tabla.LimiteDeLineas);

        var necesidades = tabla.Componentes.Select(c => c.Necesidad).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(tabla.Componentes.Count, necesidades.Count);

        var sueltas = tabla.Directos.SelectMany(d => d.Necesidades.Where(n => !necesidades.Contains(n)).Select(n => $"{d.Clave} → «{n}»")).ToList();
        Assert.True(sueltas.Count == 0, "Patrones que nombran una necesidad que no está en la tabla:\n  " + string.Join("\n  ", sueltas));

        // Un componente «existe» sólo si su archivo está: si no, su motor quedaría prohibido sin nada que usar en su lugar.
        var sinArchivo = tabla.Componentes
            .SelectMany(c => c.Archivos.Concat(c.TambienEn).Select(a => (c.Necesidad, Archivo: a)))
            .Where(x => !File.Exists(Path.Combine(raiz, x.Archivo.Replace('/', Path.DirectorySeparatorChar))))
            .Select(x => $"{x.Necesidad}: {x.Archivo}")
            .ToList();
        Assert.True(sinArchivo.Count == 0, "La tabla nombra archivos que no existen:\n  " + string.Join("\n  ", sinArchivo));

        var sinMarcar = tabla.Componentes.Where(c => !c.Existe && c.Archivos.Count > 0).Select(c => c.Necesidad).ToList();
        Assert.True(sinMarcar.Count == 0, "Componentes con archivo y sin «existe»: " + string.Join(", ", sinMarcar));
    }

    [Theory]
    [InlineData("<table class=\"data-grid\">", 1)]
    [InlineData("<input type=\"text\" /><input type=\"checkbox\" />", 2)]
    [InlineData("<select @bind=\"_x\"><option>a</option></select>", 1)]
    [InlineData("<textarea rows=\"3\"></textarea>", 1)]
    [InlineData("<button type=\"button\" class=\"enlace\">Ver</button>", 1)]
    [InlineData("<InputText @bind-Value=\"_m.Nombre\" /> <InputNumber @bind-Value=\"_m.Valor\" />", 2)]
    [InlineData("<SfSpinner Visible=\"true\" />", 1)]
    [InlineData("<SfButton OnClick=\"Guardar\">Guardar</SfButton> <SfToolbar><ToolbarItems></ToolbarItems></SfToolbar>", 2)]
    [InlineData("<SfTextBox @bind-Value=\"_x\" /> <SfTextBox Multiline=\"true\" />", 2)]
    [InlineData("<CampoDeValor @bind-Valor=\"_valor\" Decimales=\"2\" />", 1)]
    [InlineData("<SfDatePicker TValue=\"DateTime?\" @bind-Value=\"_f\" /> <SfDateRangePicker TValue=\"DateTime?\" />", 2)]
    [InlineData("<SfDropDownList TValue=\"int\" TItem=\"Banco\" /> <SfComboBox TValue=\"string\" TItem=\"Municipio\" />", 2)]
    [InlineData("<SfCheckBox @bind-Checked=\"_a\" Label=\"Activo\" /> <SfSwitch @bind-Checked=\"_b\" />", 2)]
    [InlineData("<SfDialog Width=\"720px\" IsModal=\"true\"></SfDialog> <SfTab><TabItems></TabItems></SfTab>", 2)]
    [InlineData("<SfGrid DataSource=\"@_filas\"><GridColumns></GridColumns></SfGrid> <SfTreeGrid TValue=\"Centro\"></SfTreeGrid>", 2)]
    // Lo que no cuenta: los componentes del kit y los propios, y lo comentado. (El motor de un componente que todavía no existe tampoco
    // contaba; desde el cierre de la etapa 3 todos existen.)
    [InlineData("<Boton Texto=\"Guardar\" Variante=\"VarianteDeBoton.Principal\" /> <BarraDeAcciones><Accion Texto=\"Ver\" /></BarraDeAcciones>", 0)]
    [InlineData("<CampoTexto Etiqueta=\"Nombre\" @bind-Valor=\"_x\" /> <CampoNota @bind-Valor=\"_y\" />", 0)]
    [InlineData("<CampoDinero Etiqueta=\"Valor\" @bind-Valor=\"_v\" /> <CampoCantidad Decimales=\"3\" @bind-Valor=\"_c\" />", 0)]
    [InlineData("<CampoFecha Etiqueta=\"Fecha\" @bind-Valor=\"_f\" /> <RangoDeFechas @bind-Desde=\"_d\" @bind-Hasta=\"_h\" />", 0)]
    [InlineData("<CampoLista Opciones=\"@_bancos\" @bind-Valor=\"_b\" /> <SelectorDeCatalogo Buscar=\"@BuscarAsync\" @bind-Valor=\"_m\" />", 0)]
    [InlineData("<CampoCasilla Etiqueta=\"Activo\" @bind-Valor=\"_a\" /> <CampoInterruptor @bind-Valor=\"_b\" />", 0)]
    [InlineData("<Dialogo Titulo=\"Ficha\" Tamano=\"TamanoDeDialogo.L\" @bind-Visible=\"_v\"></Dialogo> <Pestanas><Pestana Titulo=\"Datos\" /></Pestanas>", 0)]
    [InlineData("<TablaDeDetalle Filas=\"@_cuotas\"><ColumnaDeDetalle Titulo=\"Valor\" Valor=\"@(c => c.Valor)\" /></TablaDeDetalle>", 0)]
    [InlineData("<LineasDeDocumento Lineas=\"@_lineas\" Entrada=\"compra-producto\"><ColumnaDeLinea Titulo=\"Cantidad\" Editar=\"@Cantidad\" /></LineasDeDocumento>", 0)]
    [InlineData("<TablaDeDatos Filas=\"@_filas\"><Columna Campo=\"@nameof(Fila.Nombre)\" Titulo=\"Nombre\" /></TablaDeDatos>", 0)]
    [InlineData("<ArbolDeDatos Filas=\"@_centros\" Id=\"Id\" Padre=\"PadreId\"><ColumnaDeArbol Campo=\"Nombre\" Titulo=\"Centro\" /></ArbolDeDatos>", 0)]
    [InlineData("<InputFile OnChange=\"Subir\" /> <TableDeAlgo /> <input-propio /> <buttonGroup />", 0)]
    [InlineData("@* <table> de antes *@ <!-- <input /> --> <p>texto</p>", 0)]
    [InlineData("    // var html = \"<table>\";", 0)]
    public void El_contador_distingue_lo_directo_de_lo_admitido(string fuente, int esperados)
    {
        var pantalla = new EstandarDeInterfaz.Pantalla("src/Presentation/IngenIA365ERP.Shared/Pages/Prueba/Ejemplo.razor", EstandarDeInterfaz.Lineas(fuente));
        Assert.Equal(esperados, EstandarDeInterfaz.DelKit(pantalla).Count);
    }

    [Fact]
    public void El_motor_de_un_componente_que_existe_se_admite_en_su_propio_archivo_y_la_carpeta_del_kit_queda_fuera()
    {
        var lineas = EstandarDeInterfaz.Lineas("<SfSpinner Visible=\"true\" />");
        var propio = new EstandarDeInterfaz.Pantalla("src/Presentation/IngenIA365ERP.Shared/Components/Shared/IndicadorDeCarga.razor", lineas);
        Assert.Empty(EstandarDeInterfaz.DelKit(propio));

        Assert.False(EstandarDeInterfaz.EnElAmbito(EstandarDeInterfaz.LaTabla.Kit + "Campos/CampoTexto.razor"));
        Assert.True(EstandarDeInterfaz.EnElAmbito("src/Presentation/IngenIA365ERP.Shared/Pages/Recaudo/Caja.razor"));
        Assert.False(EstandarDeInterfaz.EnElAmbito("src/Presentation/IngenIA365ERP.Shared/obj/Debug/Algo.razor"));
    }
}
