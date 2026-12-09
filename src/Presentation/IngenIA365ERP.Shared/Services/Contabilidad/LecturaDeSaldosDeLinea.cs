namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// 2026-12-09 (feature 035, entrega E): la lectura de los saldos de la línea que se digita, común a la fila de saldos del comprobante y al medio renglón de
/// la nota de ajuste. Espera un momento de silencio (300 ms) antes de consultar, descarta la respuesta si la línea cambió entretanto y, mientras consulta,
/// deja el saldo anterior de la misma cuenta para que la línea no parpadee con cada tecla. Los saldos son los contabilizados a la fecha, por naturaleza de
/// la cuenta: informativos. (nuevo)
/// </summary>
public sealed class LecturaDeSaldosDeLinea : IDisposable
{
    private string? _clave;
    private CancellationTokenSource? _espera;

    /// <summary>Los saldos leídos; nulos mientras se consulta una cuenta distinta o sin cuenta.</summary>
    public SaldosDeLaLineaDto? Saldos { get; private set; }

    /// <summary>Lo que dijo el servidor si no pudo leerlos.</summary>
    public string? Error { get; private set; }

    /// <summary>
    /// Pide los saldos de la cuenta <paramref name="cuenta"/> con sus dimensiones. Si es lo mismo que ya se pidió, no hace nada; si no, consulta tras la
    /// espera y llama a <paramref name="alLlegar"/> cuando hay respuesta (para repintar).
    /// </summary>
    public void Pedir(IFuenteDeSaldosContables fuente, Guid? cuenta, string? codigoDeCuenta, DateOnly fecha, Guid? tercero, string? tipoCruce,
        string? numeroCruce, Guid? centro, Func<Task> alLlegar)
    {
        ArgumentNullException.ThrowIfNull(fuente);
        ArgumentNullException.ThrowIfNull(alLlegar);
        var cruce = !string.IsNullOrWhiteSpace(tipoCruce) && !string.IsNullOrWhiteSpace(numeroCruce);
        var clave = cuenta is { } c ? $"{c}|{fecha:yyyyMMdd}|{tercero}|{(cruce ? tipoCruce : null)}|{(cruce ? numeroCruce : null)}|{centro}" : null;
        if (clave == _clave) return;
        _clave = clave;
        Error = null;
        if (clave is null || Saldos?.AccountCode != codigoDeCuenta) Saldos = null;
        if (clave is null)
        {
            _espera?.Cancel();
            return;
        }
        _ = ConsultarAsync(fuente, cuenta!.Value, fecha, tercero, cruce ? tipoCruce : null, cruce ? numeroCruce : null, centro, clave, alLlegar);
    }

    private async Task ConsultarAsync(IFuenteDeSaldosContables fuente, Guid cuenta, DateOnly fecha, Guid? tercero, string? tipoCruce, string? numeroCruce,
        Guid? centro, string clave, Func<Task> alLlegar)
    {
        _espera?.Cancel();
        _espera = new CancellationTokenSource();
        var token = _espera.Token;
        try
        {
            await Task.Delay(300, token);
            var r = await fuente.SaldosDeLaLineaAsync(cuenta, fecha, tercero, tipoCruce, numeroCruce, centro, token);
            if (token.IsCancellationRequested || clave != _clave) return;
            if (r.IsSuccess) Saldos = r.Value;
            else Error = r.ErrorMessage ?? "No se pudo consultar el saldo.";
            await alLlegar();
        }
        catch (OperationCanceledException)
        {
            // Cambió la línea: esta consulta ya no sirve y no se pinta nada.
            return;
        }
    }

    public void Dispose()
    {
        _espera?.Cancel();
        _espera?.Dispose();
    }
}
