using System.Text.Json;
using IngenIA365ERP.Shared.Components.Personas;
using IngenIA365ERP.Shared.Services.Core;

namespace IngenIA365ERP.Shared.Models.Personas;

/// <summary>
/// La persona dentro de una ficha de rol —Asociados, Empleados, Vendedores— (feature 029). Decide si los datos de la persona se pueden
/// digitar ahí mismo, qué cambió desde que se abrió la ficha y qué corrección viaja con el rol al guardar. Las tres fichas la comparten
/// para comportarse igual que Personas.
/// </summary>
public sealed class PersonaEnFicha
{
    /// <summary>El permiso que deja corregir la persona desde una ficha de rol.</summary>
    public const string PermisoDeEditar = "Core.People.Update";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _huellaOriginal;

    private PersonaEnFicha(PersonaFormularioModelo modelo, bool nueva, bool puedeEditar, string? version)
    {
        Modelo = modelo;
        Nueva = nueva;
        PuedeEditar = puedeEditar;
        Version = version;
        _huellaOriginal = Huella(modelo);
    }

    public PersonaFormularioModelo Modelo { get; }

    /// <summary>La persona todavía no existe: se registra con el rol.</summary>
    public bool Nueva { get; }

    /// <summary>Quien abrió la ficha tiene <see cref="PermisoDeEditar"/>.</summary>
    public bool PuedeEditar { get; }

    /// <summary>La versión de la persona que se leyó (FR-010).</summary>
    public string? Version { get; }

    /// <summary>¿Se pueden digitar los datos de la persona? Siempre en un alta con persona nueva; con persona existente, con el permiso.</summary>
    public bool Editable => Nueva || PuedeEditar;

    /// <summary>Con persona existente y sin permiso, la ficha lo dice en vez de bloquear en silencio (FR-005).</summary>
    public bool SoloLecturaPorPermiso => !Nueva && !PuedeEditar;

    /// <summary>¿Cambió algún dato de la persona desde que se abrió la ficha?</summary>
    public bool Cambio => !Nueva && Huella(Modelo) != _huellaOriginal;

    public static PersonaEnFicha DeNueva(string? documento = null) =>
        new(PersonaFormularioModelo.Nuevo(documento), nueva: true, puedeEditar: true, version: null);

    public static PersonaEnFicha DeExistente(PersonaDto persona, bool puedeEditar) =>
        new(PersonaFormularioModelo.DesdeDto(persona), nueva: false, puedeEditar, persona.Version);

    /// <summary>Una ficha vacía, antes de abrir ninguna.</summary>
    public static PersonaEnFicha Vacia() => DeNueva();

    /// <summary>
    /// La corrección que viaja con el rol: sólo si la persona ya existe, se puede editar y algo cambió (FR-004). Sin cambios, nula: el
    /// servidor no toca la persona.
    /// </summary>
    public CorreccionDePersonaDto? Correccion() =>
        !Nueva && PuedeEditar && Cambio ? new CorreccionDePersonaDto(Modelo.AInput(), Version) : null;

    /// <summary>Los avisos de validación de la persona que hay que mirar antes de guardar: en el alta, o si se corrigió algo.</summary>
    public IReadOnlyList<string> Validar() => Nueva || Correccion() is not null ? Modelo.Validar() : [];

    /// <summary>Los otros roles de la persona, en palabras («empleado», «vendedor»), sin el de la ficha (FR-011).</summary>
    public IReadOnlyList<string> OtrosRoles(RolDeFicha rolDeLaFicha)
    {
        if (Nueva) return [];
        var roles = new List<string>();
        if (Modelo.EsAsociado && rolDeLaFicha != RolDeFicha.Asociado) roles.Add("asociado");
        if (Modelo.EsEmpleado && rolDeLaFicha != RolDeFicha.Empleado) roles.Add("empleado");
        if (Modelo.EsVendedor && rolDeLaFicha != RolDeFicha.Vendedor) roles.Add("vendedor");
        return roles;
    }

    /// <summary>
    /// La sección de persona donde está el error que devolvió el servidor, para llevar la ficha a esa pestaña (FR-009). Nula si el error
    /// no es de la persona (es del rol, o general).
    /// </summary>
    public static SeccionDePersona? SeccionDelError(string? codigo, string? mensaje)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return null;
        if (codigo == "Person.CityNotFound") return SeccionDePersona.Contacto;
        if (codigo.StartsWith("Person.", StringComparison.Ordinal)
            && codigo is not ("Person.ChangedMeanwhile" or "Person.UpdateNotAllowed" or "Person.NotFound"))
            return SeccionDePersona.Identificacion;
        if (!codigo.StartsWith("Validation.", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(mensaje)) return null;

        var m = mensaje.ToLowerInvariant();
        if (Contiene(m, "correo", "teléfono", "telefono", "celular", "dirección", "direccion", "ciudad")) return SeccionDePersona.Contacto;
        if (Contiene(m, "nacimiento", "género", "genero", "estado civil", "escolaridad", "nivel educativo")) return SeccionDePersona.Demografia;
        if (Contiene(m, "ciiu", "tribut", "retención", "retencion")) return SeccionDePersona.DatosTributarios;
        if (Contiene(m, "documento", "nombre", "apellido", "razón social", "razon social", "dígito", "digito", "expedición", "expedicion"))
            return SeccionDePersona.Identificacion;
        return null;
    }

    private static bool Contiene(string texto, params string[] claves) => claves.Any(texto.Contains);

    private static string Huella(PersonaFormularioModelo modelo) => JsonSerializer.Serialize(modelo.AInput(), Json);
}

/// <summary>El rol de la ficha que contiene a la persona.</summary>
public enum RolDeFicha
{
    Asociado,
    Empleado,
    Vendedor,
}
