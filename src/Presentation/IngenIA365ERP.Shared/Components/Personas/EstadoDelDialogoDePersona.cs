using IngenIA365ERP.Shared.Models.Personas;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Core;
using Microsoft.AspNetCore.Components.Forms;

namespace IngenIA365ERP.Shared.Components.Personas;

/// <summary>
/// La lógica del diálogo de persona (<c>PersonaDialog.razor</c>): cargar, validar, guardar, el documento repetido o de una
/// eliminada y la autorización de datos al crear (feature 008, FR-006/FR-007/FR-016; feature 012, T175). El diálogo sólo dibuja
/// (feature 036, etapa 4: «partir sin cambiar nada») y sigue siendo el único sitio de la interfaz que escribe la persona: esta clase
/// es suya y no se usa desde ninguna otra pantalla.
/// </summary>
public sealed class EstadoDelDialogoDePersona(PersonasClient personas, INotificationService notification)
{
    /// <summary>2026-11-24: la opción de la autorización general (viaja como <c>Accepted</c> con <c>allPurposes</c>).</summary>
    public const string AceptaTodas = "AcceptedAll";

    private bool _ciudadesCargadas;

    /// <summary>El modelo ya es el de esta apertura (el nuevo o la persona leída); hasta entonces el título sale de lo que se abrió.</summary>
    private bool _modeloDeEstaApertura;

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardado { get; } = new();
    public PersonaFormularioModelo Modelo { get; private set; } = PersonaFormularioModelo.Nuevo();

    /// <summary>
    /// El contexto del formulario: el diálogo lo usa en su <c>EditForm</c> y guardar lo valida, para que el mensaje salga junto al campo
    /// (los <c>ValidationMessage</c> de <c>PersonaCampos</c>) y no sólo como aviso. Uno por modelo: se cambia con él.
    /// </summary>
    public EditContext Contexto => _contexto ??= new EditContext(Modelo);

    private EditContext? _contexto;
    public IReadOnlyList<OpcionDeCiudad> Ciudades { get; private set; } = [];
    public bool Guardando { get; private set; }
    public ColisionDeDocumento? Colision { get; private set; }
    public PoliticaDeDatosVigenteDto? Politica { get; private set; }
    public bool PoliticaCargada { get; private set; }
    public bool PoliticaFallo { get; private set; }
    public string? Decision { get; set; }

    /// <summary>Los parámetros del diálogo, como los dejó el último render (<c>OnParametersSet</c>).</summary>
    public ParametrosDelDialogoDePersona Parametros { get; set; } = new(null, null, null, false, null, false);

    /// <summary>Cierra el diálogo (lo esconde y avisa a quien lo contiene).</summary>
    public Func<Task> Cerrar { get; set; } = () => Task.CompletedTask;

    /// <summary>Se guardó o se eligió una persona: el argumento es su PublicId.</summary>
    public Func<Guid, Task> AlGuardar { get; set; } = _ => Task.CompletedTask;

    /// <summary>«Registrar como…» con la persona cargada en el diálogo.</summary>
    public Func<RolARegistrar, Task> AlRegistrarRol { get; set; } = _ => Task.CompletedTask;

    public bool MostrarAutorizacion => Parametros.CapturarAutorizacion && Modelo.PublicId is null;

    /// <summary>
    /// «Usar esa persona»: el alta se abrió desde otro módulo (rol simple premarcado o captura de la autorización) y alguien espera la
    /// persona por <c>OnGuardado</c>.
    /// </summary>
    public bool PuedeUsarExistente => Modelo.PublicId is null && Parametros.HayQuienEspera
                                      && (!string.IsNullOrEmpty(Parametros.RolSimpleInicial) || Parametros.CapturarAutorizacion);

    /// <summary>
    /// 036 (hallazgo de la etapa 1): al editar, el diálogo abría con «Nueva persona» y lo cambiaba al terminar de leerla. Mientras el
    /// modelo no sea el de esta apertura, el título sale de lo que se pidió abrir.
    /// </summary>
    public string Titulo => !_modeloDeEstaApertura
        ? Parametros.PersonaPublicId is null ? "Nueva persona" : "Editar persona"
        : Modelo.PublicId is null ? "Nueva persona" : $"Editar persona: {Modelo.NombreVisible}";

