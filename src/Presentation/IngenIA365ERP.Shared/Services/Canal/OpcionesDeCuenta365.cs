using IngenIA365ERP.Shared.Components.Kit;

namespace IngenIA365ERP.Shared.Services.Canal;

// Feature 039 (T025, T026; contracts/opciones.md): lo que las pantallas de las opciones de Cuenta365 leen y mandan. Como en el resto del
// canal, los enums salen de la API como número y entran por nombre; las equivalencias viven en TiposDeOpcion y ZonasDeCuenta365.

/// <summary>Una opción en la pantalla de la empresa: <see cref="Missing"/> dice qué falta e <see cref="IsVisible"/>, si el asociado la ve hoy.</summary>
public sealed record OpcionDeEmpresaDto(string? Code, Guid? PublicId, int Kind, string Name, string? CustomName, string? DefaultName, string Icon,
    string? Description, string? Url, string? Content, bool IsEnabled, bool QuickAccess, bool IsAvailable, string? Missing, bool IsVisible);

/// <summary>Una opción como queda al guardar. La lista va entera y en el orden del menú.</summary>
public sealed record OpcionDeEmpresaRequest(string? Code, Guid? PublicId, string Kind, string? Name, string? Icon, string? Url, string? Content,
    bool IsEnabled, bool QuickAccess);

/// <summary>Una opción del catálogo y si la plataforma se la da a una cooperativa.</summary>
public sealed record DisponibilidadDeOpcionDto(string Code, string Name, string Description, bool IsAvailable, DateTime? ChangedAt, string? ChangedBy, string? Reason);

/// <summary>Un enlace, una página o una función de la plataforma en la zona pública o en la personal. Sólo la función lleva <see cref="Code"/>.</summary>
public sealed record OpcionDePlataformaDto(Guid PublicId, int Zone, int Kind, string Name, string Icon, string? Url, string? Content, int SortOrder, bool IsActive,
    string? Code = null);

public sealed record OpcionDePlataformaRequest(string Zone, string Kind, string Name, string Icon, string? Url, string? Content, int SortOrder, bool IsActive,
    string? Code = null);

/// <summary>Una versión publicada de un texto legal de la plataforma. No se edita: se publica otra.</summary>
public sealed record TextoLegalDePlataformaDto(int Kind, int Version, string Content, DateTime PublishedAt, string PublishedBy);

/// <summary>Los dos textos que acepta quien se registra gratis en Cuenta365. Mientras falte uno, el registro está cerrado.</summary>
public static class TextosDeLaPlataforma
{
    public const int MaximoDelContenido = 60_000;

    public static readonly IReadOnlyList<ValorDelCanal> Tipos = [.. EnumsDelCanal.TiposDeTextoLegal.Where(t => t.Nombre is "Terms" or "DataPolicy")];
}

/// <summary>
/// Las funciones de Cuenta365 que son de la plataforma y no de una empresa. La fuente es <c>OpcionesDeLaPlataforma</c> del dominio, que esta
/// biblioteca no puede referenciar; <c>LosIconosDeCuenta365SonLosMismos</c> compara las dos listas.
/// </summary>
public static class FuncionesDeLaPlataforma
{
    public static readonly IReadOnlyList<FuncionDeLaPlataforma> Todas =
    [
        new("finances", "Mis finanzas", "chart", "Ingresos, gastos, presupuestos y pagos que se repiten, que la persona anota por su cuenta. Ninguna empresa los ve."),
    ];

    public static FuncionDeLaPlataforma? Buscar(string? codigo) => Todas.FirstOrDefault(f => f.Codigo == codigo);
}

public sealed record FuncionDeLaPlataforma(string Codigo, string Nombre, string Icono, string Descripcion);

/// <summary>De dónde sale una opción: una función que trae la app, o un enlace o una página que alguien agregó.</summary>
public static class TiposDeOpcion
{
    public const int DelCatalogo = 1;
    public const int Enlace = 2;
    public const int Pagina = 3;

    public static readonly IReadOnlyList<ValorDelCanal> Todos =
    [
        new(DelCatalogo, "System", "De la app"),
        new(Enlace, "Link", "Enlace"),
        new(Pagina, "Page", "Página"),
    ];
}

/// <summary>Las dos zonas que administra la plataforma.</summary>
public static class ZonasDeCuenta365
{
    public static readonly IReadOnlyList<ValorDelCanal> Todas =
    [
        new(1, "Public", "Pública (sin ingresar)"),
        new(2, "Personal", "Personal (con la cuenta, sin elegir entidad)"),
    ];
}

