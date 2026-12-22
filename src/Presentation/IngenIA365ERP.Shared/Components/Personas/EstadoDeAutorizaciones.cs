using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Adjuntos;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Security;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Personas;

/// <summary>Lo que el titular decidió, dicho por quien lo atiende. Arranca en <see cref="Ninguna"/>: autorizar es un acto explícito.</summary>
public enum EleccionDeAutorizacion
{
    Ninguna = 0,
    Todas = 1,
    SoloTratamiento = 2,
    Omitir = 3,
}

/// <summary>
/// La lógica de «Autorizaciones» (feature 039): el estado por finalidad de una persona, la elección (todo, sólo el tratamiento de datos u omitir por ahora),
/// el soporte firmado y el registro. La dibuja <c>AutorizacionesDelTitular.razor</c> en la sección del registro del asociado y en
/// <c>DialogoDeAutorizaciones.razor</c>, que se abre donde haga falta. Las reglas de qué exige soporte son del servidor (<c>AutorizacionGeneral</c>).
///
/// <para>
/// Una persona <b>nueva</b> se autoriza en dos partes: la decisión viaja con el alta (<see cref="ParaElAlta"/>, en la misma transacción) y el soporte, que
/// exige que la persona exista, se sube después con <see cref="RegistrarAsync"/>; si esa segunda parte falla, el alta ya quedó y se completa luego. (nuevo)
/// </para>
/// </summary>
public sealed class EstadoDeAutorizaciones(ConfiguracionDeCarteraClient configuracion, PersonasClient personas, AdjuntosClient adjuntos,
    PermisosDelUsuario permisos, INotificationService notification)
{
    public const string PermisoDeRegistrar = "Compliance.HabeasData.RecordConsent";
    public const string PermisoDeVer = "Compliance.HabeasData.ViewHistory";

    /// <summary>El dueño del soporte en el servidor (<c>AdjuntosDeModulo.AutorizacionDeDatos</c>): la persona.</summary>
    public const string DuenoDelSoporte = "DataAuthorization";

    public const string AQuienPedirselo = "Pídaselo a quien tenga el permiso «Registrar consentimiento de un titular» en su cooperativa.";

    private const int TratamientoGeneral = 1;

    private readonly AutorizacionDeLaPersonaNueva _nueva = new(personas, notification);
    private ClaveDeOperacion _clave = new();
    private EleccionDeAutorizacion _eleccion;
    private Guid? _soporteSubido;

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardado { get; } = new();

    /// <summary>La persona todavía no existe: la decisión viaja con su alta.</summary>
    public bool EsNueva { get; private set; }

    public Guid? Persona { get; private set; }

    /// <summary>El estado por finalidad; nulo con una persona nueva o si no se pudo leer.</summary>
    public EstadoDeAutorizacionesDto? Estado { get; private set; }

    public bool PuedeRegistrar { get; private set; }

    public bool PuedeVer { get; private set; }

    /// <summary>La política o el estado no se pudieron leer.</summary>
    public bool Fallo { get; private set; }

    public string? Error { get; set; }

    public ArchivoElegido? Soporte { get; private set; }

    public EleccionDeAutorizacion Eleccion
    {
        get => _eleccion;
        set
        {
            if (_eleccion == value) return;
            _eleccion = value;
            _clave = new ClaveDeOperacion();
        }
    }

    /// <summary>La elección como texto, para los botones de opción.</summary>
    public string? Opcion
    {
        get => _eleccion == EleccionDeAutorizacion.Ninguna ? null : _eleccion.ToString();
        set => Eleccion = Enum.TryParse<EleccionDeAutorizacion>(value, out var e) ? e : EleccionDeAutorizacion.Ninguna;
    }

    public string? TituloDeLaPolitica => EsNueva ? _nueva.Politica?.Title : Estado?.Policy?.Title;
    public string? TextoDeLaPolitica => EsNueva ? _nueva.Politica?.Text : Estado?.Policy?.Text;
    public int? VersionDeLaPolitica => EsNueva ? _nueva.Politica?.Version : Estado?.Policy?.Version;

    /// <summary>Se leyó y la cooperativa no tiene publicada la política del tratamiento de datos.</summary>
    public bool SinPolitica => !Fallo && (EsNueva ? _nueva is { Cargada: true, Politica: null } : Estado is { Policy: null });

    /// <summary>Se puede decir qué autoriza el titular (hay política que mostrarle y permiso para registrarlo).</summary>
    public bool PuedeElegir => !Fallo && VersionDeLaPolitica is not null && (EsNueva || PuedeRegistrar);

    /// <summary>El soporte lo sube quien puede registrar autorizaciones.</summary>
    public bool PuedeAdjuntar => Autoriza && PuedeElegir && PuedeRegistrar;

    /// <summary>El tratamiento general está vigente: no hay nada que exigir.</summary>
    public bool TratamientoVigente => DeTratamiento?.Status == "Active";

    /// <summary>La cooperativa exige el soporte también para el tratamiento general (<c>Autorizaciones.ExigenEvidencia</c>).</summary>
    public bool ExigeSoporte => DeTratamiento?.RequiresEvidence == true;

    /// <summary>Autoriza algo (todo o sólo el tratamiento).</summary>
    public bool Autoriza => Eleccion is EleccionDeAutorizacion.Todas or EleccionDeAutorizacion.SoloTratamiento;

    private EstadoDeFinalidadDto? DeTratamiento => Estado?.Items.FirstOrDefault(i => i.Purpose == TratamientoGeneral);

    // ------------------------------------------------------------------------------------------------------------ abrir --

    /// <summary>Una persona que todavía no existe: lee la política que se le muestra al titular.</summary>
    public async Task AbrirNuevaAsync()
    {
        using var carga = Carga.Iniciar();
        await LimpiarAsync();
        EsNueva = true;
        await LeerPermisosAsync();
        await _nueva.CargarAsync();
        Fallo = _nueva.Fallo;
    }

    /// <summary>Una persona que ya existe: lee qué tiene y qué le falta.</summary>
    public async Task AbrirAsync(Guid persona)
    {
        using var carga = Carga.Iniciar();
        await LimpiarAsync();
        Persona = persona;
        await LeerPermisosAsync();
        if (PuedeVer) await LeerEstadoAsync();
    }

    public async Task ReintentarAsync()
    {
        if (EsNueva) await AbrirNuevaAsync();
        else if (Persona is { } persona) await AbrirAsync(persona);
    }

    private async Task LeerPermisosAsync()
    {
        PuedeRegistrar = await permisos.TieneAsync(PermisoDeRegistrar);
        PuedeVer = PuedeRegistrar || await permisos.TieneAsync(PermisoDeVer);
    }

    private async Task LeerEstadoAsync()
    {
        if (Persona is not { } persona) return;
        var r = await configuracion.EstadoDeAutorizacionesAsync(persona);
        Fallo = !r.IsSuccess || r.Value is null;
        Estado = r.Value;
        if (Fallo) Error = r.ErrorMessage ?? "No se pudieron leer las autorizaciones del titular.";
    }

    /// <summary>Deja todo como al empezar y suelta el archivo elegido.</summary>
    public async Task LimpiarAsync()
    {
        await QuitarSoporteAsync();
        EsNueva = false;
        Persona = null;
        Estado = null;
        Fallo = false;
        Error = null;
        _eleccion = EleccionDeAutorizacion.Ninguna;
        _soporteSubido = null;
        _clave = new ClaveDeOperacion();
    }

    // ---------------------------------------------------------------------------------------------------------- soporte --

    public async Task ElegirSoporteAsync(ArchivoElegido archivo)
    {
        await QuitarSoporteAsync();
        Soporte = archivo;
    }

    public async Task QuitarSoporteAsync()
    {
        _soporteSubido = null;
        _clave = new ClaveDeOperacion();
        if (Soporte is not { } anterior) return;
        Soporte = null;
        await adjuntos.OlvidarAsync(anterior);
    }

    // --------------------------------------------------------------------------------------------------------- registrar --

    /// <summary>
    /// Lo que falta para seguir con el registro del asociado; nulo si se puede seguir. Donde se puede elegir, hay que elegir: autorizar u «Omitir por ahora»;
    /// sin política o sin permiso no se exige nada, y con el tratamiento vigente tampoco.
    /// </summary>
    public string? FaltaElegir() =>
        Carga.Activa ? "Espere a que terminen de leerse las autorizaciones."
        : Eleccion != EleccionDeAutorizacion.Ninguna || TratamientoVigente || !(PuedeElegir || Fallo && (EsNueva || PuedeRegistrar))
            ? null
            : "Diga en «Autorizaciones» qué autoriza el titular, o elija «Omitir por ahora».";

    /// <summary>Lo que viaja como <c>authorization</c> en el alta de una persona nueva; nulo si se omite o no hay política.</summary>
    public AutorizacionAlCrearDto? ParaElAlta(string canal)
    {
        if (!EsNueva || !Autoriza) return null;
        _nueva.Decision = Eleccion == EleccionDeAutorizacion.Todas ? AutorizacionDeLaPersonaNueva.AceptaTodas : AutorizacionDeLaPersonaNueva.Acepta;
        return _nueva.ConPolitica(canal);
    }

    /// <summary>
    /// ¿Queda algo por registrar cuando el asociado ya está guardado? De una persona existente, lo que se eligió; de una nueva, sólo el soporte: su decisión
    /// ya viajó con el alta.
    /// </summary>
    public bool QuedaPorRegistrar => Autoriza && (!EsNueva || Soporte is not null);

    /// <summary>¿El asociado queda sin la autorización de tratamiento de datos? (para avisarlo al guardar)</summary>
    public bool QuedaSinAutorizacion => !Autoriza && !TratamientoVigente && (EsNueva || Estado is not null);

    /// <summary>
    /// Sube el soporte, si hay, y registra lo que se eligió para <paramref name="persona"/>. Devuelve si quedó; si no, <see cref="Error"/> dice qué pasó y se
    /// puede reintentar: un soporte que ya subió no se vuelve a subir.
    /// </summary>
    public async Task<bool> RegistrarAsync(Guid persona)
    {
        Error = null;
        if (!Autoriza) { Error = "Elija qué autoriza el titular."; return false; }
        if (ExigeSoporte && Soporte is null && _soporteSubido is null)
        {
            Error = "La cooperativa exige el soporte firmado para registrar la autorización: adjúntelo.";
            return false;
        }

        using var guardado = Guardado.Iniciar();
        if (Soporte is { } archivo && _soporteSubido is null && !await SubirAsync(persona, archivo)) return false;

        var fecha = FechaDeAutorizacion.Instante(DiaDeCaja.Hoy());
        if (Eleccion == EleccionDeAutorizacion.Todas)
        {
            var g = await configuracion.RegistrarAutorizacionGeneralAsync(
                new RegistrarAutorizacionGeneralRequest(persona, _soporteSubido, null, fecha, 1, null), _clave);
            if (!g.IsSuccess || g.Value is null) { Error = g.ErrorMessage ?? "No se pudo registrar la autorización."; return false; }
            await notification.SuccessAsync($"Autorización registrada: {g.Value.Recorded.Count} finalidades.");
            if (g.Value.Omitted.Count > 0)
                await notification.WarningAsync("Quedaron por fuera: "
                    + string.Join("; ", g.Value.Omitted.GroupBy(o => o.Reason)
                        .Select(m => $"{string.Join(", ", m.Select(o => TextosDeCartera.FinalidadConCanal(o.Purpose, o.ContactChannel)))}. {m.Key}")));
        }
        else
        {
            var r = await configuracion.RegistrarAutorizacionAsync(
                new RegistrarAutorizacionRequest(persona, TratamientoGeneral, null, null, _soporteSubido, null, fecha, 1, null), _clave);
            if (!r.IsSuccess) { Error = r.ErrorMessage ?? "No se pudo registrar la autorización."; return false; }
            await notification.SuccessAsync("Autorización de tratamiento de datos registrada.");
        }
        _clave = new ClaveDeOperacion();
        return true;
    }

    private async Task<bool> SubirAsync(Guid persona, ArchivoElegido archivo)
    {
        ResultadoDeSoporte subida;
        try
        {
            subida = await adjuntos.SubirAsync(DuenoDelSoporte, persona, archivo);
        }
        catch (JSException ex)
        {
            subida = ResultadoDeSoporte.Fallo($"El navegador no pudo subir el archivo: {ex.Message}");
        }
        if (subida is { Ok: true, AttachmentPublicId: { } adjunto })
        {
            _soporteSubido = adjunto;
            return true;
        }
        Soporte = null;
        Error = $"El soporte no se pudo subir: {subida.Mensaje} Vuelva a elegirlo, o registre sin él lo que no lo exige.";
        return false;
    }
}
