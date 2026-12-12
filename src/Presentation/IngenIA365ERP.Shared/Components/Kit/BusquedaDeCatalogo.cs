namespace IngenIA365ERP.Shared.Components.Kit;

/// <summary>
/// Feature 036 (etapa 3, T319): lo que decide <see cref="SelectorDeCatalogo{TItem, TValor}"/> al buscar, fuera del componente para
/// probarlo sin navegador: desde cuántas letras se busca, que una búsqueda vieja no pise a la nueva, qué se dice cuando no hay
/// resultados y que un fallo se diga (Principio IX).
/// </summary>
public sealed class BusquedaDeCatalogo<TItem>
{
    private CancellationTokenSource? _actual;

    /// <summary>Desde cuántas letras se busca.</summary>
    public int MinimoDeLetras { get; set; } = 2;

    /// <summary>El fallo de la última búsqueda, en palabras de la persona; null si salió bien.</summary>
    public string? Error { get; private set; }

    /// <summary>Hay una búsqueda en curso.</summary>
    public bool Buscando { get; private set; }

    /// <summary>Lo que dice la lista cuando no tiene nada que mostrar.</summary>
    public string SinResultados { get; private set; } = "Escriba para buscar";

    /// <summary>
    /// Busca lo escrito. Devuelve las opciones que se muestran, o null si mientras tanto empezó otra búsqueda y ésta ya no cuenta.
    /// </summary>
    public async Task<IReadOnlyList<TItem>?> BuscarAsync(string? escrito, Func<string, CancellationToken, Task<IEnumerable<TItem>>> buscar)
    {
        var texto = escrito?.Trim() ?? "";
        _actual?.Cancel();
        if (texto.Length < MinimoDeLetras)
        {
            _actual = null;
            Buscando = false;
            SinResultados = $"Escriba al menos {MinimoDeLetras} letras";
            return [];
        }

        var esta = _actual = new CancellationTokenSource();
        Buscando = true;
        try
        {
            var encontrados = (await buscar(texto, esta.Token)).ToList();
            if (!ReferenceEquals(_actual, esta)) return null;
            Error = null;
            SinResultados = $"No hay resultados para «{texto}»";
            return encontrados;
        }
        catch (OperationCanceledException) when (esta.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex) when (ReferenceEquals(_actual, esta))
        {
            Error = "No se pudo buscar: " + ex.Message;
            SinResultados = "No se pudo buscar";
            return [];
        }
        catch (Exception) when (!ReferenceEquals(_actual, esta))
        {
            // Falló una búsqueda que otra más nueva ya reemplazó: lo que se ve es el resultado de la nueva.
            return null;
        }
        finally
        {
            if (ReferenceEquals(_actual, esta)) Buscando = false;
        }
    }
}
