namespace IngenIA365ERP.Domain.Platform;

/// <summary>
/// Las opciones de Cuenta365 —la app y la web del asociado— que una empresa puede ofrecer (feature 039, D1; FR-013). Es un catálogo
/// fijo en código, como <see cref="ModulosHabilitables"/>: una opción necesita una pantalla y rutas que la atiendan, así que agregarla
/// es una versión nueva; ponerla a disposición y encenderla son datos. «Mi perfil», «Cambiar de entidad» y «Salir» no son opciones:
/// siempre están.
/// </summary>
public static class CatalogoDeOpciones
{
    public const string Productos = "products";
    public const string Pagar = "pay";
    public const string Pagos = "payments";
    public const string Documentos = "documents";
    public const string Credito = "credit";
    public const string ServiciosDelVehiculo = "vehicle-services";

    /// <summary>Cuántas opciones caben en la barra de abajo de la app.</summary>
    public const int MaximoDeAccesosRapidos = 4;

    /// <summary>
    /// En el orden de menú de quien no ha configurado nada. Las seis que el canal ya daba nacen disponibles y encendidas (FR-021); una
    /// opción nueva nace sin disponibilidad, y la plataforma la da empresa por empresa.
    /// </summary>
    public static IReadOnlyList<OpcionDelCatalogo> Todas { get; } =
    [
        new(Productos, "Mis productos", "wallet", "Créditos, aportes y ahorros con su saldo y lo que está por pagar.", true, true, true),
        new(Pagar, "Pagar en línea", "card", "Pago de los productos por la pasarela de la empresa.", true, true, true),
        new(Pagos, "Mis pagos", "receipt", "Los pagos hechos desde la app y sus comprobantes.", true, true, true),
        new(Documentos, "Extractos y certificados", "document", "Los documentos que la empresa publica, en PDF.", true, true, true),
        new(Credito, "Solicitar un crédito", "coins", "Simulación y solicitud, que la oficina revisa.", true, true, false),
        new(ServiciosDelVehiculo, "Pagar servicios del vehículo", "car", "Los servicios por vehículo que la empresa cobra en línea.", true, true, false),
    ];

    private static readonly Dictionary<string, OpcionDelCatalogo> PorCodigo = Todas.ToDictionary(o => o.Codigo, StringComparer.Ordinal);

    /// <summary>La opción con ese código, o nulo si no está en el catálogo.</summary>
    public static OpcionDelCatalogo? Buscar(string? codigo) =>
        string.IsNullOrWhiteSpace(codigo) ? null : PorCodigo.GetValueOrDefault(codigo.Trim());
}

/// <summary>
/// Las funciones de Cuenta365 que son de la plataforma y no de una empresa (feature 039, M2; research R17). El maestro las agrega a una zona
/// como agrega un enlace: en la personal quedan encendidas para todos y en la pública se anuncian. Sin la fila de la zona personal el canal
/// niega sus rutas.
/// </summary>
public static class OpcionesDeLaPlataforma
{
    public const string Finanzas = "finances";

    public static IReadOnlyList<OpcionDeLaPlataforma> Todas { get; } =
    [
        new(Finanzas, "Mis finanzas", "chart", "Ingresos, gastos, presupuestos y pagos que se repiten, que la persona anota por su cuenta. Ninguna empresa los ve."),
    ];

    public static OpcionDeLaPlataforma? Buscar(string? codigo) => Todas.FirstOrDefault(o => string.Equals(o.Codigo, codigo, StringComparison.Ordinal));
}

/// <param name="Codigo">El que viaja a la app; no cambia nunca.</param>
/// <param name="Nombre">El que se propone al agregarla; el maestro puede poner otro.</param>
/// <param name="Icono">Uno de <see cref="IconosDeOpciones"/>.</param>
/// <param name="Descripcion">Lo que lee el maestro.</param>
public sealed record OpcionDeLaPlataforma(string Codigo, string Nombre, string Icono, string Descripcion);

/// <param name="Codigo">El que viaja a la app y se guarda; no cambia nunca.</param>
/// <param name="Nombre">El que se ve mientras la empresa no ponga otro.</param>
/// <param name="Icono">Uno de <see cref="IconosDeOpciones"/>.</param>
/// <param name="Descripcion">Lo que lee quien la administra.</param>
/// <param name="NaceDisponible">Sin decisión de la plataforma, ¿la empresa la puede encender?</param>
/// <param name="NaceEncendida">Sin decisión de la empresa, ¿se muestra?</param>
/// <param name="NaceEnAccesoRapido">Sin decisión de la empresa, ¿va en la barra de abajo?</param>
public sealed record OpcionDelCatalogo(string Codigo, string Nombre, string Icono, string Descripcion, bool NaceDisponible, bool NaceEncendida,
    bool NaceEnAccesoRapido);

/// <summary>
/// Los íconos que la app sabe dibujar. Es una lista cerrada: un ícono que la app no trae saldría en blanco. La web los dibuja en
/// <c>canal/web/src/opciones/iconos.tsx</c>, con los mismos nombres.
/// </summary>
public static class IconosDeOpciones
{
    public static IReadOnlyList<(string Codigo, string Nombre)> Todos { get; } =
    [
        ("link", "Enlace"), ("info", "Información"), ("wallet", "Billetera"), ("card", "Tarjeta"), ("receipt", "Recibo"),
        ("document", "Documento"), ("coins", "Monedas"), ("car", "Vehículo"), ("phone", "Teléfono"), ("mail", "Correo"),
        ("chat", "Conversación"), ("calendar", "Calendario"), ("clock", "Horario"), ("map", "Ubicación"), ("building", "Sede"),
        ("people", "Personas"), ("news", "Noticias"), ("megaphone", "Anuncio"), ("gift", "Beneficio"), ("handshake", "Convenio"),
        ("heart", "Bienestar"), ("health", "Salud"), ("school", "Educación"), ("home", "Vivienda"), ("chart", "Finanzas"),
        ("vote", "Votación"), ("ticket", "Evento"), ("shield", "Seguro"), ("help", "Ayuda"), ("star", "Destacado"),
    ];

    private static readonly HashSet<string> Codigos = [.. Todos.Select(i => i.Codigo)];

    public static bool Existe(string? icono) => icono is not null && Codigos.Contains(icono);
}

/// <summary>Las reglas de una opción propia: el enlace o la página que la empresa o la plataforma agregan sin una versión nueva (FR-017).</summary>
public static class OpcionPropia
{
    public const int MaximoDelNombre = 40;
    public const int MaximoDelEnlace = 500;
    public const int MaximoDelContenido = 20_000;

    /// <summary>Cuántas puede tener una empresa, o la plataforma en cada zona.</summary>
    public const int MaximoPorLista = 20;

    /// <summary>
    /// Sólo https, absoluta y sin usuario ni clave. Un <c>javascript:</c> o un <c>https://banco.com@otro.com</c> llevarían a la persona a
    /// donde no cree que va.
    /// </summary>
    public static bool EnlaceValido(string? enlace) =>
        enlace is { Length: > 0 and <= MaximoDelEnlace }
        && Uri.TryCreate(enlace, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host.Length > 0
        && uri.UserInfo.Length == 0;

    /// <summary>El código con que viaja a la app: así no choca con uno del catálogo.</summary>
    public static string Codigo(Guid publicId) => $"c-{publicId:D}";
}
