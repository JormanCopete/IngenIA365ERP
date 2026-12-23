using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Security;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Cartera;

/// <summary>
/// La lógica de la solicitud de crédito nueva, de la corrección de un borrador o una devuelta y de la edición de una radicada: lo que se toma del
/// simulador, los datos del solicitante y sus codeudores, lo que falta para guardar y lo que se manda. La pantalla
/// (<c>Pages/Cartera/SolicitudNueva.razor</c>) sólo dibuja (feature 036, etapa 4: «partir sin cambiar nada»).
/// </summary>
public sealed class EstadoDeLaSolicitudNueva(
    OriginacionClient originacion,
    InventarioClient inventario,
    PersonasClient personas,
    PermisosDelUsuario permisos,
    INotificationService notification,
    NavigationManager navegacion)
{
    /// <summary>Un codeudor (rol 2) o avalista (3) con la capacidad que declara.</summary>
    public sealed class Codeudor
    {
        public Guid Persona { get; init; }
        public string Nombre { get; init; } = "";
        public int Rol { get; init; } = 2;
        public decimal? Ingreso { get; set; }
        public decimal? Gasto { get; set; }
        public decimal? Externas { get; init; }
    }

    private ClaveDeOperacion _clave = new();

    /// <summary>La solicitud que se corrige (borrador, devuelta o radicada); nula en una nueva. La pone la pantalla, de su ruta.</summary>
    public Guid? Id { get; set; }

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardado { get; } = new();
    public EstadoDeCarga CargaOriginal { get; } = new();
    public (SimulacionRequest Entrada, SimulacionDto Resultado)? Simulacion { get; private set; }
    public SolicitudDto? Original { get; private set; }
    public SimulacionRequest? Inicial { get; private set; }
    public (decimal Valor, string Opcion)? Compra { get; set; }
    public (decimal Valor, string Opcion)? CompraInicial { get; private set; }
    public PersonSearchPicker.PersonSearchItem? Proveedor { get; set; }
    public IReadOnlyList<SucursalContableDto> Oficinas { get; private set; } = [];
    public PersonSearchPicker.PersonSearchItem? Solicitante { get; set; }
    public PersonSearchPicker.PersonSearchItem? CodeudorElegido { get; set; }
    public List<Codeudor> Codeudores { get; } = [];
    public Guid? Oficina { get; set; }
    public string? Destino { get; set; }
    public string? Error { get; private set; }

    /// <summary>Feature 039: de quién falta la autorización cuando por eso no se pudo guardar.</summary>
    public Guid? SinAutorizacion { get; private set; }

    /// <summary>Feature 039: el solicitante y los codeudores ya elegidos, para ver y registrar sus autorizaciones aquí mismo.</summary>
    public IReadOnlyList<Personas.AutorizacionesDeLasPartes.Parte> PartesConAutorizacion =>
    [
        .. SolicitanteElegido is { } s
            ? [new Personas.AutorizacionesDeLasPartes.Parte(s, (EsCorreccion ? Original?.Applicant.FullName : Solicitante?.FullName) ?? "el solicitante")]
            : Array.Empty<Personas.AutorizacionesDeLasPartes.Parte>(),
        .. Codeudores.Select(c => new Personas.AutorizacionesDeLasPartes.Parte(c.Persona, c.Nombre)),
    ];

    /// <summary>La autorización que faltaba quedó registrada: se quita el error; lo digitado sigue y se vuelve a guardar.</summary>
    public void AutorizacionRegistrada()
    {
        SinAutorizacion = null;
        Error = null;
    }
    public string? DocumentoInicial { get; private set; }
    public string? Bloqueo { get; private set; }
    public string? MotivoDeEdicion { get; set; }
    public int FormaDePago { get; set; } = 1;
    public int Preferencia { get; set; } = 1;
    public int Paso { get; private set; } = 1;
    public decimal? Ingreso { get; set; }
    public decimal? Gasto { get; set; }
    public decimal? Externas { get; set; }
    public bool PuedeCrearPersona { get; private set; }
    public bool MostrarPersona { get; set; }
    public bool EsVis { get; set; }

    /// <summary>Feature 028 (T020): lo que marcó el asesor en «Productos que recoge», con su resumen; nulo mientras no se consulte.</summary>
    public SeleccionDeRecogida? Recogidas { get; private set; }

    /// <summary>Feature 028 (T028): al corregir, lo que la solicitud ya recoge (los créditos), para abrir la tabla con eso marcado.</summary>
    public IReadOnlyList<RecogidaMarcada>? RecogidasIniciales { get; private set; }

    public bool EsCorreccion => Id is not null;

    /// <summary>2026-11-25: se edita una solicitud ya radicada, sin devolverla.</summary>
    public bool EsRadicada => EsCorreccion && Original is { Radicada: true };

    /// <summary>En una nueva todo se edita; al corregir, lo que diga la solicitud.</summary>
    public bool Edita(string grupo) => !EsCorreccion || (Original?.Edita(grupo) ?? false);

    public bool MuestraSimulador => !EsCorreccion || (Original is not null && Bloqueo is null && (Edita("Condiciones") || Edita("Linea")));

    public bool HayDatos => EsCorreccion ? Original is not null && Bloqueo is null : Simulacion is not null;

    public bool EsVivienda => Simulacion?.Resultado.IsHousing ?? Original?.IsSocialHousing is not null;

    /// <summary>Feature 028 (T020): el deudor de los productos que se recogen (al corregir, el de la solicitud).</summary>
    public Guid? SolicitanteElegido => EsCorreccion ? Original?.Applicant.PersonPublicId : Solicitante?.PublicId;

    public Guid? LineaElegida => Simulacion?.Entrada.CreditLinePublicId ?? Original?.Line.PublicId;

    /// <summary>
    /// La fecha esperada de desembolso de la simulación; al corregir sin simular, la fecha a la que se proyectaron las recogidas o, sin ellas, la fecha
    /// esperada guardada; nula, hoy.
    /// </summary>
    public DateOnly? FechaDeDesembolsoVisible =>
        Simulacion?.Resultado.DisbursementDate ?? Original?.PayoffSummary?.ProjectedDate ?? Original?.ExpectedDisbursementDate;

    /// <summary>La cuota regular del plan simulado: la que más se repite (la primera puede ser distinta por los días del primer período).</summary>
    public decimal? CuotaNuevaVisible => Simulacion?.Resultado.Installments.GroupBy(c => c.Total).MaxBy(g => g.Count())?.Key;

    public string LineaVisible => Simulacion?.Resultado.CreditLineCode ?? Original?.Line.Code ?? "—";

    public decimal MontoVisible => Simulacion?.Resultado.Amount ?? Original?.Amount ?? 0m;

    public string CuotasVisibles => Simulacion is { } s
        ? $"{s.Resultado.InstallmentCount} {TextosDeOriginacion.Periodicidad(s.Resultado.Periodicity).ToLowerInvariant()}"
        : Original is { } o ? $"{o.Installments} {TextosDeOriginacion.Periodicidad(o.Periodicity).ToLowerInvariant()}" : "—";

    public List<string> Faltan =>
    [
        .. !EsCorreccion && Solicitante is null ? ["el solicitante"] : Array.Empty<string>(),
        .. Oficina is null ? ["la oficina"] : Array.Empty<string>(),
        .. Compra is not null && Proveedor is null ? ["el proveedor del bien"] : Array.Empty<string>(),
        .. EsRadicada && string.IsNullOrWhiteSpace(MotivoDeEdicion) ? ["el motivo del cambio"] : Array.Empty<string>(),
    ];

    public async Task IniciarAsync()
    {
        using var carga = Carga.Iniciar();
        PuedeCrearPersona = await permisos.TieneAsync("Core.People.Create");
        var r = await inventario.ListarSucursalesAsync();
        Oficinas = r.Value ?? [];
        if (EsCorreccion) await CargarOriginalAsync();
        else if (Oficinas.Count == 1) Oficina = Oficinas[0].PublicId;
    }

    /// <summary>Abre con lo guardado: oficina, destino, forma de pago, capacidad, codeudores y las condiciones para el simulador.</summary>
    private async Task CargarOriginalAsync()
    {
        using var carga = CargaOriginal.Iniciar();
        var r = await originacion.SolicitudAsync(Id!.Value);
        if (!r.IsSuccess || r.Value is not { } o) { Bloqueo = r.ErrorMessage ?? "No se pudo leer la solicitud."; return; }
        Original = o;
        Paso = 2;
        if (o.Status is not (1 or 2 or 3 or 4) || o.EditableGroups.Count == 0)
        {
            Bloqueo = o.Radicada
                ? "Esta solicitud ya está radicada y la cooperativa (o su línea) no deja editarla sin devolverla: quien decide la devuelve para corregir."
                : "Esta solicitud ya no se puede corregir: sólo se corrige en borrador, cuando se devuelve para corregir o, si la cooperativa lo deja, radicada.";
            return;
        }
        if (o.UsesAdvancedTerms)
        {
            // 2026-11-27 (feature 028, T028): las recogidas ya no lo encienden (esta pantalla las corrige).
            Bloqueo = "Esta solicitud tiene condiciones que esta pantalla no maneja (cuotas extraordinarias, gracia o convenio de libranza). "
                + "Para no perderlas, anúlela y radique otra.";
            return;
        }
        RecogidasIniciales = o.Payoffs.Select(p => p.ComoMarcada()).OfType<RecogidaMarcada>().ToList();
        Oficina = o.Office?.PublicId;
        Destino = o.Purpose;
        FormaDePago = o.PaymentForm;
        Preferencia = o.PrepaymentPreference ?? 1;
        EsVis = o.IsSocialHousing ?? false;
        var solicitante = o.Parties.FirstOrDefault(p => p.Role == 1);
        Ingreso = solicitante?.MonthlyIncome;
        Gasto = solicitante?.MonthlyExpenses;
        Externas = solicitante?.ExternalInstallments;
        Codeudores.Clear();
        Codeudores.AddRange(o.Parties.Where(p => p.Role != 1).OrderBy(p => p.Order).Select(p => new Codeudor
        {
            Persona = p.Person.PersonPublicId, Nombre = p.Person.FullName, Rol = p.Role, Ingreso = p.MonthlyIncome, Gasto = p.MonthlyExpenses,
            Externas = p.ExternalInstallments,
        }));
        Inicial = new SimulacionRequest(o.Line.PublicId, o.Amount, o.Installments ?? 1, o.Periodicity, o.ExpectedDisbursementDate, o.FirstDueDate,
            AmortizationSystem: o.AmortizationSystem, PersonPublicId: o.Applicant.PersonPublicId);
        if (o.SubsidizedPurchase is { } compra)
        {
            CompraInicial = Compra = (compra.AssetValue, compra.OptionCode);
            Proveedor = compra.Supplier is { } p ? new PersonSearchPicker.PersonSearchItem { PublicId = p.PersonPublicId, FullName = p.FullName } : null;
        }
    }

    public void Volver() => navegacion.NavigateTo(EsCorreccion ? $"/cartera/solicitudes/{Id}" : "/cartera/solicitudes");

    public void TomarSimulacion((SimulacionRequest Entrada, SimulacionDto Resultado) simulacion)
    {
        Simulacion = simulacion;
        Paso = 2;
        Error = null;
        _clave = new ClaveDeOperacion();
    }

    public void TomarRecogidas(SeleccionDeRecogida seleccion) => Recogidas = seleccion;

    /// <summary>La persona simulada se propone como solicitante si todavía no hay uno (al corregir, el solicitante no cambia).</summary>
    public void TomarPersona(PersonSearchPicker.PersonSearchItem? persona)
    {
        if (!EsCorreccion && persona is not null && Solicitante is null) Solicitante = persona;
    }

    public void CrearPersona(string termino)
    {
        DocumentoInicial = termino.All(char.IsDigit) ? termino : null;
        MostrarPersona = true;
    }

    public async Task PersonaGuardadaAsync(Guid publicId)
    {
        MostrarPersona = false;
        var r = await personas.ObtenerAsync(publicId);
        if (r.IsSuccess && r.Value is { } p)
            Solicitante = new PersonSearchPicker.PersonSearchItem { PublicId = p.PublicId, IdentificationNumber = p.TaxId, FullName = p.NombreVisible };
    }

    public void AgregarCodeudor()
    {
        var titular = EsCorreccion ? Original?.Applicant.PersonPublicId : Solicitante?.PublicId;
        if (CodeudorElegido is not { } c || Codeudores.Any(x => x.Persona == c.PublicId) || c.PublicId == titular) return;
        Codeudores.Add(new Codeudor { Persona = c.PublicId, Nombre = c.FullName });
        CodeudorElegido = null;
    }

    public async Task GuardarAsync()
    {
        if (Oficina is null) return;
        Guid solicitante;
        if (EsCorreccion)
        {
            if (Original is null) return;
            solicitante = Original.Applicant.PersonPublicId;
        }
        else
        {
            if (Solicitante is null || Simulacion is null) return;
            solicitante = Solicitante.PublicId;
        }
        using var carga = Guardado.Iniciar();
        Error = null;
        var solicitud = new SolicitudRequest
        {
            ApplicantPersonPublicId = solicitante, OfficePublicId = Oficina.Value,
            Purpose = string.IsNullOrWhiteSpace(Destino) ? null : Destino.Trim(), PaymentForm = FormaDePago, PrepaymentPreference = Preferencia,
            ApplicantCapacity = new CapacidadRequest(Ingreso, Gasto, Externas),
            CoDebtors = Codeudores.Select(c => new ParteDeSolicitudRequest(c.Persona, c.Ingreso, c.Gasto, c.Externas, c.Rol)).ToList(),
        };
        if (Simulacion is { } sim)
        {
            var e = sim.Entrada;
            solicitud.CreditLinePublicId = e.CreditLinePublicId;
            solicitud.Amount = e.Amount;
            solicitud.Installments = e.Installments;
            solicitud.Periodicity = e.Periodicity;
            solicitud.ExpectedDisbursementDate = e.DisbursementDate;
            solicitud.FirstDueDate = e.FirstDueDate;
            solicitud.AmortizationSystem = e.AmortizationSystem;
            solicitud.SimulationSha256 = sim.Resultado.SimulationSha256;
            solicitud.IsSocialHousing = sim.Resultado.IsHousing ? EsVis : null;
        }
        else if (Original is { } o)
        {
            // Sin simular de nuevo, quedan las condiciones guardadas.
            solicitud.CreditLinePublicId = o.Line.PublicId;
            solicitud.Amount = o.Amount;
            solicitud.Installments = o.Installments ?? 1;
            solicitud.Periodicity = o.Periodicity;
            solicitud.ExpectedDisbursementDate = o.ExpectedDisbursementDate;
            solicitud.FirstDueDate = o.FirstDueDate;
            solicitud.AmortizationSystem = o.AmortizationSystem;
            solicitud.IsSocialHousing = o.IsSocialHousing is null ? null : EsVis;
        }
        if (Compra is { } elegida)
        {
            solicitud.AssetValue = elegida.Valor;
            solicitud.DiscountOptionCode = elegida.Opcion;
            solicitud.SupplierPersonPublicId = Proveedor?.PublicId;
        }
        if (Original is { } original)
        {
            // La pantalla no elige seguros ni excepción: se mandan los que tiene.
            solicitud.Insurances = original.Insurances.Count > 0 ? original.Insurances : null;
            solicitud.PolicyExceptionRequested = original.PolicyExceptionRequested;
            solicitud.PolicyExceptionReason = original.PolicyExceptionReason;
        }
        else
        {
            solicitud.Insurances = Simulacion?.Entrada.Insurances;
        }

        // Feature 028 (T028): lo que recoge, con su proyección. Al corregir sin poder cambiar las recogidas (o sin haber visto la tabla, que pide
        // Lending.Payoffs.Read), se mandan las que tiene, tal cual, para no quitarlas.
        if (EsCorreccion && Original is { } conRecogidas && (!Edita("Recogidas") || Recogidas is null))
        {
            solicitud.Payoffs = conRecogidas.Payoffs.Count > 0 ? conRecogidas.Payoffs.Select(p => p.ComoPedido()).ToList() : null;
            solicitud.PayoffProjection = conRecogidas.PayoffSummary is { } resumen
                ? new ProyeccionDeRecogidaRequest(resumen.ProjectedDate, null)
                : null;
        }
        else if (Recogidas is { } recogidas)
        {
            solicitud.Payoffs = recogidas.Marcadas.Count > 0 ? recogidas.Pedido.ToList() : null;
            solicitud.PayoffProjection = recogidas.Marcadas.Count > 0
                ? new ProyeccionDeRecogidaRequest(recogidas.FechaProyectada, recogidas.InformacionHasta)
                : null;
        }
        var r = !EsCorreccion
            ? await originacion.CrearAsync(solicitud, _clave)
            : EsRadicada
                ? await originacion.EditarRadicadaAsync(Id!.Value, solicitud, Original!.RowVersion, MotivoDeEdicion!.Trim(), _clave)
                : await originacion.ActualizarAsync(Id!.Value, solicitud, Original!.RowVersion, _clave);
        SinAutorizacion = Personas.AutorizacionFaltante.De(r);
        if (!r.IsSuccess || r.Value is null) { Error = string.Join(" ", LineasDeCreditoClient.Explicar(r)); return; }
        await notification.SuccessAsync(!EsCorreccion ? "Borrador guardado: adjunte los documentos y radique."
            : EsRadicada ? "Cambios guardados: se volvieron a correr las validaciones y el enrutamiento."
            : "Corrección guardada: revise los documentos y vuelva a radicar.");
        navegacion.NavigateTo($"/cartera/solicitudes/{r.Value.PublicId}");
    }
}
