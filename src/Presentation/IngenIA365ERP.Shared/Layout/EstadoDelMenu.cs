namespace IngenIA365ERP.Shared.Layout;

/// <summary>
/// 2026-12-02 (pedido del dueño): «Expandir todo» y «Colapsar todo» del clic derecho sobre el menú lateral. El menú crea una
/// instancia y la pasa en cascada; cada módulo (<see cref="NavMenuGroup"/>) y cada submenú (<see cref="NavMenuSubgroup"/>) la
/// escucha y se abre o se cierra a mano, igual que con su propio clic.
/// </summary>
public sealed class EstadoDelMenu
{
    /// <summary>true = expandir todo; false = colapsar todo.</summary>
    public event Action<bool>? TodoCambio;

    public void ExpandirTodo() => TodoCambio?.Invoke(true);

    public void ColapsarTodo() => TodoCambio?.Invoke(false);
}
