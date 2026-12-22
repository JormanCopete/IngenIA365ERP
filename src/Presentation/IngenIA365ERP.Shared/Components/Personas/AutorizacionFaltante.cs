using IngenIA365ERP.Shared.Services.Inventario;

namespace IngenIA365ERP.Shared.Components.Personas;

/// <summary>De quién falta la autorización, según el error del servidor (feature 039). (nuevo)</summary>
public static class AutorizacionFaltante
{
    public const string Codigo = "Lending.Authorization.Missing";

    /// <summary>La persona sin autorización de una operación rechazada por eso; nula con cualquier otro resultado.</summary>
    public static Guid? De<T>(ResultadoDeInventario<T> r) => !r.IsSuccess && r.ErrorCode == Codigo ? r.Dato<Guid?>("personPublicId") : null;
}
