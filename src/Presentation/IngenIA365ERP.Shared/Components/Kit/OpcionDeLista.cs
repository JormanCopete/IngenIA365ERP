namespace IngenIA365ERP.Shared.Components.Kit;

/// <summary>
/// Feature 036 (etapa 3, T319): una opción de <see cref="CampoLista{TItem, TValor}"/> cuando no hay una clase propia que mostrar: lo
/// que se guarda y lo que se lee.
/// </summary>
public sealed record OpcionDeLista<T>(T Valor, string Texto);
