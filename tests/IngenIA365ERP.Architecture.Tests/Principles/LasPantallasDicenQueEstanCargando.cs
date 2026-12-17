using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Toda pantalla que espera datos lo dice: la grilla o el formulario que está cargando o
/// guardando va dentro de <c>&lt;IndicadorDeCarga&gt;</c> (docs/manual/indicador-de-carga.md).
/// Hasta el 2026-09-13 una grilla vacía y una grilla cargando se veían igual y «Guardar»
/// admitía el doble clic; se corrigió en Core y Nómina y esta prueba impide que una pantalla
/// nueva o modificada de esos módulos vuelva atrás. Cuando otro módulo se migre, se agrega
/// su carpeta a <see cref="ModulosMigrados"/> y la prueba lo cubre desde ese momento.
///
/// <para>
/// Es una prueba sobre el fuente porque el repositorio no tiene pruebas de navegador: un
/// spinner que falta no rompe ninguna prueba de unidad, sólo la experiencia de la persona
/// que mira una tabla en blanco sin saber si es que no hay datos o es que todavía no
/// llegaron.
/// </para>
/// </summary>
public class LasPantallasDicenQueEstanCargando
{
    /// <summary>Carpetas bajo <c>Shared/Pages</c> ya migradas al patrón. Se amplía módulo a módulo.</summary>
    /// Feature 012 (T118, decisiones-transversales §2.11): «Inventario» entra con sus primeras pantallas (informes y tipos
    /// de documento); «Ventas» entra con Canales (US1, T239); «Compras» y «Pos» los agrega la historia que crea la primera
    /// pantalla de cada carpeta.
    /// US9 (T358): «Compras» entra con sus pantallas de I1 (recepciones, compra directa, facturas, notas y devoluciones).
    /// Feature 013, fase 2 (T0038, T0095): «Administracion» y «Compliance» entran con las seis pantallas de la plataforma de Cartera
    /// (valores nacionales, perfil regulatorio, canales externos, participantes, listas restrictivas, solicitudes del titular).
    /// Feature 013, fase 3 (T0188): «AhorrosYAportes» entró con las 18 pantallas conservadas de la cartera heredada; la feature 014
    /// las retiró (T008, R28) y sus pantallas nuevas viven en «Cartera/Captaciones», dentro de «Cartera».
    /// Feature 013, fase 4 (T0324): «Cartera» entra con las pantallas de gobierno, configuración y mensajes al deudor.
    /// Feature 014 (T058): «Cartera/Captaciones», donde nacen las pantallas de captaciones y aportes, entra por su nombre aunque «Cartera» ya la
    /// recorra: si la carpeta se mueve, la prueba lo dice.
    private static readonly string[] ModulosMigrados =
        ["Maestros", "Nomina", "Asociados", "Contabilidad", "Inventario", "Ventas", "Compras", "Pos", "Administracion", "Compliance",
            "Cartera", "Cartera/Captaciones",
            // Feature 015 (T0022; R-35; FR-018): «Tesoreria» entra con la Tesorería nueva —sus cuatro pantallas heredadas se retiraron en la fase 46 y ya no
            // hay exención— y «Recaudo» con su primera pantalla (fases 3 y 4, T0063 y T0077: la configuración).
            "Tesoreria", "Recaudo",
            // Feature 017 (T088): las pantallas de seguridad, donde viven las nuevas de identidad (y, desde la 020, las del maestro: módulos y
            // conectores).
            "Security",
            // Feature 020 (T175): «Transporte» entra con sus pantallas (vehículos, documentos, conductores, servicios, facturación, envíos).
            "Transporte",
            // Feature 021 (T054): la administración del canal digital de los asociados.
            "Canal"];

    /// <summary>
    /// Feature 017 (T088): las pantallas de identidad cargan o guardan sin <c>SfGrid</c>, así que la regla general
    /// no las mira; se nombran aquí. El formulario de documento lleva su indicador en el componente.
    /// </summary>
    private static readonly string[] PantallasDeIdentidad =
    [
        "Security/Users/Edit.razor",
        "Security/MiCuenta.razor",
        "Security/TenantIdentityPolicyPage.razor",
        "Administracion/Identidades/Index.razor",
        "Administracion/Identidades/Detalle.razor",
        "Administracion/Identidades/Casos.razor",
    ];