/// <summary>
/// Los topes y los íconos que admite la API, para decir la falta en el campo antes de mandar (Principio VIII). La fuente es
/// <c>Domain/Platform/CatalogoDeOpciones.cs</c>, que esta biblioteca no puede referenciar; <c>LosIconosDeCuenta365SonLosMismos</c> compara
/// las dos listas y los dibujos de la app.
/// </summary>
public static class ReglasDeOpciones
{
    public const int MaximoDeAccesosRapidos = 4;
    public const int MaximoDelNombre = 40;
    public const int MaximoDeLaDireccion = 500;
    public const int MaximoDelContenido = 20_000;
    public const int MaximoDePropias = 20;

    public static readonly IReadOnlyList<OpcionDeLista<string?>> Iconos =
    [
        new("link", "Enlace"), new("info", "Información"), new("wallet", "Billetera"), new("card", "Tarjeta"), new("receipt", "Recibo"),
        new("document", "Documento"), new("coins", "Monedas"), new("car", "Vehículo"), new("phone", "Teléfono"), new("mail", "Correo"),
        new("chat", "Conversación"), new("calendar", "Calendario"), new("clock", "Horario"), new("map", "Ubicación"), new("building", "Sede"),
        new("people", "Personas"), new("news", "Noticias"), new("megaphone", "Anuncio"), new("gift", "Beneficio"), new("handshake", "Convenio"),
        new("heart", "Bienestar"), new("health", "Salud"), new("school", "Educación"), new("home", "Vivienda"), new("chart", "Finanzas"),
        new("vote", "Votación"), new("ticket", "Evento"), new("shield", "Seguro"), new("help", "Ayuda"), new("star", "Destacado"),
    ];

    public static string NombreDelIcono(string? icono) => Iconos.FirstOrDefault(i => i.Valor == icono)?.Texto ?? icono ?? "—";
}

/// <summary>Lo que se digita de una opción en su ficha, con la falta de cada campo. La usan la pantalla de la empresa y la del maestro.</summary>
public sealed class FichaDeOpcion
{
    public int Tipo { get; init; } = TiposDeOpcion.Enlace;

    /// <summary>El nombre del catálogo, que se usa si la empresa no escribe otro. Nulo en un enlace o una página.</summary>
    public string? NombreDelCatalogo { get; init; }

    public string? Nombre { get; set; }
    public string? Icono { get; set; }
    public string? Direccion { get; set; }
    public string? Contenido { get; set; }

    public string? ErrorDelNombre { get; private set; }
    public string? ErrorDelIcono { get; private set; }
    public string? ErrorDeLaDireccion { get; private set; }
    public string? ErrorDelContenido { get; private set; }

    /// <summary>Lo obligatorio y los formatos, antes de mandar. La API lo revisa otra vez.</summary>
    public bool Revisar()
    {
        ErrorDelNombre = Tipo != TiposDeOpcion.DelCatalogo && string.IsNullOrWhiteSpace(Nombre) ? "Escriba el nombre." : null;
        ErrorDelIcono = string.IsNullOrWhiteSpace(Icono) ? "Elija un ícono." : null;
        ErrorDeLaDireccion = Tipo == TiposDeOpcion.Enlace && !EsHttps(Direccion)
            ? "Escriba la dirección completa y con https (por ejemplo, https://www.ejemplo.com)." : null;
        ErrorDelContenido = Tipo == TiposDeOpcion.Pagina && string.IsNullOrWhiteSpace(Contenido) ? "Escriba el contenido de la página." : null;
        return ErrorDelNombre is null && ErrorDelIcono is null && ErrorDeLaDireccion is null && ErrorDelContenido is null;
    }

    private static bool EsHttps(string? direccion) =>
        direccion?.Trim() is { Length: > 0 and <= ReglasDeOpciones.MaximoDeLaDireccion } texto
        && Uri.TryCreate(texto, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host.Length > 0 && u.UserInfo.Length == 0;
}

/// <summary>Una opción de la lista que la empresa está arreglando. Los cambios quedan aquí hasta que se guarde la lista entera.</summary>
public sealed class OpcionEnEdicion
{
    public string? Codigo { get; init; }
    public Guid? PublicId { get; init; }
    public int Tipo { get; init; }
    public string? NombreDelCatalogo { get; init; }
    public string? Descripcion { get; init; }
    public bool Disponible { get; init; } = true;
    public string? Falta { get; init; }

    /// <summary>El nombre que puso la empresa; vacío en una del catálogo que usa el suyo.</summary>
    public string? NombrePropio { get; set; }

