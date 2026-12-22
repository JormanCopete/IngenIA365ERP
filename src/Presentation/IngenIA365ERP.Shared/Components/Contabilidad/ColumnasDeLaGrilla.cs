using IngenIA365ERP.Shared.Services.Contabilidad;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// Las columnas opcionales que se dibujan en las líneas del comprobante (2026-12-21). Se compara por valor: una línea del kit sabe así que no tiene que
/// volver a dibujarse. Cuenta, débito y crédito van siempre.
/// </summary>
public sealed record ColumnasDeLaGrilla(bool Tercero = true, bool Cruce = true, bool Centro = true, bool Sucursal = true, bool Base = true,
    string Detalle = VistaDeDigitacion.DetalleEnLinea)
{
    public static readonly ColumnasDeLaGrilla Todas = new();

    public static ColumnasDeLaGrilla De(IReadOnlySet<string> visibles, string detalle) => new(visibles.Contains(VistaDeDigitacion.Tercero),
        visibles.Contains(VistaDeDigitacion.Cruce), visibles.Contains(VistaDeDigitacion.Centro), visibles.Contains(VistaDeDigitacion.Sucursal),
        visibles.Contains(VistaDeDigitacion.Base), detalle);

    public bool DetalleEnLinea => Detalle == VistaDeDigitacion.DetalleEnLinea;
    public bool ConDetalle => Detalle != VistaDeDigitacion.DetalleOculto;

    /// <summary>Con el número, la cuenta, los dos valores y los botones de la línea.</summary>
    public int Cuantas => 5 + new[] { Tercero, Cruce, Centro, Sucursal, Base, ConDetalle }.Count(v => v);

    /// <summary>De débito en adelante: lo que ocupa «Quedaría» en la fila de saldos.</summary>
    public int DesdeElDebito => 3 + new[] { Base, ConDetalle }.Count(v => v);
}
