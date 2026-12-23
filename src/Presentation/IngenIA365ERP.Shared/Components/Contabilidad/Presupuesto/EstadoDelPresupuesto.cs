using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto;

/// <summary>Cómo se ven las columnas de la grilla.</summary>
public enum VistaDelPresupuesto { Mensual, Trimestral, Anual }

/// <summary>
/// La lógica de armar el presupuesto de un año (feature 042), la misma para las dos versiones de la ventana. Guarda <b>sólo las filas que cambiaron</b>
/// con la revisión que leyó; si otra persona guardó entretanto, trae lo nuevo, deja encima lo digitado aquí y marca las filas que las dos tocaron, para
/// que nadie pierda nada. Distribuir y cambiar en bloque son cambios de la grilla: se guardan con los demás y se pueden deshacer.
/// </summary>
public sealed class EstadoDelPresupuesto(ContabilidadClient contabilidad, INotificationService notification, HttpClient http)
{
    private const string CodigoDeCambio = "Concurrency.BudgetChanged";
    private const int PasosDeDeshacer = 50;

    private readonly Stack<List<(LineaDelPresupuesto Linea, decimal[] Antes, bool Nueva, bool Quitada)>> _hechos = new();

    /// <summary>Las que estaban guardadas y se quitaron aquí: al guardar van en ceros.</summary>
    private readonly List<LineaDelPresupuesto> _quitadas = [];

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardado { get; } = new();

    public int Anio { get; set; } = DateTime.Today.Year;
    public List<int> Anios { get; private set; } = [];
    public PresupuestoDto? Presupuesto { get; private set; }

    /// <summary>Si la empresa usa responsables o exige otro aprobador, y de qué cuentas responde esta persona.</summary>
    public ConfiguracionDelPresupuestoDto Reglas { get; private set; } = new(false, false, [], 0m, 0m, 0m);

    /// <summary>Nula: la vigente. Con número, una versión anterior de sólo lectura.</summary>
    public int? VersionVista { get; private set; }

    public List<LineaDelPresupuesto> Lineas { get; } = [];
    public List<ItemDeCatalogo> Sucursales { get; private set; } = [];
    public List<ItemDeCatalogo> Centros { get; private set; } = [];

    // ------------------------------------------------------------------------------------ filtros --

    public string Busqueda { get; set; } = "";
    public string Clase { get; set; } = "";
    public Guid? Sucursal { get; set; }
    public Guid? Centro { get; set; }
    public bool SoloSinValor { get; set; }
    public bool SoloCambiadas { get; set; }
    /// <summary>De entrada, un responsable ve sólo sus cuentas.</summary>
    public bool SoloMias { get; set; }
    public VistaDelPresupuesto Vista { get; set; }

    public bool Editable => VersionVista is null && Presupuesto is { SubmittedAt: null };
    public bool EsResponsable => Reglas.MyAccounts.Count > 0;
    public int Cambios => Lineas.Count(l => l.Cambiada) + _quitadas.Count;
    public bool Sucio => Cambios > 0;
    public int Choques => Lineas.Count(l => l.Choca);
    public bool PideMotivo => Presupuesto?.EstaAprobado == true;
    public bool PuedeDeshacer => _hechos.Count > 0;
    public decimal Total => Lineas.Sum(l => l.Total);

    public bool HayFiltros => Busqueda.Trim().Length > 0 || Clase.Length > 0 || Sucursal is not null || Centro is not null || SoloSinValor || SoloCambiadas || SoloMias;

    public List<LineaDelPresupuesto> Filtradas => Lineas.Where(l =>
            (Busqueda.Trim() is not { Length: > 0 } t || l.AccountCode.StartsWith(t, StringComparison.OrdinalIgnoreCase) || l.AccountName.Contains(t, StringComparison.CurrentCultureIgnoreCase))
            && (Clase.Length == 0 || l.AccountCode.StartsWith(Clase, StringComparison.Ordinal))
            && (Sucursal is null || l.BranchPublicId == Sucursal) && (Centro is null || l.CostCenterPublicId == Centro)
            && (!SoloSinValor || l.Total == 0m) && (!SoloCambiadas || l.Cambiada || l.Choca) && (!SoloMias || EsMia(l)))
        .ToList();

