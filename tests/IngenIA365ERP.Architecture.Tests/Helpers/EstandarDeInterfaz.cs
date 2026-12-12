using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IngenIA365ERP.Architecture.Tests.Helpers;

/// <summary>
/// Feature 036 (etapa 2, T220): el estándar de interfaz visto desde las pruebas. La tabla «necesidad → componente del kit → motor →
/// existe» y los patrones de lo que no va en una pantalla viven en <c>tools/scripts/estandar-de-interfaz.json</c>; aquí se leen y se
/// cuentan los incumplimientos por archivo. El guion que revisa una pantalla al guardarla (<c>tools/scripts/revisar-pantalla.mjs</c>)
/// lee el mismo archivo y cuenta igual: por eso los patrones son texto del JSON y no expresiones escritas dos veces.
///
/// <para>
/// Las tres pruebas que lo usan (<c>LasPantallasUsanElKit</c>, <c>LasMedidasLasPoneElKit</c>, <c>LasPantallasNoPasanDeSuTamano</c>)
/// guardan su lista de pendientes en <c>Principles/Pendientes/</c> con la cuenta de cada archivo, y esa lista <b>sólo se encoge</b>:
/// ver <see cref="Comprobar"/>.
/// </para>
///
/// <para>
/// Cómo se cuenta, igual aquí que en el guion: se quitan los comentarios de Razor (<c>@* … *@</c>) y de HTML (<c>&lt;!-- … --&gt;</c>)
/// sin mover las líneas, se saltan las líneas que empiezan con <c>//</c>, y cada patrón se busca línea por línea.
/// </para>
/// </summary>
internal static class EstandarDeInterfaz
{
    public const string ArchivoDeLaTabla = "tools/scripts/estandar-de-interfaz.json";
    public const string CarpetaDePendientes = "tests/IngenIA365ERP.Architecture.Tests/Principles/Pendientes";

    /// <summary>
    /// La lista se regenera a propósito, nunca sola: <c>1</c> la encoge (baja las cuentas que bajaron y quita las entradas que
    /// sobran; no agrega ni sube nada) y <c>todo</c> la escribe con las cuentas de hoy, que es para el cambio que marca «existe» un
    /// componente del kit y para la primera vez.
    /// </summary>
    public const string VariableDeRegeneracion = "ESTANDAR_ESCRIBIR_PENDIENTES";

    public sealed record Componente(
        string Necesidad, IReadOnlyList<string> Kit, IReadOnlyList<string> Motor, bool Existe,
        IReadOnlyList<string> Archivos, IReadOnlyList<string> TambienEn, string Mientras);

    public sealed record Patron(string Clave, Regex Expresion, string Encontrado, string Va, IReadOnlyList<string> Necesidades);

    /// <summary>El motor de un componente que ya existe: escrito directo fuera de sus archivos, es un incumplimiento.</summary>
    public sealed record MotorConKit(string Motor, Regex Expresion, Componente Componente);

    public sealed record Tabla(
        IReadOnlyList<string> Raices, string Kit, int LimiteDeLineas, IReadOnlyList<Componente> Componentes,
        IReadOnlyList<Patron> Directos, IReadOnlyList<Patron> Medidas, IReadOnlyList<MotorConKit> MotoresConKit);

    public sealed record Hallazgo(int Linea, string Clave, string Encontrado, string Va);

    /// <summary>Una pantalla del ámbito: su ruta desde la raíz del repositorio (con <c>/</c>) y sus líneas ya sin comentarios.</summary>
    public sealed record Pantalla(string Ruta, IReadOnlyList<string> Lineas)
    {
        public int TotalDeLineas => Lineas.Count;
    }

