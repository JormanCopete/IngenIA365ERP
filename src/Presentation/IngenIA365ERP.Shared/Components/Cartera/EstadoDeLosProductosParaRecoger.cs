using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Nomina;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Cartera;

/// <summary>Lo que «Productos que recoge» necesita saber del crédito nuevo (o de la solicitud que se corrige).</summary>
/// <param name="Inicial">Lo que la solicitud ya recogía, para abrir con eso marcado.</param>
/// <param name="SoloLectura">Se ve, pero no se marca ni se cambia.</param>
public sealed record DatosParaRecoger(Guid? Persona, Guid? Linea, decimal? Monto, decimal? CuotaNueva, DateOnly? FechaDeDesembolso, Guid? SolicitudExcluida,
    IReadOnlyList<RecogidaMarcada>? Inicial, bool SoloLectura);

/// <summary>
/// La lógica de «Productos que recoge»: consultar los productos del deudor a la fecha proyectada, marcarlos con su modo, su valor y su cuota causada,
/// resumir e imprimir. <c>ProductosParaRecoger.razor</c> y la versión con el kit sólo dibujan (feature 036, T441: «partir sin cambiar nada»).
/// </summary>
public sealed class EstadoDeLosProductosParaRecoger(RecogidasClient recogidas, DescargaDeArchivos descargas, INotificationService notification)
{
    private DatosParaRecoger _datos = new(null, null, null, null, null, null, null, false);
    private EventCallback<SeleccionDeRecogida> _alCambiar;
    private bool _inicialTomada;
    private (Guid? Persona, Guid? Linea, DateOnly? Fecha) _consultado;
    private (decimal? Monto, decimal? Cuota) _avisado;

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Impresion { get; } = new();
    public List<RecogidaMarcada> Marcadas { get; } = [];
    public HashSet<Guid> Abiertos { get; } = [];
    public ProductosParaRecogerDto? Respuesta { get; private set; }
    public ResumenDeRecogidaDto Resumen { get; private set; } = new(0m, null, 0m, null, []);

    /// <summary>La fecha proyectada de desembolso; cambiarla no vuelve a liquidar hasta que se pulsa «Simular».</summary>
    public DateOnly Fecha { get; set; } = Hoy;

    public bool FechaVieja { get; set; }
    public string? Error { get; private set; }

    public static DateOnly Hoy => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>
    /// Toma los datos del crédito nuevo. Consulta si cambió el deudor, la línea o la fecha; con otro monto u otra cuota sólo rehace el resumen.
    /// </summary>
    public async Task TomarAsync(DatosParaRecoger datos, EventCallback<SeleccionDeRecogida> alCambiar)
    {
        _datos = datos;
        _alCambiar = alCambiar;
        var recienTomada = false;
        if (!_inicialTomada && _datos.Inicial is { Count: > 0 } inicial)
        {
            Marcadas.AddRange(inicial);
            _inicialTomada = recienTomada = true;
        }
        // Otra persona, otra línea u otra fecha de desembolso de la simulación: se vuelve a consultar. El monto y la cuota sólo cambian el resumen.
        if (_consultado != (_datos.Persona, _datos.Linea, _datos.FechaDeDesembolso))
        {
            _consultado = (_datos.Persona, _datos.Linea, _datos.FechaDeDesembolso);
            Fecha = _datos.FechaDeDesembolso is { } f && f >= Hoy ? f : Hoy;
            if (_datos.Persona is not null) await ConsultarAsync();
            else { Respuesta = null; Marcadas.Clear(); await AvisarAsync(); }
        }
        else if (recienTomada || _avisado != (_datos.Monto, _datos.CuotaNueva))
        {
            // Otro monto u otra cuota (se volvió a simular con la misma fecha), o lo que ya recogía llegó después de consultar: el neto cambia y quien la
            // contiene lo muestra. No se vuelve a liquidar.
            await AvisarAsync();
        }
    }

