using IngenIA365ERP.Shared.Models.Contabilidad;
using Microsoft.AspNetCore.Components.Web;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// La línea activa y las seleccionadas de un comprobante, como en Excel: clic, Shift+clic (rango), Ctrl+clic (suelta) y Shift+↑/↓ (extiende). Pieza de
/// <see cref="EstadoDeLasLineas"/> (feature 036, T435).
/// </summary>
public sealed class SeleccionDeLineas(IPantallaDeLineas pantalla, FocoDeLasLineas foco)
{
    private HashSet<Guid> _seleccion = [];
    private Guid? _ancla;
    private bool _porMouse;

    private List<LineaDeComprobanteModelo> Lineas => pantalla.Lineas;

    /// <summary>La posición de la línea activa, o -1.</summary>
    public int Indice { get; private set; } = -1;

    public bool HayActiva => Indice >= 0 && Indice < Lineas.Count;
    public LineaDeComprobanteModelo? Activa => HayActiva ? Lineas[Indice] : null;

    /// <summary>Cuántas líneas hay seleccionadas.</summary>
    public int Cuantas => _seleccion.Count(k => Lineas.Any(l => l.Clave == k));

    /// <summary>Las claves de las seleccionadas, en el orden de la grilla.</summary>
    public List<Guid> Claves => Lineas.Where(l => _seleccion.Contains(l.Clave)).Select(l => l.Clave).ToList();

    public string ClaseDeFila(int i, LineaDeComprobanteModelo l) =>
        string.Join(' ', new[] { i == Indice ? "linea-activa" : null, _seleccion.Contains(l.Clave) && _seleccion.Count > 1 ? "linea-seleccionada" : null }.Where(x => x is not null));

    public void Marcar(int i)
    {
        Indice = i;
        if (i >= 0 && i < Lineas.Count) { _seleccion = [Lineas[i].Clave]; _ancla = Lineas[i].Clave; }
    }

    /// <summary>Tras quitar líneas no queda nada seleccionado; sin líneas, tampoco hay activa.</summary>
    public void Vaciar()
    {
        _seleccion = [];
        if (Lineas.Count == 0) Indice = -1;
    }

    public void AlPresionar(MouseEventArgs e, int i)
    {
        if (e.Button != 0) return;
        var clave = Lineas[i].Clave;
        if (e.ShiftKey && _ancla is { } ancla && Lineas.FindIndex(l => l.Clave == ancla) is var j and >= 0)
        {
            _seleccion = Lineas.Skip(Math.Min(i, j)).Take(Math.Abs(i - j) + 1).Select(l => l.Clave).ToHashSet();
        }
        else if (e.CtrlKey || e.MetaKey)
        {
            if (!_seleccion.Remove(clave)) _seleccion.Add(clave);
            _ancla = clave;
        }
        else
        {
            _seleccion = [clave];
            _ancla = clave;
        }
        Indice = i;
        _porMouse = true;
    }

    public void AlEnfocar(int i)
    {
        Indice = i;
        if (_porMouse) { _porMouse = false; return; }
        if (i < Lineas.Count && !_seleccion.Contains(Lineas[i].Clave)) Marcar(i);
    }

    public void AlternarTodas()
    {
        if (pantalla.SoloLectura) return;
        _seleccion = _seleccion.Count == Lineas.Count && Lineas.Count > 0 ? [] : Lineas.Select(l => l.Clave).ToHashSet();
    }

    /// <summary>Shift+↑/↓ extiende la selección a la línea de arriba o de abajo y lleva el cursor al mismo campo de esa línea.</summary>
    public void AlTeclear(KeyboardEventArgs e, string campo)
    {
        if (pantalla.SoloLectura || !e.ShiftKey || e.CtrlKey || e.AltKey) return;
        if (e.Key == "ArrowDown") Extender(1, campo);
        else if (e.Key == "ArrowUp") Extender(-1, campo);
    }

    private void Extender(int paso, string campo)
    {
        if (!HayActiva) return;
        var destino = Math.Clamp(Indice + paso, 0, Lineas.Count - 1);
        if (destino == Indice) return;
        var ancla = _ancla is { } a && Lineas.FindIndex(l => l.Clave == a) is var j and >= 0 ? j : Indice;
        _seleccion = Lineas.Skip(Math.Min(ancla, destino)).Take(Math.Abs(ancla - destino) + 1).Select(l => l.Clave).ToHashSet();
        _ancla = Lineas[ancla].Clave;
        Indice = destino;
        _porMouse = true; // el foco que llega no deshace la selección
        foco.AlCampo(destino, campo == "Amount" ? "Debit" : campo);
    }
}
