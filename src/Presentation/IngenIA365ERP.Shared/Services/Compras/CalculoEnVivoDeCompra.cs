using IngenIA365ERP.Shared.Models.Compras;

namespace IngenIA365ERP.Shared.Services.Compras;

/// <summary>
/// 2026-12-10 (pedido del dueño): los impuestos y los totales de la compra mientras se digita, como la cotización (<c>EditorDelCiclo</c>):
/// se calcula <see cref="EsperaEnMilisegundos"/> después del último cambio y una respuesta de un cambio ya superado se descarta. La pantalla
/// cuenta sus cambios y pasa el número: lo calculado vale mientras sea más nuevo que lo guardado (<see cref="EsMasNuevoQue"/>). (nuevo)
/// </summary>
public sealed class CalculoEnVivoDeCompra(ComprasClient compras, Func<Func<Task>, Task> invocar, Action refrescar) : IDisposable
{
    public const int EsperaEnMilisegundos = 500;

    private CancellationTokenSource? _espera;
    private int _ultimaPedida = -1;

    /// <summary>El último cálculo bueno (nulo si no hay o si lo enviado no se podía calcular todavía).</summary>
    public CalculoDeCompraDto? Ultimo { get; private set; }

    /// <summary>De qué cambio es <see cref="Ultimo"/>.</summary>
    public int VersionCalculada { get; private set; } = -1;

    public bool Calculando { get; private set; }

    /// <summary>Lo que respondió el servidor si no pudo calcular (el mismo error que daría guardar).</summary>
    public string? Error { get; private set; }

    /// <summary>Lo calculado es de un cambio posterior a <paramref name="version"/> (lo guardado): manda sobre el documento.</summary>
    public bool EsMasNuevoQue(int version) => Ultimo is not null && VersionCalculada > version;

    /// <summary>
    /// Programa el cálculo del cambio <paramref name="version"/>. <paramref name="armar"/> da el borrador al momento de calcular (nulo si
    /// todavía no hay qué calcular: sin tipo, sin proveedor o sin líneas) y el borrador guardado del que parte, si lo hay.
    /// </summary>
    public void Programar(int version, Func<(Guid? Documento, BorradorDeCompraRequest? Pedido)> armar)
    {
        _espera?.Cancel();
        _espera = new CancellationTokenSource();
        var token = _espera.Token;
        _ultimaPedida = version;
        _ = invocar(async () =>
        {
            try { await Task.Delay(EsperaEnMilisegundos, token); }
            catch (TaskCanceledException) { return; }
            await CalcularAsync(version, armar, token);
        });
    }

    /// <summary>Lo calculado ya no aplica (otra compra, o lo guardado lo reemplazó).</summary>
    public void Limpiar()
    {
        _espera?.Cancel();
        Ultimo = null;
        Error = null;
        VersionCalculada = -1;
        Calculando = false;
    }

    private async Task CalcularAsync(int version, Func<(Guid? Documento, BorradorDeCompraRequest? Pedido)> armar, CancellationToken token)
    {
        var (documento, pedido) = armar();
        if (pedido is null)
        {
            Ultimo = null;
            Error = null;
            VersionCalculada = version;
            refrescar();
            return;
        }
        Calculando = true;
        refrescar();
        try
        {
            var r = await compras.CalcularAsync(documento, pedido, token);
            if (token.IsCancellationRequested || version != _ultimaPedida) return;
            if (r.IsSuccess && r.Value is not null)
            {
                Ultimo = r.Value;
                VersionCalculada = version;
                Error = null;
            }
            else
            {
                Error = r.ErrorMessage ?? "No se pudieron calcular los impuestos.";
            }
        }
        catch (OperationCanceledException)
        {
            // Un cambio más nuevo canceló este cálculo: su resultado ya no sirve y el siguiente lo reemplaza.
            return;
        }
        finally
        {
            if (version == _ultimaPedida) Calculando = false;
            refrescar();
        }
    }

    public void Dispose()
    {
        _espera?.Cancel();
        _espera?.Dispose();
    }
}