    /// <summary>Trae los productos del deudor liquidados a la fecha proyectada.</summary>
    public async Task ConsultarAsync()
    {
        if (_datos.Persona is not { } persona) return;
        using var carga = Carga.Iniciar();
        Error = null;
        // Sin lo marcado: el resumen sale aquí (Resumir) y un marcado que ya no es del deudor no tumba la consulta.
        var r = await recogidas.ProductosAsync(Pedido(persona) with { Selected = null });
        if (!r.IsSuccess || r.Value is not { } respuesta)
        {
            Error = r.ErrorMessage ?? "No se pudieron leer los productos del deudor.";
            Respuesta = null;
            return;
        }
        Respuesta = respuesta;
        FechaVieja = false;
        if (_datos.SoloLectura)
        {
            // Sólo se ve: lo marcado queda como está, con el valor de ahora si el producto sigue entre los del deudor.
            var todos = respuesta.Products.ToDictionary(p => p.ProductPublicId);
            for (var i = 0; i < Marcadas.Count; i++)
                if (todos.TryGetValue(Marcadas[i].ProductPublicId, out var producto))
                    Marcadas[i] = Marcadas[i] with { ToPayOff = producto.ParaRecoger(Marcadas[i].InstallmentTreatment) };
            await AvisarAsync();
            return;
        }
        // Lo marcado que ya no se puede recoger (otra fecha, otra línea) se desmarca; lo demás toma el valor de ahora.
        var vigentes = respuesta.Products.Where(p => p.Eligible).ToDictionary(p => p.ProductPublicId);
        // 2026-11-27 (T072): la elección de la cuota causada sólo se conserva si el crédito la sigue dejando elegir.
        var siguen = Marcadas.Where(m => vigentes.ContainsKey(m.ProductPublicId) && vigentes[m.ProductPublicId].AdmittedModes.Contains(m.Mode))
            .Select(m =>
            {
                var p = vigentes[m.ProductPublicId];
                return p.CuotaElegible ? m with { ToPayOff = p.ParaRecoger(m.InstallmentTreatment) } : m with { ToPayOff = p.ToPayOff, InstallmentTreatment = null, Kind = p.Kind };
            }).ToList();
        var quitadas = Marcadas.Count - siguen.Count;
        Marcadas.Clear();
        Marcadas.AddRange(siguen);
        if (quitadas > 0)
            await notification.WarningAsync(quitadas == 1
                ? "Un producto marcado ya no se puede recoger con estas condiciones y se desmarcó."
                : $"{quitadas} productos marcados ya no se pueden recoger con estas condiciones y se desmarcaron.");
        await AvisarAsync();
    }

    private ProductosParaRecogerRequest Pedido(Guid persona) => new(persona, _datos.Linea, Fecha, null,
        Marcadas.Select(m => m.ComoPedido()).ToList(), _datos.Monto is { } monto && monto > 0m ? new CreditoNuevoDeRecogidaRequest(monto, _datos.CuotaNueva) : null,
        _datos.SolicitudExcluida);

    public RecogidaMarcada? Marcada(Guid producto) => Marcadas.FirstOrDefault(m => m.ProductPublicId == producto);

    public async Task MarcarAsync(ProductoParaRecogerDto p, bool marcar)
    {
        if (_datos.SoloLectura) return;
        Marcadas.RemoveAll(m => m.ProductPublicId == p.ProductPublicId);
        if (marcar && p.Eligible)
        {
            var modo = p.AdmittedModes.Contains(TextosDeRecogida.ModoTotal) ? TextosDeRecogida.ModoTotal : p.AdmittedModes.FirstOrDefault();
            // 2026-11-27 (feature 028, E3): una cuenta se marca por cuotas si lo admite (si no, abono, con el valor por digitar).
            if (p.EsCuenta) modo = p.AdmittedModes.Contains(TextosDeRecogida.ModoCuotas) && p.ToPayOff > 0m ? TextosDeRecogida.ModoCuotas : p.AdmittedModes.FirstOrDefault();
            // 2026-11-27 (feature 028, E4, T089): una factura va por su número.
            Marcadas.Add(new RecogidaMarcada(p.ProductPublicId, p.Number, modo, modo == TextosDeRecogida.ModoParcial ? p.ToPayOff : null, p.ToPayOff, Kind: p.Kind,
                Reference: p.Reference));
        }
        await AvisarAsync();
    }

