using IngenIA365ERP.Shared.Services.Contabilidad;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>Un renglón de la franja de avisos (2026-12-21): a qué línea (0 = al comprobante) y campo lleva, y qué dice.</summary>
public sealed record AvisoDelComprobante(int Linea, string Campo, string Texto, bool Bloquea)
{
    public string Lugar => Linea == 0 ? "Comprobante" : AyudaDelComprobante.Columna(Campo) is { } columna ? $"Línea {Linea} · {columna}" : $"Línea {Linea}";
}
