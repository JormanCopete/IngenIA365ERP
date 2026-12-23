using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 008 (FR-006, SC-003; constitución, Principio V): la persona se escribe desde la
/// interfaz en UN solo sitio —el diálogo compartido de <c>Components/Personas</c>— y el
/// formulario existe una vez. Hasta el 2026-09-13 el diálogo estaba copiado a mano en Personas,
/// Empleados y Asociados, con catálogos distintos, y Empleados/Asociados hacían un <c>PUT</c> de la
/// persona con sólo su bandera que apagaba las demás. Esta prueba impide que vuelva a pasar.
///
/// <para>
/// También fija que el buscador de personas es <c>PersonSearchPicker</c> (constitución: nunca
/// buscadores ad-hoc). Los que quedan de antes están en una lista explícita que la fase 2 vacía;
/// agregar uno nuevo a la lista es una decisión, no un descuido.
/// </para>
/// </summary>
public class LaPersonaSeEscribeEnUnSoloSitio
{
    private static readonly string Shared = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared");

    /// <summary>
    /// Lo único que puede escribir la persona desde la interfaz. Desde la feature 036 (etapa 4) la lógica del diálogo vive en su clase de
    /// estado, que es del diálogo y de nadie más.
    /// </summary>
    private static readonly string[] EscritoresPermitidos =
    [
        Path.Combine("Components", "Personas", "PersonaDialog.razor"),
        Path.Combine("Components", "Personas", "EstadoDelDialogoDePersona.cs"),
        Path.Combine("Services", "Core", "PersonasClient.cs"),
    ];

    /// <summary>
    /// Buscadores ad-hoc heredados de antes de la 008. Los dos que quedaban (<c>Recaudos</c> y <c>SolicitudCredito</c> de la cartera
    /// heredada) se fueron con sus pantallas al retirar el crédito heredado (feature 013, T0193): la lista queda vacía y cualquier
    /// buscador ad-hoc nuevo rompe la prueba.
    /// </summary>
    private static readonly string[] BuscadoresAdHocHeredados = [];

    private static readonly Regex EscribePersona = new(
        @"(PostAsJsonAsync|PutAsJsonAsync|CrearAsync|ActualizarAsync)\s*(<[^>]+>)?\s*\(\s*\$?""/?api/core/people(/|""|\{)",
        RegexOptions.Compiled);

    /// <summary>
    /// Feature 008, fase 2: un buscador ad-hoc no sólo llama a <c>/search</c>. También cuenta listar personas con filtro
    /// (<c>/api/core/people?…</c>, que es la grilla de Personas) o resolverlas por documento (<c>/by-document</c>, que es
    /// del diálogo compartido por <c>PersonasClient</c>).
    /// </summary>
    private static readonly Regex LlamaAlBuscador = new(@"api/core/people(/search|/by-document|\?)", RegexOptions.Compiled);

    /// <summary>
    /// La grilla del maestro lista personas con filtro; no es un buscador ad-hoc. Desde la feature 036 (etapa 4) esa lectura vive en la
    /// clase de estado de la lista, no en la página.
    /// </summary>
    private static readonly string ListaDelMaestro = Path.Combine("Components", "Personas", "EstadoDeLaListaDePersonas.cs");