    public async Task CambiarModoAsync(ProductoParaRecogerDto p, int modo)
    {
        var i = Marcadas.FindIndex(m => m.ProductPublicId == p.ProductPublicId);
        if (i < 0 || !p.AdmittedModes.Contains(modo)) return;
        Marcadas[i] = Marcadas[i] with
        {
            Mode = modo,
            Amount = modo == TextosDeRecogida.ModoParcial ? Marcadas[i].Amount ?? p.ToPayOff : modo == TextosDeRecogida.ModoAbono ? Marcadas[i].Amount : null,
        };
        await AvisarAsync();
    }

    /// <summary>2026-11-27 (feature 028, E2, T072): con «Preguntar», incluir la cuota causada o dejarla a su canal.</summary>
    public async Task CambiarTratamientoAsync(ProductoParaRecogerDto p, int tratamiento)
    {
        var i = Marcadas.FindIndex(m => m.ProductPublicId == p.ProductPublicId);
        if (i < 0 || _datos.SoloLectura || !p.CuotaElegible) return;
        Marcadas[i] = Marcadas[i] with { InstallmentTreatment = tratamiento, ToPayOff = p.ParaRecoger(tratamiento) };
        await AvisarAsync();
    }

    public async Task CambiarValorAsync(ProductoParaRecogerDto p, decimal? valor)
    {
        var i = Marcadas.FindIndex(m => m.ProductPublicId == p.ProductPublicId);
        if (i < 0) return;
        if (valor is not > 0m)
        {
            await notification.WarningAsync(p.EsCuenta ? "El valor del abono es mayor que cero." : "El valor parcial es mayor que cero.");
            return;
        }
        if (!p.EsCuenta && valor > p.ToPayOff)
        {
            await notification.WarningAsync(p.EsFactura
                ? $"El valor parcial pasa de lo pendiente de la factura {p.Number}: se toma {TextosDeRecogida.Pesos(p.ToPayOff)}."
                : $"El valor parcial pasa de lo que cuesta recoger el crédito {p.Number}: se toma {TextosDeRecogida.Pesos(p.ToPayOff)}.");
            valor = p.ToPayOff;
        }
        Marcadas[i] = Marcadas[i] with { Amount = valor };
        await AvisarAsync();
    }

    public void Alternar(Guid producto)
    {
        if (!Abiertos.Remove(producto)) Abiertos.Add(producto);
    }

    private void Resumir() =>
        Resumen = SeleccionDeRecogida.Resumir(Respuesta?.Products ?? [], Marcadas, _datos.Monto is > 0m ? _datos.Monto : null, _datos.CuotaNueva);

    private async Task AvisarAsync()
    {
        _avisado = (_datos.Monto, _datos.CuotaNueva);
        Resumir();
        await _alCambiar.InvokeAsync(new SeleccionDeRecogida(Marcadas.ToList(), Resumen, Respuesta?.Date ?? Fecha, Respuesta?.RecordedAsOf));
    }

    public async Task ImprimirAsync()
    {
        if (_datos.Persona is not { } persona || Respuesta is null) return;
        using var carga = Impresion.Iniciar();
        // Para imprimir sí va lo marcado (el PDF trae su resumen), sólo lo que la consulta trajo.
        var deLaConsulta = Respuesta.Products.Select(p => p.ProductPublicId).ToHashSet();
        var r = await recogidas.SimulacionEnPdfAsync(Pedido(persona) with
        {
            ProjectedDisbursementDate = Respuesta.Date,
            Selected = Marcadas.Where(m => deLaConsulta.Contains(m.ProductPublicId)).Select(m => m.ComoPedido()).ToList(),
        });
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo generar el PDF de la simulación."); return; }
        await descargas.GuardarAsync(r.Value.Nombre, r.Value.TipoContenido, r.Value.Contenido);
    }
}
