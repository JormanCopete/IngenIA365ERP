namespace IngenIA365ERP.Shared.Components.Kit;

/// <summary>
/// Feature 036 (etapa 3, T319): una opción de <see cref="CampoLista{TItem, TValor}"/> cuando no hay una clase propia que mostrar: lo
/// que se guarda y lo que se lee. <paramref name="Deshabilitada"/>: se ve y no se elige, si la lista dice <c>DeshabilitadaDe</c> (T426).
/// </summary>
public sealed record OpcionDeLista<T>(T Valor, string Texto, bool Deshabilitada = false);