    /// <summary>
    /// Toda pantalla y todo código de la interfaz. Desde la feature 036 (etapa 4) la lógica de una pantalla puede vivir en una clase de
    /// estado junto a sus componentes, así que se revisan todos los <c>.cs</c>, no sólo los de <c>Services</c>.
    /// </summary>
    private static IEnumerable<string> Fuentes() =>
        Directory.EnumerateFiles(Shared, "*.razor", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Shared, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static string Relativo(string f) => Path.GetRelativePath(Shared, f);

    /// <summary>
    /// Las pantallas y sus componentes: los <c>.razor</c> y, desde la feature 036 (etapa 4), también los <c>.cs</c> de <c>Components</c> y
    /// <c>Pages</c>, donde ahora vive la lógica de una ventana partida (su clase de estado). Lo que antes se atrapaba en el <c>.razor</c> se
    /// atrapa igual en la clase. <c>Services</c> queda fuera: ahí están los clientes tipados, que sí llaman a la API.
    /// </summary>
    private static IEnumerable<string> Pantallas() =>
        Fuentes().Where(f => f.EndsWith(".razor", StringComparison.OrdinalIgnoreCase)
            || (f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                && (Relativo(f).StartsWith("Components" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || Relativo(f).StartsWith("Pages" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))));

    [Fact]
    public void Solo_el_dialogo_compartido_escribe_la_persona()
    {
        var escritores = Fuentes()
            .Where(f => EscribePersona.IsMatch(File.ReadAllText(f)))
            .Select(Relativo)
            .Where(r => !EscritoresPermitidos.Contains(r, StringComparer.OrdinalIgnoreCase))
            .ToList();

        Assert.True(escritores.Count == 0,
            "Estos archivos escriben la persona (POST/PUT a /api/core/people) fuera del diálogo compartido " +
            "(feature 008, FR-006; Principio V):\n  " + string.Join("\n  ", escritores));
    }

    /// <summary>Feature 029: las fichas de rol que contienen a la persona.</summary>
    private static readonly string[] FichasDeRol =
    [
        Path.Combine("Pages", "Asociados", "RegistroAsociado.razor"),
        Path.Combine("Pages", "Nomina", "Empleados.razor"),
        Path.Combine("Pages", "Ventas", "Vendedores.razor"),
    ];

    /// <summary>
    /// Feature 029 (FR-001, FR-006, SC-002): las fichas de Asociados, Empleados y Vendedores editan la persona ahí mismo, con las cuatro
    /// secciones de Personas, y ya no abren el diálogo encima («Editar datos de la persona»). Hasta el 2026-11-28 lo abrían, mostraban
    /// «Guardar cambios» con los campos bloqueados y no pedían los datos tributarios.
    /// </summary>
    [Fact]
    public void Las_fichas_de_rol_editan_la_persona_en_la_misma_ficha()
    {
        string[] secciones = ["Identificacion", "Contacto", "Demografia", "DatosTributarios"];
        var fallas = new List<string>();
        foreach (var ficha in FichasDeRol)
        {
            var texto = File.ReadAllText(Path.Combine(Shared, ficha));
            if (Regex.IsMatch(texto, @"<PersonaDialog\b"))
                fallas.Add($"{ficha}: abre PersonaDialog para editar la persona (debe editarse en la misma ficha)");
            if (texto.Contains("Editar datos de la persona", StringComparison.Ordinal))
                fallas.Add($"{ficha}: conserva el botón «Editar datos de la persona»");
            foreach (var seccion in secciones.Where(x => !texto.Contains($"SeccionDePersona.{x}", StringComparison.Ordinal)))
                fallas.Add($"{ficha}: le falta la sección {seccion} de la persona");
            if (!texto.Contains("<AvisoDePersonaEnFicha", StringComparison.Ordinal))
                fallas.Add($"{ficha}: no usa AvisoDePersonaEnFicha (aviso sin permiso y otros roles)");
            if (!texto.Contains("PersonaEnFicha.DeExistente", StringComparison.Ordinal))
                fallas.Add($"{ficha}: no arma la persona con PersonaEnFicha");
        }

        Assert.True(fallas.Count == 0, "Las fichas de rol deben editar la persona en la misma ficha (feature 029):\n  " + string.Join("\n  ", fallas));
    }

    /// <summary>
    /// Feature 029 (FR-003, FR-013): la corrección de la persona desde una ficha de rol viaja con el rol por las rutas en un paso
    /// (<c>with-person</c>, <c>for-person</c>); ninguna ficha guarda el rol por su ruta suelta mientras la persona se edita aparte.
    /// </summary>
    [Fact]
    public void Las_fichas_de_rol_guardan_persona_y_rol_en_un_paso()
    {
        var sueltas = new Regex(@"(PostAsJsonAsync|PutAsJsonAsync)\s*\(\s*\$?""/api/(core/associates|payroll/employees)(/\{[^}]+\})?""",
            RegexOptions.Compiled);
        var fallas = FichasDeRol
            .Where(f => sueltas.IsMatch(File.ReadAllText(Path.Combine(Shared, f))))
            .ToList();
        var vendedores = File.ReadAllText(Path.Combine(Shared, FichasDeRol[2]));
        if (Regex.IsMatch(vendedores, @"\bActualizarVendedorAsync\s*\("))
            fallas.Add(FichasDeRol[2] + " (ActualizarVendedorAsync)");

        Assert.True(fallas.Count == 0,
            "Estas fichas guardan el rol por la ruta suelta; persona y rol van juntos por with-person/for-person (feature 029):\n  " +
            string.Join("\n  ", fallas));
    }

    [Fact]
    public void Ninguna_pantalla_declara_su_propio_modelo_de_persona()
    {
        var copias = Fuentes()
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"\bclass\s+(PersonModel|PersonEditDto)\b"))
            .Select(Relativo)
            .ToList();

        Assert.True(copias.Count == 0,
            "El formulario de persona vive en PersonaFormularioModelo; estas pantallas volvieron a copiarlo:\n  " +
            string.Join("\n  ", copias));
    }

