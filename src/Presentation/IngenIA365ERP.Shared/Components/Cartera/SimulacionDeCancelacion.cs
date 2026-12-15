using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Nomina;

namespace IngenIA365ERP.Shared.Components.Cartera;

/// <summary>
/// «Simular cuánto paga para cancelar», en el estado de cuenta: los créditos que se eligen, la fecha y el resultado (feature 036, etapa 4:
/// salió de la pantalla sin cambiar nada). No aplica nada. Es una pieza de <see cref="EstadoDeLaVentanaEstadoDeCuenta"/>.
/// </summary>
public sealed class SimulacionDeCancelacion(
    EstadoDeLaVentanaEstadoDeCuenta ventana,
    EstadoDeCuentaDeLaPersonaClient api,
    DescargaDeArchivos descargas,
    IImpresionDeDocumentos impresion,
    INotificationService notification)
{
    private ClaveDeOperacion _claveDeEnvio = new();

    public static DateOnly Hoy => DateOnly.FromDateTime(DateTime.Today);

    public EstadoDeCarga Carga { get; } = new();
    public bool Mostrar { get; set; }
    public HashSet<Guid> Elegidos { get; private set; } = [];
    public DateOnly Fecha { get; set; }
    public SimulacionDeCancelacionDto? Resultado { get; private set; }

    /// <summary>Lo que se puede simular cancelar: los créditos como deudor que tienen algo para cancelar.</summary>
    public IReadOnlyList<ProductoDelEstadoDeCuentaDto> Simulables => ventana.Productos
        .Where(p => p.EsCredito && p.Rol == "Deudor" && p.ParaCancelar is > 0m).ToList();

    /// <summary>Al cambiar de persona, lo simulado ya no vale.</summary>
    public void Olvidar() => Resultado = null;

    public Task Abrir()
    {
        Elegidos = [.. Simulables.Where(p => ventana.Elegido is not { EsCredito: true } || p.PublicId == ventana.Elegido.PublicId).Select(p => p.PublicId)];
        if (Elegidos.Count == 0) Elegidos = [.. Simulables.Select(p => p.PublicId)];
        Fecha = Hoy;
        Resultado = null;
        Mostrar = true;
        return Task.CompletedTask;
    }

    public void Marcar(Guid credito, bool marcado)
    {
        if (marcado) Elegidos.Add(credito);
        else Elegidos.Remove(credito);
    }

    public void MarcarTodos(bool marcado) => Elegidos = marcado ? [.. Simulables.Select(p => p.PublicId)] : [];

    public async Task SimularAsync()
    {
        if (ventana.Cuenta is not { } e || Elegidos.Count == 0) return;
        using var carga = Carga.Iniciar();
        var r = await api.SimularCancelacionAsync(e.Persona.PublicId, [.. Elegidos], Fecha);
        if (!r.IsSuccess || r.Value is null) { Resultado = null; await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo simular."); return; }
        Resultado = r.Value;
    }

    public async Task PdfAsync()
    {
        if (ventana.Cuenta is not { } e || Resultado is not { } s) return;
        using var carga = Carga.Iniciar();
        var r = await api.SimulacionEnPdfAsync(e.Persona.PublicId, [.. s.Creditos.Select(c => c.LoanPublicId)], s.Fecha);
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo generar el PDF."); return; }
        await descargas.GuardarAsync(r.Value.Nombre, r.Value.TipoContenido, r.Value.Contenido);
    }

    public async Task EnviarAsync()
    {
        if (ventana.Cuenta is not { } e || Resultado is not { } s) return;
        if (string.IsNullOrWhiteSpace(e.Persona.Correo))
        {
            await notification.WarningAsync($"{e.Persona.Nombre} no tiene correo registrado: regístrelo en su ficha antes de enviar.");
            return;
        }
        using var carga = Carga.Iniciar();
        var r = await api.EnviarSimulacionAsync(e.Persona.PublicId, [.. s.Creditos.Select(c => c.LoanPublicId)], s.Fecha, _claveDeEnvio);
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo enviar la simulación."); return; }
        _claveDeEnvio = new();
        await notification.SuccessAsync($"Simulación enviada a {r.Value.SentTo}.");
    }

    public async Task ImprimirAsync()
    {
        if (ventana.Cuenta is not { } e || Resultado is not { } s) return;
        if (!await impresion.ImprimirAsync(ImpresosDelEstadoDeCuenta.Simulacion(e, s, ventana.Decimales), $"Simulación {e.Persona.Documento}"))
            await notification.WarningAsync("No se pudo abrir la impresión en este equipo: use el botón PDF.");
    }
}