    private bool EsMia(LineaDelPresupuesto l) => Reglas.MyAccounts.Any(m => m == "todas" || l.AccountCode.StartsWith(m, StringComparison.Ordinal));

    public void LimpiarFiltros()
    {
        Busqueda = Clase = "";
        Sucursal = Centro = null;
        SoloSinValor = SoloCambiadas = SoloMias = false;
    }

    // -------------------------------------------------------------------------------------- lectura --

    public async Task IniciarAsync()
    {
        using var carga = Carga.Iniciar();
        var ejercicios = contabilidad.ListarEjerciciosAsync();
        var sucursales = http.TryGetListAsync<ItemDeCatalogo>("/api/core/branches?PageNumber=1&PageSize=500&SortBy=name");
        var centros = http.TryGetListAsync<ItemDeCatalogo>("/api/core/cost-centers?PageNumber=1&PageSize=500");
        var reglas = contabilidad.ConfiguracionDelPresupuestoAsync();
        await Task.WhenAll(ejercicios, sucursales, centros, reglas);
        if (reglas.Result is { IsSuccess: true, Value: { } leidas }) Reglas = leidas;
        SoloMias = EsResponsable;
        Sucursales = sucursales.Result;
        Centros = centros.Result;
        // Los ejercicios abiertos en Períodos más el actual y el siguiente: presupuestar el año que viene es lo normal.
        IEnumerable<int> abiertos = ejercicios.Result.IsSuccess ? ejercicios.Result.Value! : [];
        Anios = [.. abiertos.Concat([DateTime.Today.Year, DateTime.Today.Year + 1, Anio]).Distinct().OrderByDescending(a => a)];
        await CargarAsync(null);
    }

    public async Task CargarAsync(int? version)
    {
        using var carga = Carga.Iniciar();
        var r = await contabilidad.ObtenerPresupuestoAsync(Anio, version);
        if (!r.IsSuccess)
        {
            Presupuesto = null;
            Lineas.Clear();
            Olvidar();
            await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer el presupuesto.");
            return;
        }
        Mostrar(r.Value!, version);
    }

    public void Mostrar(PresupuestoDto p, int? version = null)
    {
        Presupuesto = p;
        VersionVista = version;
        Lineas.Clear();
        Lineas.AddRange(p.Lines.Select(LineaDelPresupuesto.De));
        Olvidar();
    }

    private void Olvidar()
    {
        _quitadas.Clear();
        _hechos.Clear();
    }

    // -------------------------------------------------------------------------------------- edición --

    public async Task<LineaDelPresupuesto?> AgregarAsync(CuentaBuscadaDto cuenta, Guid? sucursal, Guid? centro)
    {
        if (Lineas.Any(l => l.Clave == (cuenta.PublicId, sucursal, centro)))
        {
            await notification.WarningAsync("Esa cuenta ya está en el presupuesto con la misma sucursal y centro.");
            return null;
        }
        // Si se acaba de quitar, vuelve la misma fila: el servidor aún la tiene.
        var linea = _quitadas.FirstOrDefault(l => l.Clave == (cuenta.PublicId, sucursal, centro));
        if (linea is not null) _quitadas.Remove(linea);
        linea ??= new LineaDelPresupuesto
        {
            AccountPublicId = cuenta.PublicId, AccountCode = cuenta.Code, AccountName = cuenta.Name,
            BranchPublicId = sucursal, BranchName = Sucursales.FirstOrDefault(x => x.PublicId == sucursal)?.Name,
            CostCenterPublicId = centro, CostCenterName = Centros.FirstOrDefault(x => x.PublicId == centro)?.Name,
        };
        Lineas.Insert(0, linea);
        _hechos.Push([(linea, [.. linea.Amounts], true, false)]);
        return linea;
    }