    [Fact]
    public void El_buscador_de_personas_es_PersonSearchPicker()
    {
        var picker = Path.Combine("Components", "Shared", "PersonSearchPicker.razor");
        var adHoc = Pantallas()
            .Where(f => LlamaAlBuscador.IsMatch(File.ReadAllText(f)))
            .Select(Relativo)
            .Where(r => !r.Equals(picker, StringComparison.OrdinalIgnoreCase) && !r.Equals(ListaDelMaestro, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var nuevos = adHoc.Except(BuscadoresAdHocHeredados, StringComparer.OrdinalIgnoreCase).ToList();
        Assert.True(nuevos.Count == 0,
            "Buscadores de personas ad-hoc nuevos (la constitución manda usar <PersonSearchPicker>):\n  " +
            string.Join("\n  ", nuevos));

        // La lista de heredados sólo puede achicarse: si uno ya migró, hay que sacarlo de ahí.
        var yaMigrados = BuscadoresAdHocHeredados.Except(adHoc, StringComparer.OrdinalIgnoreCase).ToList();
        Assert.True(yaMigrados.Count == 0,
            "Estos buscadores ya no son ad-hoc: sacalos de BuscadoresAdHocHeredados para que la lista siga siendo cierta:\n  " +
            string.Join("\n  ", yaMigrados));
    }

    /// <summary>
    /// Feature 012 (T46, T175): la autorización de datos al crear se captura en el mismo sitio que la persona. Sólo el
    /// diálogo compartido pide la política vigente y arma <c>AutorizacionAlCrearDto</c>; cada pantalla que da de alta
    /// (POS, Compras) lo abre con <c>CapturarAutorizacion</c> en vez de copiar el aviso.
    /// </summary>
    [Fact]
    public void Solo_el_dialogo_compartido_captura_la_autorizacion_al_crear()
    {
        string[] permitidos =
        [
            Path.Combine("Components", "Personas", "PersonaDialog.razor"),
            Path.Combine("Components", "Personas", "EstadoDelDialogoDePersona.cs"),
            // Feature 039: la lógica salió del diálogo para compartirla con el registro del asociado, que sigue sin leer la política por su cuenta.
            Path.Combine("Components", "Personas", "AutorizacionDeLaPersonaNueva.cs"),
            Path.Combine("Services", "Core", "PersonasClient.cs"),
            Path.Combine("Services", "Core", "PersonasDtos.cs"),
        ];
        var capturan = Fuentes()
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"habeas-data/policies/current|\bnew\s+AutorizacionAlCrearDto\b|\bPoliticaDeDatosVigenteAsync\b"))
            .Select(Relativo)
            .Where(r => !permitidos.Contains(r, StringComparer.OrdinalIgnoreCase))
            .ToList();

        Assert.True(capturan.Count == 0,
            "La autorización de datos al crear se captura sólo con AutorizacionDeLaPersonaNueva (PersonaDialog y EstadoDeAutorizaciones; feature 012, T46; 039):\n  " +
            string.Join("\n  ", capturan));
    }

