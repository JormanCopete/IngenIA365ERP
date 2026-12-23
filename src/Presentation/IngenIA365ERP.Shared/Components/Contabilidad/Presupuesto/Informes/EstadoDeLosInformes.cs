using IngenIA365ERP.Shared.Components.Reportes;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Reportes;

namespace IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto.Informes;

/// <summary>
/// Los informes del presupuesto (feature 042, P3). Lo consultado se guarda como una sola dirección: el archivo que se descarga y el libro auxiliar que
/// se abre son siempre los de la tabla que se está viendo, aunque se hayan movido los filtros sin consultar. (nuevo)
/// </summary>
public sealed class EstadoDeLosInformes(ContabilidadClient contabilidad, INotificationService notification)
{
    private sealed record Consulta(string Vista, int Anio, string Query, FiltrosDeInformeModelo Filtros);

    private Consulta? _consultada;

    public EstadoDeCarga Carga { get; } = new();
    public IReadOnlyList<InformeDePresupuestoDto> Catalogo { get; private set; } = [];
    public IReadOnlyList<VistaDelPresupuestoDto> Guardadas { get; private set; } = [];
    public TablaReporteDto? Tabla { get; private set; }

    public int Anio { get; set; } = DateTime.Today.Year;
    public string Vista { get; private set; } = OpcionesDeInforme.Ejecucion;
    public int DesdeMes { get; set; } = 1;
    public int HastaMes { get; set; } = DateTime.Today.Month;
    public FiltrosDeInformeModelo Filtros { get; set; } = new();
    public OpcionesDeInforme Opciones { get; private set; } = new();

    public InformeDePresupuestoDto? Informe => Catalogo.FirstOrDefault(i => i.Key == Vista);
    public string? VistaConsultada => _consultada?.Vista;
    public int? AnioConsultado => _consultada?.Anio;

    public async Task IniciarAsync()
    {
        if (Catalogo.Count > 0) return;
        var r = await contabilidad.InformesDePresupuestoAsync();
        if (r.IsSuccess) Catalogo = r.Value!;
        else await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer la lista de informes.");
        await LeerGuardadasAsync();
    }

    /// <summary>Otro informe: conserva el período y los filtros; lo propio del anterior se olvida.</summary>
    public async Task CambiarVistaAsync(string vista)
    {
        if (vista == Vista) return;
        (Vista, Opciones, Tabla, _consultada) = (vista, new OpcionesDeInforme { Version = Opciones.Version }, null, null);
        await Task.WhenAll(LeerGuardadasAsync(), ConsultarAsync());
    }

    /// <summary>El período y los filtros con que se consulta. Un presupuesto va por meses completos de un año.</summary>
    private FiltrosDeInformeModelo DelPeriodo()
    {
        var f = Filtros.Copia();
        var (desde, hasta) = OpcionesDeInforme.UsaPeriodo(Vista) ? (Math.Min(DesdeMes, HastaMes), Math.Max(DesdeMes, HastaMes)) : (1, Vista == OpcionesDeInforme.Cierre ? HastaMes : 12);
        (f.From, f.To) = (new DateOnly(Anio, desde, 1), new DateOnly(Anio, hasta, DateTime.DaysInMonth(Anio, hasta)));
        if (!OpcionesDeInforme.UsaPeriodo(Vista)) f.Accumulated = false;
        if (Vista != OpcionesDeInforme.Ejecucion) f.Compare = null;
        f.Executive = true;
        return f;
    }

    public async Task ConsultarAsync()
    {
        using var carga = Carga.Iniciar();
        var f = DelPeriodo();
        var consulta = new Consulta(Vista, Anio, FiltrosDeInformeModelo.Unir(f.ToQuery(), Opciones.ToQuery(Vista)), f);
        var r = await contabilidad.InformeDePresupuestoAsync(consulta.Vista, consulta.Query);
        // Si entretanto se pidió otro informe, éste ya no es el que se espera.
        if (Vista != consulta.Vista || Anio != consulta.Anio) return;
        (Tabla, _consultada) = r.IsSuccess ? (r.Value, consulta) : (null, null);
        if (!r.IsSuccess) await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo generar el informe.");
    }

    public async Task DescargarAsync(string formato, DescargaDeArchivos descargas)
    {
        if (_consultada is not { } c) return;
        var r = await contabilidad.DescargarInformeDePresupuestoAsync(c.Vista, c.Query, formato);
        if (r is { IsSuccess: true, Value: { } archivo }) await descargas.GuardarAsync(archivo.Nombre, archivo.TipoContenido, archivo.Contenido);
        else await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo exportar.");
    }

    /// <summary>La cuenta de la fila en el libro auxiliar, con el mismo período; un acumulado abre desde enero.</summary>
    public string? RutaDelLibro(FilaReporteDto fila)
    {
        if (_consultada is not { } c || Tabla is null || TablaDeReporte.Oculto(Tabla, fila, "_nodo") is not { } nodo) return null;
        var f = PresentacionContable.ParaElLibro(c.Filtros, desdeEnero: c.Filtros.Accumulated);
        f.Level = null;
        return $"/contabilidad/libro-auxiliar?{FiltrosDeInformeModelo.Unir(f.ToQuery(), $"node={Uri.EscapeDataString(nodo)}")}";
    }

    public Guid? Cuenta(FilaReporteDto fila) => Tabla is not null && Guid.TryParse(TablaDeReporte.Oculto(Tabla, fila, "_cuenta"), out var id) ? id : null;

    // ------------------------------------------------------------------------------------------------ vistas guardadas --

    private async Task LeerGuardadasAsync()
    {
        var vista = Vista;
        var r = await contabilidad.VistasGuardadasAsync(vista);
        if (vista == Vista) Guardadas = r.IsSuccess ? r.Value! : [];
    }

    /// <summary>Guarda los filtros, las opciones y las columnas. El período no: la vista sirve para cualquier mes.</summary>
    public async Task<bool> GuardarVistaAsync(string nombre, bool compartir)
    {
        using var carga = Carga.Iniciar();
        var f = Filtros.Copia();
        (f.From, f.To) = (null, null);
        var r = await contabilidad.GuardarVistaAsync(Vista, nombre, FiltrosDeInformeModelo.Unir(f.ToQuery(), Opciones.ToQuery(Vista)), compartir);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo guardar la vista."); return false; }
        await LeerGuardadasAsync();
        await notification.SuccessAsync($"Vista «{nombre}» guardada.");
        return true;
    }

    public Task AplicarVistaAsync(VistaDelPresupuestoDto v)
    {
        (Filtros, Opciones) = (FiltrosDeInformeModelo.DesdeQuery(v.Settings), OpcionesDeInforme.DesdeQuery(v.Settings));
        return ConsultarAsync();
    }

    public async Task QuitarVistaAsync(VistaDelPresupuestoDto v)
    {
        using var carga = Carga.Iniciar();
        var r = await contabilidad.QuitarVistaAsync(v.PublicId);
        if (!r.IsSuccess) await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo quitar la vista.");
        await LeerGuardadasAsync();
    }
}