    [Fact]
    public void Las_pantallas_de_identidad_dicen_que_estan_cargando()
    {
        var pages = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared", "Pages");
        foreach (var relativa in PantallasDeIdentidad)
        {
            var archivo = Path.Combine(pages, relativa.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(archivo), $"No existe {relativa}.");
            var texto = File.ReadAllText(archivo);
            Assert.Contains("<IndicadorDeCarga", texto, StringComparison.Ordinal);
            Assert.Contains("EstadoDeCarga", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("<style", texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SOLIDO", texto, StringComparison.OrdinalIgnoreCase);
        }

        var formulario = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared",
            "Components", "Identidad", "FormularioDeDocumento.razor");
        Assert.Contains("<IndicadorDeCarga", File.ReadAllText(formulario), StringComparison.Ordinal);
    }

    /// <summary>Feature 013 (T0038): las pantallas de la fase 2 llevan su indicador aunque no usen <c>SfGrid</c>.</summary>
    private static readonly string[] PantallasDeLaPlataformaDeCartera =
    [
        "Administracion/ValoresNacionales.razor",
        "Administracion/PerfilRegulatorio.razor",
        "Administracion/CanalesExternos.razor",
        "Administracion/ParticipantesDeIntegracion.razor",
        "Compliance/ListasRestrictivas.razor",
        "Compliance/SolicitudesDelTitular.razor",
        // Feature 013, US2 (T0414): las pantallas de la originación que cargan datos (el simulador lleva su indicador en el componente).
        "Cartera/Solicitudes.razor",
        "Cartera/SolicitudNueva.razor",
        "Cartera/SolicitudDetalle.razor",
        "Cartera/Aprobaciones.razor",
        "Cartera/Cupos.razor",
        "Cartera/Vinculados.razor",
        // US7 (T0611): la integración contable de Cartera, también las que no usan SfGrid.
        "Cartera/ConciliacionContable.razor",
        "Cartera/BandejaDeMensajes.razor",
        "Contabilidad/Cartera/Matriz.razor",
        "Contabilidad/Cartera/TiposDeComprobanteDeCartera.razor",
        "Contabilidad/Cartera/Completitud.razor",
        "Contabilidad/Cartera/Lotes.razor",
        "Contabilidad/Cartera/Lote.razor",
        "Contabilidad/IndicadoresRegulatorios.razor",
        "Contabilidad/Periodos.razor",
        // US8 (bloque 13C, T0728): la carga de migración y la activación.
        "Cartera/Migracion.razor",
        "Cartera/Activacion.razor",
        // US15 (T0799): el centro de informes de Cartera (no usa SfGrid: pinta TablaDeReporte).
        "Cartera/Informes.razor",
        // K5, US16 (T1009): el formato del SICSES y los archivos para las centrales de riesgo.
        "Cartera/Sicses.razor",
        "Cartera/Centrales.razor",
        // Feature 014, US1 (T070): las líneas de captación y de aportes dentro del catálogo común (/cartera/lineas).
        "Cartera/Captaciones/LineasDeCaptacion.razor",
    ];

    [Fact]
    public void Las_pantallas_de_la_plataforma_de_Cartera_dicen_que_estan_cargando()
    {
        var pages = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared", "Pages");
        foreach (var relativa in PantallasDeLaPlataformaDeCartera)
        {
            var archivo = Path.Combine(pages, relativa.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(archivo), $"No existe {relativa}.");
            var texto = File.ReadAllText(archivo);
            Assert.Contains("<IndicadorDeCarga", texto, StringComparison.Ordinal);
            Assert.Contains("EstadoDeCarga", texto + SuClaseDeEstado(texto, relativa), StringComparison.Ordinal);
            Assert.Contains("<PermissionGate", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("<style", texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotMatch(@"#[0-9a-fA-F]{3,6}\b|rgb\(", texto);
            Assert.DoesNotContain("SOLIDO", texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>036 (etapa 4): en una pantalla partida la lógica, y con ella sus <c>EstadoDeCarga</c>, vive en la clase de su campo <c>_estado</c>.</summary>
    private static string SuClaseDeEstado(string pantalla, string relativa)
    {
        var clase = System.Text.RegularExpressions.Regex.Match(pantalla, @"private (Estado\w+) _estado\b");
        if (!clase.Success) return "";
        var componentes = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared", "Components");
        var archivo = Directory.EnumerateFiles(componentes, clase.Groups[1].Value + ".cs", SearchOption.AllDirectories).SingleOrDefault();
        Assert.True(archivo is not null, $"No se encontró {clase.Groups[1].Value}.cs, la clase de estado de {relativa}.");
        return File.ReadAllText(archivo!);
    }

    private static IEnumerable<string> PantallasMigradas()
    {
        var pages = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared", "Pages");
        foreach (var modulo in ModulosMigrados)
        {
            var carpeta = Path.Combine(pages, modulo);
            Assert.True(Directory.Exists(carpeta), $"No existe {carpeta}: si el módulo se movió, actualizá ModulosMigrados.");
            foreach (var f in Directory.EnumerateFiles(carpeta, "*.razor", SearchOption.AllDirectories))
                yield return f;
        }
    }

    [Fact]
    public void Toda_pantalla_con_grilla_o_dialogo_de_edicion_lleva_IndicadorDeCarga()
    {
        var sinIndicador = new List<string>();
        var revisadas = 0;
        foreach (var archivo in PantallasMigradas())
        {
            var texto = File.ReadAllText(archivo);
            var esperaDatos = texto.Contains("<SfGrid", StringComparison.Ordinal)
                           || texto.Contains("<DialogTemplates>", StringComparison.Ordinal);
            if (!esperaDatos) continue;
            revisadas++;
            if (!texto.Contains("<IndicadorDeCarga", StringComparison.Ordinal))
                sinIndicador.Add(Path.GetRelativePath(RepoPath.FindRepoRoot(), archivo));
        }

        Assert.True(revisadas > 0, "No se encontró ninguna pantalla con grilla o diálogo en los módulos migrados: revisar ModulosMigrados.");
        Assert.True(sinIndicador.Count == 0,
            "Pantallas con grilla o diálogo de edición sin <IndicadorDeCarga> (ver docs/manual/indicador-de-carga.md):\n  " +
            string.Join("\n  ", sinIndicador));
    }

    [Fact]
    public void Las_ventanas_que_cargan_al_abrir_se_redibujan_al_terminar()
    {
        // Feature 034 (2026-12-04, producción): una ventana que la página abre por @ref (`_programar!.AbrirAsync(...)`) y que carga datos al abrir
        // tiene que llamar a StateHasChanged después de la carga. La página no la vuelve a dibujar —sus parámetros no cambian: un EventCallback al mismo
        // método es «igual» para Blazor—, así que «Programar pago», «Pagar seleccionadas», el Recorrido y el Reverso se quedaban con el indicador
        // encendido y el botón deshabilitado, sin enviar nada. Cuenta la última espera que no sea un aviso (Notification).
        var raiz = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared");
        var apertura = new System.Text.RegularExpressions.Regex(@"public async Task (Abrir\w*Async)\([^)]*\)\s*\{");
        var espera = new System.Text.RegularExpressions.Regex(@"await (?!Notification\.)");
        var sinRedibujar = new List<string>();
        var revisadas = 0;
        foreach (var archivo in Directory.EnumerateFiles(raiz, "*.razor", SearchOption.AllDirectories))
        {
            var texto = File.ReadAllText(archivo);
            foreach (System.Text.RegularExpressions.Match m in apertura.Matches(texto))
            {
                var cuerpo = Cuerpo(texto, m.Index + m.Length);
                var esperas = espera.Matches(cuerpo);
                if (esperas.Count == 0) continue;
                revisadas++;
                if (!cuerpo[esperas[^1].Index..].Contains("StateHasChanged()", StringComparison.Ordinal))
                    sinRedibujar.Add($"{Path.GetRelativePath(RepoPath.FindRepoRoot(), archivo)} · {m.Groups[1].Value}");
            }
        }

        Assert.True(revisadas > 0, "No se encontró ninguna ventana con AbrirAsync que cargue: revisar la expresión.");
        Assert.True(sinRedibujar.Count == 0,
            "Ventanas que cargan al abrir y no se redibujan al terminar (llamar a StateHasChanged después de la carga):\n  " +
            string.Join("\n  ", sinRedibujar));
    }

    /// <summary>El cuerpo de un método desde su llave de apertura, contando llaves.</summary>
    private static string Cuerpo(string texto, int inicio)
    {
        var nivel = 1;
        var i = inicio;
        while (nivel > 0 && i < texto.Length)
        {
            if (texto[i] == '{') nivel++;
            else if (texto[i] == '}') nivel--;
            i++;
        }
        return texto[inicio..i];
    }

    [Fact]
    public void Ninguna_pantalla_migrada_deja_la_lista_vacia_en_silencio()
    {
        // El compañero del indicador: cuando la carga falla, la zona se destapa Y aparece el
        // aviso. Un `catch { _items = []; }` deja una tabla vacía sin explicación (Principio IX).
        var silenciosas = PantallasMigradas()
            .Where(f => File.ReadAllText(f).Contains("catch { _items = ", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoPath.FindRepoRoot(), f))
            .ToList();

        Assert.True(silenciosas.Count == 0,
            "Pantallas que vacían la lista sin avisar cuando la carga falla:\n  " + string.Join("\n  ", silenciosas));
    }
}
