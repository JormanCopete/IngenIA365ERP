using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace IngenIA365ERP.Shared.Components.Asistente;

/// <summary>
/// Pinta la respuesta del asistente (feature 041, plan §3.6): párrafos, listas, negrita y enlaces internos, y nada más. Nunca escribe HTML: lo
/// que no entiende sale como texto. Un enlace que no empieza por una sola «/» se queda en su texto. Mientras se escribe (<see cref="SinEnlaces"/>)
/// no hay enlaces, porque todavía no se han verificado.
/// </summary>
public sealed partial class TextoDelAsistente : ComponentBase
{
    [Parameter] public string? Texto { get; set; }

    [Parameter] public bool SinEnlaces { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder b)
    {
        string? lista = null;
        var parrafo = new List<string>();

        void CerrarParrafo()
        {
            if (parrafo.Count == 0) return;
            b.OpenElement(0, "p");
            Linea(b, string.Join(' ', parrafo));
            b.CloseElement();
            parrafo.Clear();
        }
        void CerrarLista()
        {
            if (lista is null) return;
            b.CloseElement();
            lista = null;
        }

        foreach (var cruda in (Texto ?? string.Empty).ReplaceLineEndings("\n").Split('\n'))
        {
            var linea = cruda.Trim();
            var item = Item().Match(linea);
            if (item.Success)
            {
                CerrarParrafo();
                var numero = item.Groups[1].Value;
                var clase = numero.Length > 0 ? "ol" : "ul";
                if (lista != clase)
                {
                    CerrarLista();
                    b.OpenElement(1, clase);
                    // Una lista cortada por un párrafo sigue con el número que traía.
                    if (numero.Length > 0 && numero != "1") b.AddAttribute(2, "start", numero);
                    lista = clase;
                }
                b.OpenElement(3, "li");
                Linea(b, item.Groups[2].Value);
                b.CloseElement();
                continue;
            }
            if (linea.Length == 0) { CerrarParrafo(); continue; }
            CerrarLista();
            parrafo.Add(Titulo().Replace(linea, ""));
        }
        CerrarParrafo();
        CerrarLista();
    }

    private void Linea(RenderTreeBuilder b, string linea)
    {
        var desde = 0;
        foreach (Match m in Marca().Matches(linea))
        {
            if (m.Index > desde) b.AddContent(4, linea[desde..m.Index]);
            desde = m.Index + m.Length;
            if (m.Groups["negrita"].Success)
            {
                b.OpenElement(5, "strong");
                b.AddContent(6, m.Groups["negrita"].Value);
                b.CloseElement();
            }
            else if (!SinEnlaces && EsInterno(m.Groups["ruta"].Value))
            {
                b.OpenElement(7, "a");
                b.AddAttribute(8, "href", m.Groups["ruta"].Value);
                b.AddContent(9, m.Groups["enlace"].Value);
                b.CloseElement();
            }
            else b.AddContent(10, m.Groups["enlace"].Value);
        }
        if (desde < linea.Length) b.AddContent(11, linea[desde..]);
    }

    public static bool EsInterno(string? ruta) => ruta is { Length: > 1 } && ruta[0] == '/' && ruta[1] is not ('/' or '\\');

    [GeneratedRegex(@"^(?:(\d{1,3})[.)]|[-*•])\s+(.+)$")]
    private static partial Regex Item();

    [GeneratedRegex(@"^#{1,6}\s+")]
    private static partial Regex Titulo();

    [GeneratedRegex(@"\*\*(?<negrita>[^*]+)\*\*|\[(?<enlace>[^\]]+)\]\((?<ruta>[^)\s]+)\)")]
    private static partial Regex Marca();
}
