namespace IngenIA365ERP.Shared.Tests;

/// <summary>Detiene las respuestas del servidor de prueba hasta que la prueba las deja pasar: así se ve lo que hay en pantalla mientras tanto.</summary>
internal sealed class PuertaDeRespuestas(HttpMessageHandler servidor) : DelegatingHandler(servidor)
{
    private TaskCompletionSource _abierta = Nueva();

    public void Abrir() => _abierta.TrySetResult();

    public void Cerrar() => _abierta = Nueva();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        await _abierta.Task.WaitAsync(ct);
        return await base.SendAsync(request, ct);
    }

    private static TaskCompletionSource Nueva() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