    /// <summary>
    /// Feature 012 (T46, T175): el registro de consentimientos lo escriben el alta con autorización
    /// (<c>AutorizacionDeDatos</c>) y los dos comandos de Habeas Data; nadie más agrega filas a
    /// <c>CMP_HabeasDataConsents</c>.
    /// </summary>
    [Fact]
    public void Solo_la_autorizacion_y_Habeas_Data_escriben_consentimientos()
    {
        var application = Path.Combine(RepoPath.FindRepoRoot(), "src", "Core", "IngenIA365ERP.Application");
        string[] permitidos =
        [
            Path.Combine("Compliance", "HabeasData", "AutorizacionDeDatos.cs"),
            Path.Combine("Compliance", "HabeasData", "AcceptConsent", "AcceptConsentCommand.cs"),
            Path.Combine("Compliance", "HabeasData", "RevokeConsent", "RevokeConsentCommand.cs"),
        ];
        var escritores = Directory.EnumerateFiles(application, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"HabeasDataConsents\s*\.\s*(Add|AddRange)\b|new\s+HabeasDataConsent\b"))
            .Select(f => Path.GetRelativePath(application, f))
            .Where(r => !permitidos.Contains(r, StringComparer.OrdinalIgnoreCase))
            .ToList();

        Assert.True(escritores.Count == 0,
            "Estos archivos escriben consentimientos de Habeas Data fuera de AutorizacionDeDatos y los comandos de Habeas Data:\n  " +
            string.Join("\n  ", escritores));
    }

    /// <summary>
    /// Feature 008, fase 2: los roles que son sólo una marca (proveedor, cliente, tercero) no tienen compuesto «con persona»;
    /// el módulo que da de alta abre el diálogo compartido con la marca premarcada. Hasta el 2026-10-30 Compras y el POS lo
    /// abrían sin ella y el proveedor o el cliente recién creado quedaba sin su marca.
    /// </summary>
    [Fact]
    public void Las_altas_de_un_rol_marca_llegan_con_la_marca()
    {
        var casos = new[]
        {
            (Archivo: Path.Combine("Components", "Compras", "SelectorDeProveedor.razor"), Rol: "supplier"),
            (Archivo: Path.Combine("Components", "Pos", "ClienteDelPos.razor"), Rol: "customer"),
            (Archivo: Path.Combine("Components", "Contabilidad", "LineasDeComprobante.razor"), Rol: "thirdparty"),
        };
        var faltan = casos
            .Where(c => !Regex.IsMatch(File.ReadAllText(Path.Combine(Shared, c.Archivo)), $@"<PersonaDialog\b[^>]*RolSimpleInicial=""{c.Rol}"""))
            .Select(c => $"{c.Archivo} (RolSimpleInicial=\"{c.Rol}\")")
            .ToList();

        Assert.True(faltan.Count == 0,
            "Estas altas de persona deben abrir PersonaDialog con la marca de su rol premarcada:\n  " + string.Join("\n  ", faltan));
    }

    [Fact]
    public void La_marca_de_conductor_la_escribe_solo_RolDeConductor()
    {
        // Feature 020 (T093; R5; FR-019): fuera de RolDeConductor, ningún archivo de Application asigna IsDriver.
        var app = Path.Combine(RepoPath.FindRepoRoot(), "src", "Core", "IngenIA365ERP.Application");
        var culpables = Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith("DriversFeature.cs", StringComparison.OrdinalIgnoreCase))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"\.IsDriver\s*=[^=]"))
            .Select(f => Path.GetRelativePath(app, f))
            .ToList();
        Assert.True(culpables.Count == 0, "IsDriver se escribe fuera de RolDeConductor:\n  " + string.Join("\n  ", culpables));
        var rol = File.ReadAllText(Path.Combine(app, "Transport", "Drivers", "DriversFeature.cs"));
        Assert.Contains("public sealed class RolDeConductor", rol, StringComparison.Ordinal);
    }

    [Fact]
    public void Los_modulos_ya_no_pisan_las_banderas_con_un_PUT_de_persona()
    {
        // La forma concreta del bug: mandar IsEmployee/IsAssociate en un PUT de la persona desde
        // un módulo. El contrato del servidor ya no las acepta; esto evita que alguien las vuelva a
        // escribir en el cliente creyendo que hacen algo.
        var culpables = Pantallas()
            // Asignación en C# (inicializador o sentencia), no el filtro «&IsEmployee=true» de una URL.
            // Feature 020 (T093; R5): IsDriver la escribe sólo RolDeConductor.
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"\b(IsEmployee|IsAssociate|IsSalesperson|IsDriver)\s*=\s*true\s*[,;}]"))
            .Select(Relativo)
            .ToList();

        Assert.True(culpables.Count == 0,
            "Pantallas que intentan encender una bandera derivada desde el cliente (la escribe el handler de la fila hija):\n  " +
            string.Join("\n  ", culpables));
    }
}
