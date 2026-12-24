using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto.Escenarios;

/// <summary>
/// Los escenarios de proyección de un año (feature 042, P2): la lista para comparar y el que está abierto. Cada escritura manda la revisión leída; si
/// alguien lo cambió antes, se dice y se vuelve a leer.
/// </summary>
public sealed class EstadoDeLosEscenarios(ContabilidadClient contabilidad, INotificationService notification, EstadoDelPresupuesto presupuesto)
{
    private const string CodigoDeCambio = "Concurrency.BudgetScenarioChanged";

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Trabajo { get; } = new();
    public EstadoDelPresupuesto Presupuesto => presupuesto;
    public int? AnioLeido { get; private set; }
    public EscenariosDelAnioDto? Lista { get; private set; }
    public string? Error { get; private set; }
    public EscenarioDto? Abierto { get; private set; }
    public ConfiguracionDelEscenario Configuracion { get; private set; } = new();

    /// <summary>Hay algo escrito en la configuración que falta guardar.</summary>
    public bool Sucio { get; private set; }

    public void Tocar() => Sucio = true;

    public async Task CargarAsync()
    {
        using var carga = Carga.Iniciar();
        AnioLeido = presupuesto.Anio;
        Cerrar();
        var r = await contabilidad.ListarEscenariosAsync(presupuesto.Anio);
        Lista = r.IsSuccess ? r.Value : null;
        Error = r.IsSuccess ? null : r.ErrorMessage ?? "No se pudieron leer los escenarios.";
    }

    public void Cerrar()
    {
        Abierto = null;
        Configuracion = new();
        Sucio = false;
    }

    public async Task AbrirAsync(Guid id)
    {
        using var carga = Carga.Iniciar();
        await MostrarAsync(await contabilidad.ObtenerEscenarioAsync(id), "No se pudo abrir el escenario.");
    }

    public Task<bool> CrearAsync(string nombre, Guid? copia) => TrabajarAsync(async () =>
        await MostrarAsync(await contabilidad.CrearEscenarioAsync(new(presupuesto.Anio, nombre, copia)), "No se pudo crear el escenario."));

    public Task<bool> GuardarAsync() => TrabajarAsync(async () => await GuardarConfiguracionAsync() && await AvisarAsync("Escenario guardado. Los valores no cambian hasta calcular."));

    /// <summary>Guarda lo escrito, si hay, y calcula todas las cuentas.</summary>
    public Task<bool> CalcularAsync(bool quitarAjustes) => TrabajarAsync(async () =>
    {
        if (Abierto is null || (Sucio && !await GuardarConfiguracionAsync())) return false;
        if (!await MostrarAsync(await contabilidad.CalcularEscenarioAsync(Abierto.Summary.PublicId, new(Abierto.Summary.Revision, quitarAjustes)), "No se pudo calcular.")) return false;
        var s = Abierto.Summary;
        if (s.Lines == 0) await notification.WarningAsync("No hay historia para las cuentas de las reglas: cargue el histórico o revise los años.");
        else await notification.SuccessAsync(s.Pending == 0 ? $"Calculado: {s.Lines} cuentas." : $"Calculado: {s.Lines} cuentas, {s.Pending} por revisar.");
        return true;
    });

    public Task<bool> AjustarAsync(Guid linea, IReadOnlyList<decimal>? meses) => TrabajarAsync(async () =>
        Abierto is { } e && await MostrarAsync(await contabilidad.AjustarEscenarioAsync(e.Summary.PublicId, new(e.Summary.Revision, [new(linea, meses)])), "No se pudo guardar el ajuste.", conserva: true));

    public Task<bool> ConvertirAsync(bool reemplazar, string? motivo) => TrabajarAsync(async () =>
    {
        if (Abierto is not { } e || presupuesto.Presupuesto is not { } p) return false;
        var r = await contabilidad.ConvertirEscenarioAsync(e.Summary.PublicId, new(e.Summary.Revision, p.Revision, reemplazar, motivo));
        if (!r.IsSuccess)
        {
            await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo pasar al presupuesto.");
            // Cambió el escenario o el presupuesto: se trae lo de ahora para que la persona decida con eso.
            if (r.ErrorCode == CodigoDeCambio) await AbrirAsync(e.Summary.PublicId);
            else if (r.ErrorCode?.StartsWith("Concurrency.", StringComparison.Ordinal) == true) await presupuesto.CargarAsync(null);
            return false;
        }
        presupuesto.Mostrar(r.Value!);
        await AbrirAsync(e.Summary.PublicId);
        await ReleerListaAsync();
        return await AvisarAsync($"El escenario «{e.Summary.Name}» pasó al presupuesto {presupuesto.Anio}{(r.Value!.EsBorrador ? ", en borrador" : $", versión {r.Value.Version}")}.");
    });

    public Task<bool> EliminarAsync() => TrabajarAsync(async () =>
    {
        if (Abierto is not { } e || !await PudoAsync(await contabilidad.EliminarEscenarioAsync(e.Summary.PublicId, e.Summary.Revision), "No se pudo eliminar.")) return false;
        Cerrar();
        await ReleerListaAsync();
        return await AvisarAsync("Escenario eliminado.");
    });

    public Task<bool> GuardarPlantillaAsync() => TrabajarAsync(async () =>
        Abierto is { } e && await PudoAsync(await contabilidad.GuardarReglasComoPlantillaAsync(e.Summary.PublicId), "No se pudieron guardar las reglas.")
        && await AvisarAsync("Reglas guardadas: el próximo escenario nuevo empieza con ellas."));

    private async Task<bool> GuardarConfiguracionAsync()
    {
        if (Abierto is not { } e) return false;
        if (Configuracion.Falta() is { } falta) { await notification.WarningAsync(falta); return false; }
        return await MostrarAsync(await contabilidad.ConfigurarEscenarioAsync(e.Summary.PublicId, new(e.Summary.Revision, Configuracion.Input())), "No se pudo guardar el escenario.");
    }

    /// <summary>Pone lo que respondió el servidor. Con <paramref name="conserva"/>, lo que se esté escribiendo en la configuración sigue ahí.</summary>
    private async Task<bool> MostrarAsync(InvitationApiResult<EscenarioDto> r, string siFalla, bool conserva = false)
    {
        if (!await PudoAsync(r, siFalla)) return false;
        Abierto = r.Value!;
        if (!conserva || !Sucio)
        {
            Configuracion = ConfiguracionDelEscenario.De(Abierto);
            Sucio = false;
        }
        await ReleerListaAsync();
        return true;
    }

    private async Task ReleerListaAsync()
    {
        var r = await contabilidad.ListarEscenariosAsync(presupuesto.Anio);
        if (r.IsSuccess) Lista = r.Value;
    }

    private async Task<bool> PudoAsync<T>(InvitationApiResult<T> r, string siFalla)
    {
        if (r.IsSuccess) return true;
        await notification.ErrorAsync(r.ErrorMessage ?? siFalla);
        return false;
    }

    private async Task<bool> AvisarAsync(string texto)
    {
        await notification.SuccessAsync(texto);
        return true;
    }

    private async Task<bool> TrabajarAsync(Func<Task<bool>> hacer)
    {
        if (Trabajo.Activa) return false;
        using var trabajo = Trabajo.Iniciar();
        return await hacer();
    }
}