    private static readonly Regex ComentarioDeRazor = new(@"@\*[\s\S]*?\*@", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ComentarioDeHtml = new(@"<!--[\s\S]*?-->", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex LoQueNoEsSalto = new(@"[^\r\n]", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Salto = new(@"\r\n|\n|\r", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex LineaDeComentario = new(@"^[ \t]*//", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private const string FinDeNombre = "(?![A-Za-z0-9_-])";

    private static readonly Lazy<Tabla> _tabla = new(LeerLaTabla);
    private static readonly Lazy<IReadOnlyList<Pantalla>> _pantallas = new(LeerLasPantallas);

    public static Tabla LaTabla => _tabla.Value;

    /// <summary>Todas las pantallas del ámbito: los <c>.razor</c> bajo las raíces de la tabla, sin <c>obj</c>/<c>bin</c> ni la carpeta del kit.</summary>
    public static IReadOnlyList<Pantalla> Pantallas => _pantallas.Value;

    // ── La tabla ─────────────────────────────────────────────────────────────────────────────────────────────────────

    private static Tabla LeerLaTabla()
    {
        var ruta = Path.Combine(RepoPath.FindRepoRoot(), ArchivoDeLaTabla.Replace('/', Path.DirectorySeparatorChar));
        using var documento = JsonDocument.Parse(File.ReadAllText(ruta));
        var raiz = documento.RootElement;
        var ambito = raiz.GetProperty("ambito");

        var componentes = raiz.GetProperty("componentes").EnumerateArray()
            .Select(c => new Componente(
                c.GetProperty("necesidad").GetString()!,
                Textos(c, "kit"), Textos(c, "motor"), c.GetProperty("existe").GetBoolean(),
                Textos(c, "archivos"), Textos(c, "tambienEn"),
                c.TryGetProperty("mientras", out var m) ? m.GetString() ?? "" : ""))
            .ToList();

        var motores = componentes.Where(c => c.Existe)
            .SelectMany(c => c.Motor.Select(motor => new MotorConKit(motor, Expresion("<" + Regex.Escape(motor) + FinDeNombre), c)))
            .ToList();

        return new Tabla(
            Textos(ambito, "raices"), ambito.GetProperty("kit").GetString()!, ambito.GetProperty("limiteDeLineas").GetInt32(),
            componentes, Patrones(raiz, "directos"), Patrones(raiz, "medidas"), motores);
    }

    private static Regex Expresion(string patron) => new(patron, RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static IReadOnlyList<string> Textos(JsonElement objeto, string nombre) =>
        objeto.TryGetProperty(nombre, out var lista) ? lista.EnumerateArray().Select(x => x.GetString()!).ToList() : [];

    private static IReadOnlyList<Patron> Patrones(JsonElement raiz, string nombre) =>
        raiz.GetProperty(nombre).EnumerateArray()
            .Select(p => new Patron(
                p.GetProperty("clave").GetString()!, Expresion(p.GetProperty("patron").GetString()!),
                p.GetProperty("encontrado").GetString()!, p.GetProperty("va").GetString()!, Textos(p, "necesidades")))
            .ToList();

    // ── Las pantallas ────────────────────────────────────────────────────────────────────────────────────────────────

    private static IReadOnlyList<Pantalla> LeerLasPantallas()
    {
        var raiz = RepoPath.FindRepoRoot();
        var tabla = LaTabla;
        var pantallas = new List<Pantalla>();
        foreach (var carpeta in tabla.Raices)
        {
            var absoluta = Path.Combine(raiz, carpeta.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(absoluta)) continue;
            foreach (var archivo in Directory.EnumerateFiles(absoluta, "*.razor", SearchOption.AllDirectories))
            {
                var ruta = Path.GetRelativePath(raiz, archivo).Replace('\\', '/');
                if (!EnElAmbito(ruta)) continue;
                pantallas.Add(new Pantalla(ruta, Lineas(File.ReadAllText(archivo))));
            }
        }
        return pantallas.OrderBy(p => p.Ruta, StringComparer.Ordinal).ToList();
    }

    /// <summary>¿Le toca el estándar a este archivo? Un <c>.razor</c> bajo una raíz, que no es generado ni vive en el kit.</summary>
    public static bool EnElAmbito(string ruta)
    {
        var tabla = LaTabla;
        return ruta.EndsWith(".razor", StringComparison.Ordinal)
            && tabla.Raices.Any(r => ruta.StartsWith(r + "/", StringComparison.Ordinal))
            && !ruta.StartsWith(tabla.Kit, StringComparison.Ordinal)
            && !ruta.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
            && !ruta.Contains("/bin/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Las líneas de un fuente, sin comentarios y sin mover ninguna: la línea 120 sigue siendo la 120.</summary>
    public static IReadOnlyList<string> Lineas(string texto)
    {
        if (texto.Length > 0 && texto[0] == '﻿') texto = texto[1..];
        texto = ComentarioDeRazor.Replace(texto, m => LoQueNoEsSalto.Replace(m.Value, " "));
        texto = ComentarioDeHtml.Replace(texto, m => LoQueNoEsSalto.Replace(m.Value, " "));
        var lineas = Salto.Split(texto).ToList();
        if (lineas.Count > 0 && lineas[^1].Length == 0) lineas.RemoveAt(lineas.Count - 1);
        for (var i = 0; i < lineas.Count; i++)
            if (LineaDeComentario.IsMatch(lineas[i])) lineas[i] = "";
        return lineas;
    }

    // ── Lo que se cuenta ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Tablas, campos, listas, áreas de texto y botones directos, campos de formulario de Blazor y el motor de Syncfusion de un
    /// componente del kit que <b>ya existe</b>. El motor de un componente que todavía no existe se admite.
    /// </summary>
    public static IReadOnlyList<Hallazgo> DelKit(Pantalla pantalla)
    {
        var tabla = LaTabla;
        var motores = tabla.MotoresConKit
            .Where(m => !m.Componente.Archivos.Contains(pantalla.Ruta) && !m.Componente.TambienEn.Contains(pantalla.Ruta))
            .ToList();
        var hallazgos = new List<Hallazgo>();
        for (var i = 0; i < pantalla.Lineas.Count; i++)
        {
            var linea = pantalla.Lineas[i];
            if (linea.Length == 0) continue;
            foreach (var patron in tabla.Directos)
                for (var n = patron.Expresion.Matches(linea).Count; n > 0; n--)
                    hallazgos.Add(new Hallazgo(i + 1, patron.Clave, patron.Encontrado, patron.Va));
            foreach (var motor in motores)
                for (var n = motor.Expresion.Matches(linea).Count; n > 0; n--)
                    hallazgos.Add(new Hallazgo(i + 1, "motor:" + motor.Motor, $"{motor.Motor} escrito directo",
                        $"{string.Join(" o ", motor.Componente.Kit)}, que ya existe"));
        }
        return hallazgos;
    }

    /// <summary>Anchos, altos, tamaños de página, estilos y clases de componente escritos en la pantalla fuera de los del estándar.</summary>
    public static IReadOnlyList<Hallazgo> DeMedidas(Pantalla pantalla)
    {
        var hallazgos = new List<Hallazgo>();
        for (var i = 0; i < pantalla.Lineas.Count; i++)
        {
            var linea = pantalla.Lineas[i];
            if (linea.Length == 0) continue;
            foreach (var patron in LaTabla.Medidas)
                for (var n = patron.Expresion.Matches(linea).Count; n > 0; n--)
                    hallazgos.Add(new Hallazgo(i + 1, patron.Clave, patron.Encontrado, patron.Va));
        }
        return hallazgos;
    }

    /// <summary>Las primeras líneas de un archivo que incumple, para que el mensaje de la prueba diga dónde mirar.</summary>
    public static string Muestra(IReadOnlyList<Hallazgo> hallazgos, int tope = 8)
    {
        var lineas = hallazgos.Take(tope).Select(h => $"        línea {h.Linea}: {h.Encontrado} → {h.Va}").ToList();
        if (hallazgos.Count > tope) lineas.Add($"        … y {hallazgos.Count - tope} más");
        return string.Join("\n", lineas);
    }

    // ── La lista de pendientes ───────────────────────────────────────────────────────────────────────────────────────

    private static string RutaDePendientes(string regla) =>
        Path.Combine(RepoPath.FindRepoRoot(), CarpetaDePendientes.Replace('/', Path.DirectorySeparatorChar), regla + ".txt");

    /// <summary>La lista de una regla: «ruta = cuenta» por línea; <c>#</c> es comentario. Si el archivo no existe, vacía.</summary>
    public static Dictionary<string, int> LeerPendientes(string regla)
    {
        var lista = new Dictionary<string, int>(StringComparer.Ordinal);
        var ruta = RutaDePendientes(regla);
        if (!File.Exists(ruta)) return lista;
        foreach (var cruda in File.ReadAllLines(ruta))
        {
            var linea = cruda.Trim();
            if (linea.Length == 0 || linea[0] == '#') continue;
            var corte = linea.LastIndexOf(" = ", StringComparison.Ordinal);
            if (corte < 0 || !int.TryParse(linea[(corte + 3)..], out var cuenta))
                throw new InvalidOperationException($"{CarpetaDePendientes}/{regla}.txt: no se entiende la línea «{linea}». Va «ruta = cuenta».");
            lista[linea[..corte]] = cuenta;
        }
        return lista;
    }

    private static void EscribirPendientes(string regla, string queEs, IReadOnlyDictionary<string, int> lista)
    {
        var texto = new StringBuilder();
        texto.Append("# Pendientes de ").Append(regla).Append(" (feature 036): ").Append(queEs).Append('\n');
        texto.Append("# «ruta = cuenta». Esta lista sólo se encoge: la prueba falla si un archivo sube su cuenta, si aparece uno que no está\n");
        texto.Append("# aquí, o si una entrada sobra o dice más de lo que hay. Se baja a propósito, nunca sola:\n");
        texto.Append("#   ").Append(VariableDeRegeneracion).Append("=1 dotnet test tests/IngenIA365ERP.Architecture.Tests --filter \"FullyQualifiedName~")
            .Append(regla).Append("\"\n");
        texto.Append("# Con «todo» en vez de «1» se escribe con las cuentas de hoy: sólo en el cambio que marca «existe» un componente del kit en\n");
        texto.Append("# ").Append(ArchivoDeLaTabla).Append(". Una entrada que sube en cualquier otro cambio es una regresión.\n");
        foreach (var (ruta, cuenta) in lista.OrderBy(e => e.Key, StringComparer.Ordinal))
            texto.Append(ruta).Append(" = ").Append(cuenta).Append('\n');
        var archivo = RutaDePendientes(regla);
        Directory.CreateDirectory(Path.GetDirectoryName(archivo)!);
        File.WriteAllText(archivo, texto.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>
    /// Compara lo de hoy con la lista de pendientes de la regla y devuelve lo que no cuadra; vacío es que todo está en orden.
    /// <paramref name="hoy"/> trae sólo los archivos que incumplen, con su cuenta.
    /// <list type="bullet">
    /// <item>Un archivo que <b>sube</b> su cuenta, o que incumple y no está en la lista: se corrige el archivo.</item>
    /// <item>Una entrada que <b>sobra</b> (el archivo ya cumple o ya no existe) o que dice <b>más</b> de lo que hay: se baja la lista,
    /// con <see cref="VariableDeRegeneracion"/>. Así la lista encoge de verdad y lo ganado no se pierde.</item>
    /// </list>
    /// </summary>
    public static IReadOnlyList<string> Comprobar(
        string regla, string queEs, string unidad, IReadOnlyDictionary<string, int> hoy, Func<string, string>? detalle = null)
    {
        var lista = LeerPendientes(regla);
        var modo = Environment.GetEnvironmentVariable(VariableDeRegeneracion);
        if (modo == "todo")
        {
            lista = new Dictionary<string, int>(hoy, StringComparer.Ordinal);
            EscribirPendientes(regla, queEs, lista);
        }
        else if (modo == "1")
        {
            lista = lista.Where(e => hoy.ContainsKey(e.Key))
                .ToDictionary(e => e.Key, e => Math.Min(e.Value, hoy[e.Key]), StringComparer.Ordinal);
            EscribirPendientes(regla, queEs, lista);
        }

        var bajar = $"baje la lista: {VariableDeRegeneracion}=1 dotnet test tests/IngenIA365ERP.Architecture.Tests --filter \"FullyQualifiedName~{regla}\"";
        var problemas = new List<string>();
        foreach (var (ruta, cuenta) in hoy.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            var donde = detalle is null ? "" : "\n" + detalle(ruta);
            if (!lista.TryGetValue(ruta, out var antes))
                problemas.Add($"NUEVO  {ruta}: {cuenta} {unidad} y no está en la lista de pendientes. Corrija el archivo.{donde}");
            else if (cuenta > antes)
                problemas.Add($"SUBIÓ  {ruta}: de {antes} a {cuenta} {unidad}. Corrija el archivo: la lista no sube.{donde}");
            else if (cuenta < antes)
                problemas.Add($"BAJÓ   {ruta}: de {antes} a {cuenta} {unidad}. Bien: ahora {bajar}");
        }
        foreach (var (ruta, antes) in lista.OrderBy(e => e.Key, StringComparer.Ordinal))
            if (!hoy.ContainsKey(ruta))
                problemas.Add($"SOBRA  {ruta}: está en la lista con {antes} y ya cumple o ya no existe. Ahora {bajar}");
        return problemas;
    }

    public static string Mensaje(string regla, IReadOnlyList<string> problemas, int tope = 40)
    {
        var texto = new StringBuilder();
        texto.Append(regla).Append(": ").Append(problemas.Count).Append(" archivo(s) no cuadran con ").Append(CarpetaDePendientes).Append('/')
            .Append(regla).Append(".txt.\n");
        texto.Append("Qué va en vez de lo encontrado, línea por línea: node tools/scripts/revisar-pantalla.mjs <archivo.razor>\n");
        texto.Append("La tabla del estándar: src/Presentation/IngenIA365ERP.Shared/CLAUDE.md y docs/manual/estandar-de-interfaz.md\n\n");
        foreach (var problema in problemas.Take(tope)) texto.Append("  ").Append(problema).Append('\n');
        if (problemas.Count > tope) texto.Append("  … y ").Append(problemas.Count - tope).Append(" más\n");
        return texto.ToString();
    }
}
