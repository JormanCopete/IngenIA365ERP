using IngenIA365ERP.Shared.Services.Reportes;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// 2026-12-20 (pedido del dueño): el camino del libro auxiliar —las migas— y la dirección que lo guarda. Cada miga dice su nivel
/// («Clase 1 Activo › Cuenta 1105 Caja › Tercero … › Doc. cruce … › Comprobante …»). El camino con nombres lo manda el servidor
/// (<see cref="TablaReporteDto.Camino"/>); <see cref="DesdeNodo"/> arma uno provisional con lo que dice la dirección, para pintar algo
/// mientras llega la respuesta. La posición (filtros, <c>node</c> y, bajo un comprobante, <c>parent</c>) va en la dirección: Atrás del
/// navegador sube un nivel y recargar no pierde dónde se estaba.
/// </summary>
public static class CaminoDelLibro
{
    public const string Ruta = "/contabilidad/libro-auxiliar";

    /// <summary>Un nivel del camino: cómo se llama y qué nodo pide a la API (nulo = la raíz).</summary>
    public sealed record Miga(string Texto, string? Nodo);

    /// <summary>El nombre de la raíz según la vista elegida en los filtros.</summary>
    public static string Raiz(FiltrosDeInformeModelo f) =>
        f.ShowEntries ? "Movimientos por cuenta" : f.OnlyMovement ? "Cuentas de movimiento" : "Clases";

    /// <summary>El nivel de una cuenta por el largo de su código (1, 2, 4, 6 dígitos; luego 7–9 y 10–12, ver <c>LongitudDeAuxiliar</c>).</summary>
    public static string NombreDeNivel(string codigo) => codigo.Length switch
    {
        1 => "Clase",
        2 => "Grupo",
        3 or 4 => "Cuenta",
        5 or 6 => "Subcuenta",
        >= 7 and <= 9 => "Auxiliar",
        >= 10 => "Subauxiliar",
        _ => "Cuenta",
    };

    /// <summary>
    /// El camino provisional de un nodo que llegó por la dirección: las cuentas por la regla de longitud del código, con su nivel
    /// y su código (los nombres llegan con la respuesta); un tercero, un documento cruce o un comprobante, con su nivel y sin la
    /// clave cruda. Un comprobante cuelga del nodo de donde se abrió (<paramref name="padre"/>), si se sabe.
    /// </summary>
    public static List<Miga> DesdeNodo(string? nodo, string raiz, string? padre = null)
    {
        var migas = new List<Miga> { new(raiz, null) };
        if (string.IsNullOrWhiteSpace(nodo)) return migas;
        var separador = nodo.IndexOf(':');
        if (separador <= 0) return migas;
        var tipo = nodo[..separador];
        var clave = nodo[(separador + 1)..];
        switch (tipo)
        {
            case "voucher":
                migas = padre is { Length: > 0 } && !padre.StartsWith("voucher:", StringComparison.Ordinal) ? DesdeNodo(padre, raiz) : migas;
                migas.Add(new Miga("Comprobante", nodo));
                return migas;
            case "entries":
                migas.Add(new Miga($"{NombreDeNivel(clave)} {clave}", nodo));
                return migas;
            case "account" or "person" or "document":
                break;
            default:
                return migas;
        }

        var partes = clave.Split('|', 4);
        var codigo = partes[0];
        foreach (var largo in new[] { 1, 2, 4, 6 })
        {
            if (codigo.Length <= largo) break;
            migas.Add(new Miga($"{NombreDeNivel(codigo[..largo])} {codigo[..largo]}", $"account:{codigo[..largo]}"));
        }
        if (codigo.Length > 0) migas.Add(new Miga($"{NombreDeNivel(codigo)} {codigo}", $"account:{codigo}"));
        if (tipo == "account") return migas;

        var tercero = partes.Length > 1 ? partes[1] : "none";
        migas.Add(new Miga(EsNinguno(tercero) ? "Tercero: sin tercero" : "Tercero", $"person:{codigo}|{tercero}"));
        if (tipo == "person") return migas;

        var tipoCruce = partes.Length > 2 && !EsNinguno(partes[2]) ? partes[2] : null;
        var numero = partes.Length > 3 && !EsNinguno(partes[3]) ? partes[3] : null;
        var documento = string.Join(" ", new[] { tipoCruce, numero }.Where(s => s is not null));
        migas.Add(new Miga(documento.Length == 0 ? "Doc. cruce: sin documento" : $"Doc. cruce {documento}", nodo));
        return migas;
    }

    /// <summary>
    /// El camino con los nombres que mandó el servidor. Un comprobante sólo trae su propio paso: se cuelga del camino de donde se
    /// abrió (<paramref name="delPadre"/>), si lo hay.
    /// </summary>
    public static List<Miga> DesdeServidor(string raiz, IReadOnlyList<PasoDelCaminoDto> pasos, IReadOnlyList<Miga>? delPadre = null)
    {
        var migas = pasos.Count > 0 && pasos[0].Nodo?.StartsWith("voucher:", StringComparison.Ordinal) == true && delPadre is { Count: > 0 }
            ? delPadre.ToList()
            : [new Miga(raiz, null)];
        migas.AddRange(pasos.Select(p => new Miga($"{p.Nivel} {p.Texto}", p.Nodo)));
        return migas;
    }

    /// <summary>La dirección de la pantalla en esa posición: los filtros aplicados, el nodo y, bajo un comprobante, de dónde se abrió.</summary>
    public static string Url(FiltrosDeInformeModelo filtros, string? nodo, string? padre = null)
    {
        var query = filtros.ToQuery();
        if (!string.IsNullOrWhiteSpace(nodo)) query = FiltrosDeInformeModelo.Unir(query, $"node={Uri.EscapeDataString(nodo)}");
        if (!string.IsNullOrWhiteSpace(nodo) && !string.IsNullOrWhiteSpace(padre)) query = FiltrosDeInformeModelo.Unir(query, $"parent={Uri.EscapeDataString(padre)}");
        return string.IsNullOrEmpty(query) ? Ruta : $"{Ruta}?{query}";
    }

    /// <summary>Un parámetro de la query (con o sin «?», o una URL completa); nulo si no viene o viene vacío.</summary>
    public static string? Parametro(string? query, string nombre)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;
        var q = query;
        var signo = q.IndexOf('?');
        if (signo >= 0) q = q[(signo + 1)..];
        foreach (var par in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var igual = par.IndexOf('=');
            if (igual <= 0) continue;
            if (!string.Equals(Uri.UnescapeDataString(par[..igual]), nombre, StringComparison.OrdinalIgnoreCase)) continue;
            var valor = Uri.UnescapeDataString(par[(igual + 1)..]);
            return string.IsNullOrWhiteSpace(valor) ? null : valor;
        }
        return null;
    }

    private static bool EsNinguno(string s) => string.IsNullOrWhiteSpace(s) || s.Equals("none", StringComparison.OrdinalIgnoreCase);
}