    public void Quitar(LineaDelPresupuesto linea)
    {
        if (!Lineas.Remove(linea)) return;
        _hechos.Push([(linea, [.. linea.Amounts], false, true)]);
        if (EstaGuardada(linea)) _quitadas.Add(linea);
    }

    private static bool EstaGuardada(LineaDelPresupuesto linea) => linea.Leidos.Any(m => m != 0m);

    public void CambiarMes(LineaDelPresupuesto linea, int mes, decimal valor) => Hacer([linea], l => l.Amounts[mes] = LineaDelPresupuesto.APesos(valor));

    /// <summary>Hace <paramref name="cambio"/> en las filas y lo deja como un solo paso para deshacer.</summary>
    public int Hacer(IReadOnlyList<LineaDelPresupuesto> filas, System.Action<LineaDelPresupuesto> cambio)
    {
        var paso = new List<(LineaDelPresupuesto, decimal[], bool, bool)>();
        foreach (var l in filas)
        {
            decimal[] antes = [.. l.Amounts];
            cambio(l);
            if (!antes.AsSpan().SequenceEqual(l.Amounts)) paso.Add((l, antes, false, false));
        }
        if (paso.Count == 0) return 0;
        _hechos.Push(paso);
        if (_hechos.Count > PasosDeDeshacer)
        {
            var recientes = _hechos.Take(PasosDeDeshacer).Reverse().ToList();
            _hechos.Clear();
            foreach (var p in recientes) _hechos.Push(p);
        }
        return paso.Count;
    }

    public void Deshacer()
    {
        if (!_hechos.TryPop(out var paso)) return;
        foreach (var (linea, antes, nueva, quitada) in paso)
        {
            antes.CopyTo(linea.Amounts, 0);
            if (nueva)
            {
                Lineas.Remove(linea);
                if (EstaGuardada(linea)) _quitadas.Add(linea);
            }
            if (quitada)
            {
                _quitadas.Remove(linea);
                Lineas.Add(linea);
                Lineas.Sort((a, b) => string.CompareOrdinal(a.AccountCode + a.Alcance, b.AccountCode + b.Alcance));
            }
        }
    }

    // ------------------------------------------------------------------------------------- escritura --

    /// <summary>Verdadero si quedó guardado. Con un choque devuelve falso y deja en la grilla lo nuevo con lo digitado encima.</summary>
    public async Task<bool> GuardarAsync(string? motivo)
    {
        if (Presupuesto is null || !Sucio) return false;
        using var guardado = Guardado.Iniciar();
        var cambios = Lineas.Where(l => l.Cambiada).Select(l => l.Input())
            .Concat(_quitadas.Select(l => l.Input() with { Amounts = new decimal[LineaDelPresupuesto.Meses] })).ToList();
        var version = Presupuesto.Version;
        var r = await contabilidad.GuardarCambiosDePresupuestoAsync(Anio, Presupuesto.Revision, cambios, motivo);
        if (r.IsSuccess)
        {
            var deCeros = Lineas.Where(l => l.Total == 0m).ToList();
            Mostrar(r.Value!);
            // El servidor no guarda filas en cero; las recién agregadas sin valor siguen a la vista para llenarlas.
            Lineas.AddRange(deCeros.Where(c => !EstaGuardada(c) && Lineas.All(l => l.Clave != c.Clave)));
            await notification.SuccessAsync(r.Value!.Version == version || version == 0 ? "Presupuesto guardado." : r.Value.EsBorrador ? $"Versión {r.Value.Version} creada en borrador: rige cuando la aprueben." : $"Versión {r.Value.Version} creada.");
            return true;
        }
        if (r.ErrorCode == CodigoDeCambio) await ReunirAsync(r.ErrorMessage);
        else await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo guardar el presupuesto.");
        return false;
    }

