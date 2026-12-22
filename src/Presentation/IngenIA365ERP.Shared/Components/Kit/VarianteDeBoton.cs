namespace IngenIA365ERP.Shared.Components.Kit;

/// <summary>
/// Feature 036 (etapa 3, T321): las cuatro variantes de botón del estándar (contracts/estandar.md, «Medidas fijas»). Un botón principal
/// por zona: es el que Enter alcanza en el último campo (teclado.js busca <c>e-primary</c>).
/// </summary>
public enum VarianteDeBoton
{
    /// <summary>La acción principal de la zona (<c>e-primary</c>).</summary>
    Principal,

    /// <summary>Las demás acciones (<c>e-outline</c>). Es la de por defecto.</summary>
    Secundario,

    /// <summary>Anular, borrar, rechazar (<c>e-danger</c>).</summary>
    Peligro,

    /// <summary>Acciones de una fila o de poco peso (<c>e-flat</c>).</summary>
    Plano,
}