    public async Task AlAbrirAsync()
    {
        _modeloDeEstaApertura = false;
        Colision = null;
        PoliticaFallo = false;
        await CargarCiudadesAsync();
        if (Parametros.PersonaPublicId is { } id) await CargarPersonaAsync(id);
        else
        {
            Poner(PersonaFormularioModelo.Nuevo(Parametros.DocumentoInicial));
            Parametros.DatosIniciales?.AplicarA(Modelo);
            AplicarRolSimpleInicial();
            if (Parametros.CapturarAutorizacion) await CargarPoliticaAsync();
        }
    }

    public void AlCerrar()
    {
        Colision = null;
        _modeloDeEstaApertura = false;
    }

    private void Poner(PersonaFormularioModelo modelo)
    {
        Modelo = modelo;
        _contexto = new EditContext(modelo);
        _modeloDeEstaApertura = true;
    }

    private void AplicarRolSimpleInicial()
    {
        switch (Parametros.RolSimpleInicial)
        {
            case "customer": Modelo.IsCustomer = true; break;
            case "supplier": Modelo.IsSupplier = true; break;
            case "advisor": Modelo.IsAdvisor = true; break;
            case "thirdparty": Modelo.IsThirdParty = true; break;
            case "invoice": Modelo.ReceivesInvoice = true; break;
        }
    }

    private async Task CargarCiudadesAsync()
    {
        if (_ciudadesCargadas) return;
        using var carga = Carga.Iniciar();
        try
        {
            Ciudades = await personas.ListarCiudadesAsync();
            _ciudadesCargadas = true;
        }
        catch (Exception ex)
        {
            await notification.ErrorAsync($"No se pudieron cargar las ciudades: {ex.Message}");
        }
    }

    public async Task CargarPoliticaAsync()
    {
        using var carga = Carga.Iniciar();
        Politica = null;
        PoliticaCargada = false;
        PoliticaFallo = false;
        Decision = null;
        var r = await personas.PoliticaDeDatosVigenteAsync();
        if (!r.IsSuccess)
        {
            PoliticaFallo = true;
            await notification.ErrorAsync($"No se pudo leer la política de tratamiento de datos: {r.ErrorMessage}");
            return;
        }
        Politica = r.Value;
        PoliticaCargada = true;
    }

    /// <summary>Lo que viaja como <c>authorization</c> en el alta; nulo si no se captura.</summary>
    private AutorizacionAlCrearDto? Autorizacion() => !MostrarAutorizacion || !PoliticaCargada
        ? null
        : Politica is { } p
            ? new AutorizacionAlCrearDto(Decision == AceptaTodas ? "Accepted" : Decision!, p.PolicyVersionPublicId, Parametros.CanalDeAutorizacion, Decision == AceptaTodas)
            : new AutorizacionAlCrearDto("Accepted", null, Parametros.CanalDeAutorizacion);

    private async Task CargarPersonaAsync(Guid id)
    {
        using var carga = Carga.Iniciar();
        var r = await personas.ObtenerAsync(id);
        if (!r.IsSuccess || r.Value is null)
        {
            await notification.ErrorAsync($"No se pudieron cargar los datos de la persona: {r.ErrorMessage}");
            await CerrarAsync();
            return;
        }
        Poner(PersonaFormularioModelo.DesdeDto(r.Value));
    }

    public async Task GuardarAsync()
    {
        if (Guardando) return;
        Contexto.Validate();
        var avisos = Modelo.Validar();
        if (avisos.Count > 0)
        {
            await notification.WarningAsync(avisos[0]);
            return;
        }
        if (MostrarAutorizacion && PoliticaFallo)
        {
            await notification.WarningAsync("No se pudo leer la política de tratamiento de datos. Pulse «Reintentar» antes de guardar.");
            return;
        }
        if (MostrarAutorizacion && Politica is not null && Decision is null)
        {
            await notification.WarningAsync("Registre si el titular autoriza o no el tratamiento de sus datos.");
            return;
        }

        Guardando = true;
        Colision = null;
        using var guardado = Guardado.Iniciar();
        try
        {
            var entrada = Modelo.AInput();
            Guid publicId;
            if (Modelo.PublicId is { } existente)
            {
                var r = await personas.ActualizarAsync(existente, entrada);
                if (!r.IsSuccess) { await FalloAsync(r.ErrorCode, r.ErrorMessage); return; }
                publicId = existente;
                await notification.SuccessAsync("Persona actualizada correctamente.");
            }
            else
            {
                var r = await personas.CrearAsync(entrada with { Authorization = Autorizacion() });
                if (!r.IsSuccess) { await FalloAsync(r.ErrorCode, r.ErrorMessage); return; }
                publicId = r.Value;
                await notification.SuccessAsync("Persona creada correctamente.");
            }

            await CerrarAsync();
            await AlGuardar(publicId);
        }
        finally
        {
            Guardando = false;
        }
    }