    public string Icono { get; set; } = "link";
    public string? Direccion { get; set; }
    public string? Contenido { get; set; }
    public bool Encendida { get; set; } = true;
    public bool AccesoRapido { get; set; }

    public string Nombre => string.IsNullOrWhiteSpace(NombrePropio) ? NombreDelCatalogo ?? "" : NombrePropio;

    public bool EsPropia => Tipo != TiposDeOpcion.DelCatalogo;

    public static OpcionEnEdicion Desde(OpcionDeEmpresaDto o) => new()
    {
        Codigo = o.Code, PublicId = o.PublicId, Tipo = o.Kind, NombreDelCatalogo = o.DefaultName, Descripcion = o.Description, Disponible = o.IsAvailable,
        Falta = o.Missing, NombrePropio = o.Kind == TiposDeOpcion.DelCatalogo ? o.CustomName : o.Name, Icono = o.Icon, Direccion = o.Url,
        Contenido = o.Content, Encendida = o.IsEnabled, AccesoRapido = o.QuickAccess,
    };

    public OpcionDeEmpresaRequest ParaGuardar() => new(Codigo, PublicId, EnumsDelCanal.Nombre(TiposDeOpcion.Todos, Tipo), Limpio(NombrePropio), Icono,
        Tipo == TiposDeOpcion.Enlace ? Limpio(Direccion) : null, Tipo == TiposDeOpcion.Pagina ? Limpio(Contenido) : null, Encendida, Encendida && AccesoRapido);

    /// <summary>Lo que el asociado ve hoy de esta opción, y si no la ve, por qué.</summary>
    public string EnLaApp =>
        !Encendida ? "No se muestra: está apagada"
        : !Disponible ? "No se muestra: no está en el plan de la empresa"
        : Falta is { Length: > 0 } falta ? $"No se muestra. {falta}"
        : "Se muestra";

    public bool SeMuestra => Encendida && Disponible && string.IsNullOrEmpty(Falta);

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}

/// <summary>
/// La lista de opciones de una empresa mientras se arregla (feature 039, FR-014, FR-017): se mueve, se enciende, se agrega y se quita aquí, y se
/// guarda de una vez, porque el orden y los accesos rápidos sólo tienen sentido juntos.
/// </summary>
public sealed class ListaDeOpciones
{
    private readonly List<OpcionEnEdicion> _opciones;
    private IReadOnlyList<OpcionDeEmpresaRequest> _guardadas;

    public ListaDeOpciones(IEnumerable<OpcionDeEmpresaDto>? opciones = null)
    {
        _opciones = [.. (opciones ?? []).Select(OpcionEnEdicion.Desde)];
        _guardadas = ParaGuardar();
    }

    public IReadOnlyList<OpcionEnEdicion> Opciones => _opciones;

    public bool HayCambios => !ParaGuardar().SequenceEqual(_guardadas);

    public int AccesosRapidos => _opciones.Count(o => o.Encendida && o.AccesoRapido);

    public bool CabeOtroAccesoRapido => AccesosRapidos < ReglasDeOpciones.MaximoDeAccesosRapidos;

    public bool CabeOtraPropia => _opciones.Count(o => o.EsPropia) < ReglasDeOpciones.MaximoDePropias;

    public int Puesto(OpcionEnEdicion opcion) => _opciones.IndexOf(opcion) + 1;

    public bool PuedeMover(OpcionEnEdicion? opcion, int pasos) =>
        opcion is not null && _opciones.IndexOf(opcion) is >= 0 and var i && i + pasos >= 0 && i + pasos < _opciones.Count;

    public void Mover(OpcionEnEdicion opcion, int pasos)
    {
        if (!PuedeMover(opcion, pasos)) return;
        var i = _opciones.IndexOf(opcion);
        _opciones.RemoveAt(i);
        _opciones.Insert(i + pasos, opcion);
    }

    /// <summary>Al apagarla deja también su puesto en la barra de abajo.</summary>
    public static void Alternar(OpcionEnEdicion opcion)
    {
        opcion.Encendida = !opcion.Encendida;
        if (!opcion.Encendida) opcion.AccesoRapido = false;
    }

    public void Agregar(OpcionEnEdicion opcion) => _opciones.Add(opcion);

    /// <summary>Sólo un enlace o una página: una opción de la app se apaga.</summary>
    public bool Quitar(OpcionEnEdicion opcion) => opcion.EsPropia && _opciones.Remove(opcion);

    public IReadOnlyList<OpcionDeEmpresaRequest> ParaGuardar() => [.. _opciones.Select(o => o.ParaGuardar())];
}