    /// <summary>Trae lo que hay ahora y pone encima lo que se había digitado aquí; marca las filas que cambiaron en los dos lados.</summary>
    private async Task ReunirAsync(string? aviso)
    {
        var r = await contabilidad.ObtenerPresupuestoAsync(Anio);
        if (!r.IsSuccess)
        {
            await notification.ErrorAsync($"{aviso ?? "Otra persona guardó este presupuesto."} No se pudo leer lo nuevo: sus cambios siguen aquí sin guardar.");
            return;
        }
        var mias = Lineas.Where(l => l.Cambiada || l.Total == 0m).ToList();
        var quitadas = _quitadas.ToList();
        Mostrar(r.Value!);
        foreach (var mia in mias)
        {
            var otra = Lineas.FirstOrDefault(l => l.Clave == mia.Clave);
            mia.Choca = mia.Cambiada && !mia.Leidos.AsSpan().SequenceEqual(otra is null ? new decimal[LineaDelPresupuesto.Meses] : otra.Leidos);
            mia.PartirDe(otra);
            if (otra is null) Lineas.Add(mia);
            else Lineas[Lineas.IndexOf(otra)] = mia;
        }
        foreach (var quitada in quitadas)
        {
            if (Lineas.FirstOrDefault(l => l.Clave == quitada.Clave) is not { } otra) continue;
            // Si la otra persona le cambió el valor, no se quita sin que quien edita lo vea.
            if (otra.Leidos.AsSpan().SequenceEqual(quitada.Leidos)) { Lineas.Remove(otra); _quitadas.Add(otra); }
            else otra.Choca = true;
        }
        await notification.WarningAsync(Choques == 0
            ? "Otra persona guardó el presupuesto mientras usted editaba. Ya se trajo lo nuevo y sus cambios siguen aquí: vuelva a guardar."
            : $"Otra persona guardó el presupuesto y cambió {(Choques == 1 ? "una fila que usted también cambió" : $"{Choques} filas que usted también cambió")}. Están marcadas: revíselas antes de guardar.");
    }

    public async Task AprobarAsync()
    {
        if (Presupuesto is null) return;
        using var guardado = Guardado.Iniciar();
        var r = await contabilidad.AprobarPresupuestoAsync(Anio, Presupuesto.Revision);
        if (r.IsSuccess)
        {
            Mostrar(r.Value!);
            await notification.SuccessAsync($"Presupuesto {Anio} aprobado.");
            return;
        }
        await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo aprobar.");
        if (r.ErrorCode == CodigoDeCambio) await CargarAsync(null);
    }

    /// <summary>Enviar o devolver: lo que cambia es quién sigue, no los valores.</summary>
    public Task<bool> EnviarAsync() => TramitarAsync(() => contabilidad.EnviarPresupuestoAsync(Anio, Presupuesto!.Revision), "Presupuesto enviado para aprobación.");
    public Task<bool> DevolverAsync(string motivo) => TramitarAsync(() => contabilidad.DevolverPresupuestoAsync(Anio, motivo), "Presupuesto devuelto para corregir.");

    private async Task<bool> TramitarAsync(Func<Task<InvitationApiResult<PresupuestoDto>>> pedir, string listo)
    {
        if (Presupuesto is null) return false;
        using var guardado = Guardado.Iniciar();
        var r = await pedir();
        if (r.IsSuccess)
        {
            Mostrar(r.Value!);
            await notification.SuccessAsync(listo);
            return true;
        }
        await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo hacer.");
        if (r.ErrorCode == CodigoDeCambio) await CargarAsync(null);
        return false;
    }

    public async Task<bool> CopiarAsync(int origen, decimal porcentaje)
    {
        using var guardado = Guardado.Iniciar();
        var r = await contabilidad.CopiarPresupuestoAsync(Anio, origen, porcentaje);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo copiar."); return false; }
        Mostrar(r.Value!);
        await notification.SuccessAsync($"Presupuesto de {origen} copiado a {Anio} con {porcentaje:0.##} % de ajuste.");
        return true;
    }
}