    /// <summary>Un duplicado o una eliminada se muestran junto al formulario con su acción; lo demás, como aviso.</summary>
    private async Task FalloAsync(string? codigo, string? mensaje)
    {
        switch (codigo)
        {
            case ErroresDePersona.DocumentoDuplicado:
                Colision = new ColisionDeDocumento(mensaje ?? "Ya existe una persona con ese documento.", Eliminada: false);
                break;
            case ErroresDePersona.DocumentoEliminado:
                Colision = new ColisionDeDocumento(mensaje ?? "Ese documento pertenece a una persona eliminada.", Eliminada: true);
                break;
            default:
                await notification.ErrorAsync(codigo == "Generic.NotFound"
                    ? $"Error al guardar persona: {NotificationServiceExtensions.SinPermiso}"
                    : $"Error al guardar persona: {mensaje}");
                break;
        }
    }

    /// <summary>«Abrir esa persona»: el documento ya es de alguien; se pasa a editarla.</summary>
    public async Task AbrirExistenteAsync()
    {
        var r = await personas.PorDocumentoAsync(Modelo.TaxId.Trim(), Modelo.IdType);
        if (!r.IsSuccess || r.Value is null)
        {
            await notification.ErrorAsync($"No se pudo abrir la persona existente: {r.ErrorMessage}");
            return;
        }
        Colision = null;
        await CargarPersonaAsync(r.Value.PublicId);
    }

    /// <summary>«Usar esa persona»: devuelve la existente por <see cref="AlGuardar"/> sin escribir nada (no hace PUT).</summary>
    public async Task UsarExistenteAsync()
    {
        if (Guardando) return;
        Guardando = true;
        using var guardado = Guardado.Iniciar();
        try
        {
            var r = await personas.PorDocumentoAsync(Modelo.TaxId.Trim(), Modelo.IdType);
            if (!r.IsSuccess || r.Value is null || r.Value.IsDeleted)
            {
                await notification.ErrorAsync($"No se pudo usar la persona existente: {r.ErrorMessage}");
                return;
            }
            await CerrarAsync();
            await AlGuardar(r.Value.PublicId);
        }
        finally
        {
            Guardando = false;
        }
    }

    /// <summary>«Restaurar persona»: misma fila, y se sigue editándola.</summary>
    public async Task RestaurarAsync()
    {
        if (Guardando) return;
        Guardando = true;
        using var guardado = Guardado.Iniciar();
        try
        {
            var quien = await personas.PorDocumentoAsync(Modelo.TaxId.Trim(), Modelo.IdType);
            if (!quien.IsSuccess || quien.Value is null)
            {
                await notification.ErrorAsync($"No se encontró la persona eliminada: {quien.ErrorMessage}");
                return;
            }
            var r = await personas.RestaurarAsync(quien.Value.PublicId);
            if (!r.IsSuccess)
            {
                await notification.ErrorAsync(r.ErrorCode == "Generic.NotFound"
                    ? NotificationServiceExtensions.SinPermiso
                    : $"No se pudo restaurar: {r.ErrorMessage}");
                return;
            }
            await notification.SuccessAsync($"Persona restaurada: {quien.Value.FullName}.");
            Colision = null;
            await CargarPersonaAsync(quien.Value.PublicId);
            await AlGuardar(quien.Value.PublicId);
        }
        finally
        {
            Guardando = false;
        }
    }

    public Task RegistrarRolAsync(string rol) =>
        Modelo.PublicId is { } persona ? AlRegistrarRol(new RolARegistrar(rol, persona)) : Task.CompletedTask;

    public Task CancelarAsync() => CerrarAsync();

    private async Task CerrarAsync()
    {
        Colision = null;
        await Cerrar();
    }
}

/// <summary>Lo que el diálogo de persona recibe de quien lo abre y su lógica necesita leer.</summary>
public sealed record ParametrosDelDialogoDePersona(
    Guid? PersonaPublicId,
    string? DocumentoInicial,
    string? RolSimpleInicial,
    bool CapturarAutorizacion,
    string? CanalDeAutorizacion,
    bool HayQuienEspera)
{
    /// <summary>Lo que ya se sabe de la persona nueva (feature 039: el emisor del XML de una factura); nulo, sólo el documento.</summary>
    public DatosInicialesDePersona? DatosIniciales { get; init; }
}

/// <summary>El documento ya es de otra persona (<see cref="Eliminada"/>: de una eliminada).</summary>
public sealed record ColisionDeDocumento(string Mensaje, bool Eliminada);
