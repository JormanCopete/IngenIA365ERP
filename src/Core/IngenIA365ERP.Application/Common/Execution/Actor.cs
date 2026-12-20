using IngenIA365ERP.Domain.Enums.Integration;

namespace IngenIA365ERP.Application.Common.Execution;

/// <summary>
/// Quién hace la operación en curso (feature 012, T6; decisiones-transversales §2.16). Lo devuelve
/// <see cref="Interfaces.Security.IActorActual"/>: en una petición, la persona resuelta en
/// <c>SEC_Users</c>; en segundo plano, el actor que fijó <see cref="ContextoAmbiental"/>.
///
/// <para>
/// <see cref="UserId"/> es <c>SEC_Users.Id</c> de la cooperativa, <b>nunca</b> el entero del token
/// (<c>ICurrentUserService.UserId</c>) ni el correo: la segregación de funciones y las aprobaciones
/// comparan esto (<c>LaSegregacionNoUsaUserIdDelToken</c>). El proceso automático no tiene fila en
/// <c>SEC_Users</c> y no se le crea un usuario técnico.
/// </para>
/// </summary>
/// <param name="Kind">Persona o proceso.</param>
/// <param name="UserId"><c>SEC_Users.Id</c> (interno); nulo para el proceso o si no se resolvió.</param>
/// <param name="UserPublicId"><c>SEC_Users.PublicId</c>.</param>
/// <param name="CentralUserId">La identidad central (<c>sub</c> del token).</param>
/// <param name="Name">Nombre a mostrar y a firmar en la auditoría.</param>
/// <param name="Email">Correo de la persona; nulo para el proceso.</param>
/// <param name="Channel">Por dónde entró la operación.</param>
/// <param name="Origin">Qué la originó: el endpoint en una petición; <c>Mensaje:{id}</c>, <c>Lote:{número}</c> o <c>Tarea:{nombre}</c> en segundo plano.</param>
/// <param name="Ip">IP de la petición; nula en segundo plano.</param>
/// <param name="Reason">Motivo declarado de la operación, si lo hay.</param>
public sealed record Actor(
    ActorKind Kind,
    int? UserId,
    Guid? UserPublicId,
    Guid? CentralUserId,
    string Name,
    string? Email,
    ExecutionChannel Channel,
    string Origin,
    string? Ip,
    string? Reason)
{
    /// <summary>El nombre con el que el proceso automático firma lo que hace.</summary>
    public const string NombreDelProceso = "Proceso de integración";

    private static readonly string[] PrefijosDeOrigen = ["Mensaje:", "Lote:", "Tarea:"];

    public bool EsProceso => Kind == ActorKind.Process;

    /// <summary>El usuario de ingreso (<c>SEC_Users.Username</c>: el correo o el derivado del documento); nulo si no se resolvió.</summary>
    public string? Usuario { get; init; }

    /// <summary>
    /// Lo que se <b>guarda</b> de quien hizo algo (decisión del dueño del 2026-12-20): toda columna de «quién» —creado por, registró, anuló,
    /// el cajero…— lleva esto y nunca <see cref="Name"/>. De una persona es su correo; sin correo, su usuario (el del documento). Del proceso
    /// y del asociado por el canal, su nombre de firma. Cómo se muestra lo decide la cooperativa (<c>UsuarioEnImpresos</c>), y los filtros
    /// buscan por el correo o el documento del usuario (<c>ClavesDeUsuario</c>). <see cref="Name"/> queda para el texto que se lee (la auditoría
    /// «en nombre de», los avisos). Hasta esa fecha unos cuarenta sitios guardaban el nombre y el auxiliar por usuario partía a cada persona en dos.
    /// </summary>
    public string Clave => Kind == ActorKind.Person
        ? (!string.IsNullOrWhiteSpace(Email) ? Email.Trim() : !string.IsNullOrWhiteSpace(Usuario) ? Usuario.Trim() : Name)
        : Name;

    /// <summary>Feature 021: el asociado que actúa por el canal digital.</summary>
    public bool EsAsociado => Kind == ActorKind.Member;

    /// <summary>Feature 021: la persona (<c>COR_People.PublicId</c>) del asociado que actúa por el canal; nula en los demás actores.</summary>
    public Guid? MemberPublicId { get; init; }

    /// <summary>El nombre con el que firma el asociado que opera por el canal digital.</summary>
    public const string NombreDelAsociadoPorCanal = "Asociado (canal digital)";

    /// <summary>El nombre con el que firma el servicio del canal cuando no actúa por una persona (listados, arrastres).</summary>
    public const string NombreDelServicioDelCanal = "Servicio del canal digital";

    /// <summary>
    /// Feature 021 (research R3; enmienda de FR-174 de la 015): el asociado que pagó u opera en línea por el canal digital,
    /// a su propio nombre. Sólo lo construye el resolvedor del actor de la API para peticiones autenticadas con el esquema
    /// de servicio del canal; ningún handler lo fabrica (<c>CanalServicioTests</c>).
    /// </summary>
    /// <param name="personPublicId">La persona del asociado en la cooperativa.</param>
    /// <param name="origen">El endpoint de la petición.</param>
    /// <param name="ip">La IP del asociado que reenvía el canal.</param>
    public static Actor AsociadoPorCanal(Guid personPublicId, string origen, string? ip)
    {
        if (personPublicId == Guid.Empty) throw new ArgumentException("El asociado del canal necesita su persona.", nameof(personPublicId));
        return new Actor(ActorKind.Member, null, null, null, NombreDelAsociadoPorCanal, null, ExecutionChannel.Channel, origen, ip, null)
        {
            MemberPublicId = personPublicId,
        };
    }

    /// <summary>
    /// Feature 021: el servicio del canal cuando la petición no es de una persona (directorio de cooperativas, cambios de
    /// habilitación). Firma como proceso del canal digital.
    /// </summary>
    public static Actor ServicioDelCanal(string origen) =>
        new(ActorKind.Process, null, null, null, NombreDelServicioDelCanal, null, ExecutionChannel.Channel, origen, null, null);

    /// <summary>
    /// El actor del proceso automático: <c>Kind = Process</c>, «Proceso de integración», sin IP,
    /// canal <c>Process</c>. Los lotes manuales, reprocesos y envíos posteriores NO usan esto:
    /// corren con la persona que los ordenó, capturada en la orden.
    /// </summary>
    /// <param name="origen"><c>Mensaje:{id}</c>, <c>Lote:{número}</c> o <c>Tarea:{nombre}</c>.</param>
    /// <exception cref="ArgumentException">Si el origen no dice de qué mensaje, lote o tarea se trata.</exception>
    public static Actor ProcesoDeIntegracion(string origen)
    {
        ValidarOrigenDeProceso(origen);
        return new Actor(ActorKind.Process, null, null, null, NombreDelProceso, null, ExecutionChannel.Process, origen, null, null);
    }

    public static string OrigenDeMensaje(long mensajeId) => $"Mensaje:{mensajeId}";

    /// <summary>
    /// El origen de una unidad que el despachador procesa (feature 012, T527): el <c>PublicId</c> de su primer mensaje. El
    /// despachador sólo conoce los <c>PublicId</c> (el <c>Id</c> interno no sale del módulo, Principio VI). (nuevo)
    /// </summary>
    public static string OrigenDeMensaje(Guid mensajePublicId) => $"Mensaje:{mensajePublicId:D}";

    public static string OrigenDeLote(string numero) => $"Lote:{numero}";

    public static string OrigenDeTarea(string nombre) => $"Tarea:{nombre}";

    /// <summary>
    /// Un origen de segundo plano dice de qué se trata: sin eso, la auditoría de un proceso no se
    /// puede rastrear hasta el mensaje, el lote o la tarea que la produjo.
    /// </summary>
    /// <exception cref="ArgumentException">Si no empieza por <c>Mensaje:</c>, <c>Lote:</c> o <c>Tarea:</c> seguido de algo.</exception>
    public static void ValidarOrigenDeProceso(string origen)
    {
        var valido = !string.IsNullOrWhiteSpace(origen) && PrefijosDeOrigen.Any(p =>
            origen.StartsWith(p, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(origen[p.Length..]));
        if (!valido)
        {
            throw new ArgumentException(
                $"El origen de un proceso en segundo plano es «Mensaje:{{id}}», «Lote:{{número}}» o «Tarea:{{nombre}}»; llegó «{origen}».",
                nameof(origen));
        }
    }
}
