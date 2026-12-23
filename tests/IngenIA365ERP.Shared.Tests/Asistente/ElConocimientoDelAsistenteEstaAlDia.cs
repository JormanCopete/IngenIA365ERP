using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using IngenIA365ERP.Shared.Services.Manual;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Helpers;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Asistente;

/// <summary>
/// Feature 041 (FR-010, FR-011, FR-015): <c>conocimiento.g.json</c> es el manual, el mapa del menú y las recetas marcadas de esta versión. La API no
/// referencia a Shared, así que viaja como archivo generado y aquí se compara. Para regenerarlo: <c>tools/scripts/generar-conocimiento.ps1</c>.
/// </summary>
public partial class ElConocimientoDelAsistenteEstaAlDia
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, NewLine = "\n",
    };

    private static string Archivo => Path.Combine(Repositorio.Raiz(), "src", "Core", "IngenIA365ERP.Application", "Assistant", "Conocimiento", "conocimiento.g.json");

    [Fact]
    public void El_archivo_es_el_manual_y_el_menu_de_esta_version()
    {
        var generado = JsonSerializer.Serialize(new { guias = Guias(), menu = Menu() }, Json) + "\n";
        if (Environment.GetEnvironmentVariable("ASISTENTE_ESCRIBIR_CONOCIMIENTO") == "si") File.WriteAllText(Archivo, generado);

        File.Exists(Archivo).Should().BeTrue("falta generarlo con tools/scripts/generar-conocimiento.ps1");
        (File.ReadAllText(Archivo).ReplaceLineEndings("\n") == generado).Should().BeTrue(
            "el manual, el menú o una receta marcada cambió: corra tools/scripts/generar-conocimiento.ps1 y súbalo en el mismo cambio");
    }

    /// <summary>El repositorio es público y esto lo lee cualquier cooperativa: nada de nombres propios de una ni de documentos.</summary>
    [Fact]
    public void Ninguna_guia_nombra_a_una_cooperativa_ni_trae_un_documento()
    {
        var malas = Guias().SelectMany(g => DatoReal().Matches($"{g.Titulo} {g.Resumen} {g.Texto}").Select(m => $"{g.Id}: {m.Value}")).ToList();
        malas.Should().BeEmpty("una guía para el asistente no nombra cooperativas, personas ni datos reales (FR-015)");
    }

    private sealed record Guia(string Id, string Titulo, string Modulo, string? Ruta, string Resumen, string Texto, IReadOnlyList<string> Claves);

    private static List<Guia> Guias()
    {
        var delManual = ManualCatalogo.Temas.Select(t => new Guia(t.Slug, t.Titulo, t.Modulo, t.RutaEsNavegable ? t.Ruta : null, t.Resumen, Texto(t), t.PalabrasClave));
        return [.. delManual.Concat(Recetas()).OrderBy(g => g.Id, StringComparer.Ordinal)];
    }

    private static string Texto(TemaDeManual t)
    {
        var pasos = t.Pasos.Select((p, i) => $"{i + 1}. {p.Titulo}{(string.IsNullOrWhiteSpace(p.Detalle) ? "" : ": " + p.Detalle)}{(p.Ruta is null || p.Ruta.Contains('{') ? "" : $" [{p.Ruta}]")}");
        var requisitos = t.Requisitos.Count == 0 ? [] : t.Requisitos.Select(r => "- " + r).Prepend("Requisitos:");
        return string.Join("\n", pasos.Concat(requisitos));
    }

    private static object Menu() => MapaDelMenu.Opciones.Select(o => new { camino = o.Camino, ruta = o.Ruta, permisosDelMenu = o.PermisosDelMenu, permisosDeAcceso = o.PermisosDeAcceso }).ToList();

    /// <summary>Una receta de docs/manual entra sólo si termina con <c>&lt;!-- asistente: usuario-final | módulo | claves --&gt;</c>.</summary>
    private static IEnumerable<Guia> Recetas()
    {
        foreach (var archivo in Directory.EnumerateFiles(Path.Combine(Repositorio.Raiz(), "docs", "manual"), "*.md").Order(StringComparer.Ordinal))
        {
            var texto = NotaInterna().Replace(File.ReadAllText(archivo).ReplaceLineEndings("\n"), "");
            var marca = Marca().Match(texto);
            if (!marca.Success) continue;
            var cuerpo = texto[..marca.Index].Trim();
            var titulo = cuerpo.Split('\n')[0].TrimStart('#', ' ');
            cuerpo = Enlace().Replace(cuerpo[cuerpo.IndexOf('\n')..], "$1").Trim();
            var claves = marca.Groups[2].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var id = "receta-" + Path.GetFileNameWithoutExtension(archivo);
            // Una receta larga entra por secciones: el asistente abre sólo la que necesita y ninguna llega cortada.
            var partes = cuerpo.Length <= LargoDeUnaGuia ? [cuerpo] : Seccion().Split(cuerpo).Where(p => p.Trim().Length > 0).ToArray();
            for (var i = 0; i < partes.Length; i++)
            {
                var lineas = partes[i].Trim().Split('\n', 2);
                var esSeccion = lineas[0].StartsWith("## ", StringComparison.Ordinal);
                var texto2 = (esSeccion ? lineas.ElementAtOrDefault(1) ?? "" : partes[i]).Trim();
                if (texto2.Length == 0) continue;
                yield return new Guia(partes.Length == 1 ? id : $"{id}-{i + 1}", esSeccion ? $"{titulo}: {lineas[0][3..].Trim()}" : titulo, marca.Groups[1].Value.Trim(), null,
                    Resumir(texto2), texto2, claves);
            }
        }
    }

    private const int LargoDeUnaGuia = 5_000;

    private static string Resumir(string texto)
    {
        var primero = texto.Split("\n\n")[0].Replace('\n', ' ');
        return primero.Length <= 300 ? primero : primero[..300] + "…";
    }

    /// <summary>«(pedido del dueño)», «(feature 031)», «(R0 y R1)»: notas nuestras en los títulos, que al usuario no le dicen nada.</summary>
    [GeneratedRegex(@" \((?:pedido del dueño|features? [\d y]+|[RT]\d(?:, [RT]\d)*(?: [ya] [RT]\d)?)\)")]
    private static partial Regex NotaInterna();

    [GeneratedRegex(@"^(?=## )", RegexOptions.Multiline)]
    private static partial Regex Seccion();

    [GeneratedRegex(@"<!-- asistente: usuario-final \| ([^|]+) \| ([^|]+?) -->")]
    private static partial Regex Marca();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
    private static partial Regex Enlace();

    [GeneratedRegex(@"\bCOO[A-Z]{3,}\b|\bCoop(?!erativ|cen)[a-záéíóú]{3,}|\bNIT\s*\d{3}|\b\d{3}\.\d{3}\.\d{3}\b|[Pp]edido del dueño")]
    private static partial Regex DatoReal();
}
