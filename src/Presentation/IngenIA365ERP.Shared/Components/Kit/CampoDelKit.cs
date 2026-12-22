using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Kit;

/// <summary>
/// Feature 036 (etapa 3, T301 y T322): lo que todo campo del kit tiene igual, para que una pantalla no lo arme a mano y cada campo lo
/// cumpla sin pensarlo.
/// <list type="bullet">
/// <item><b>Rótulo</b> encima del campo y unido a él (<c>label for</c>), con el asterisco de obligatorio.</item>
/// <item><b>F1</b>: <see cref="Ayuda"/> va en <c>data-ayuda</c> del envoltorio, que <c>teclado.js</c> busca con <c>closest</c>.</item>
/// <item><b>Enter avanza</b> y <b>al entrar se selecciona</b> lo escrito: lo hace <c>teclado.js</c> con todo campo de texto de una zona;
/// el kit no lo estorba (no toma Enter ni pone <c>data-enter</c>).</item>
/// <item><b>Error</b>: <see cref="Error"/> pinta el campo, dice el motivo debajo y lo marca <c>aria-invalid</c> para el lector de pantalla.
/// Nunca se calla (Principio IX).</item>
/// </list>
/// Lo que la pantalla le pase de más (<c>data-lector</c>, <c>data-siguiente</c>, <c>data-sin-seleccion</c>…) va al control mismo.
/// </summary>
public abstract class CampoDelKitBase : ComponentBase
{
    private static int _contador;
    private string? _idPropio;

    /// <summary>El rótulo encima del campo; en una casilla o un interruptor, al lado.</summary>
    [Parameter] public string? Etiqueta { get; set; }

    /// <summary>La explicación que muestra F1.</summary>
    [Parameter] public string? Ayuda { get; set; }

    /// <summary>Una línea de apoyo bajo el campo. Mientras haya error se ve el error en su lugar.</summary>
    [Parameter] public string? Nota { get; set; }

    /// <summary>El error del campo, en palabras de la persona. Vacío o nulo: sin error.</summary>
    [Parameter] public string? Error { get; set; }

    [Parameter] public bool Obligatorio { get; set; }

    [Parameter] public bool Deshabilitado { get; set; }

    [Parameter] public bool SoloLectura { get; set; }

    /// <summary>
    /// Ocupa toda la fila de la rejilla de campos: una dirección o una observación no caben en media columna. Sin decirlo, el campo
    /// decide (una nota ocupa la fila; los demás, una columna).
    /// </summary>
    [Parameter] public bool? Ancho { get; set; }

    /// <summary>El id del control. Sin él, el kit pone uno propio para unir el rótulo con el campo.</summary>
    [Parameter] public string? Id { get; set; }

    [Parameter] public string? Placeholder { get; set; }

    /// <summary>Atributos para el control mismo: las marcas de la capa de teclado.</summary>
    [Parameter(CaptureUnmatchedValues = true)] public IReadOnlyDictionary<string, object>? Otros { get; set; }

    public string IdDelCampo => !string.IsNullOrWhiteSpace(Id)
        ? Id
        : _idPropio ??= "kit-" + Interlocked.Increment(ref _contador).ToString(CultureInfo.InvariantCulture);

    public string IdDelError => IdDelCampo + "-error";

    /// <summary>El id del rótulo, que nombra al control (aria-labelledby).</summary>
    public string IdDelRotulo => IdDelCampo + "-rotulo";

    /// <summary>La casilla y el interruptor llevan el rótulo al lado, puesto por su motor: no hay rótulo del marco que los nombre.</summary>
    protected virtual bool RotuloAlLado => false;

    public bool OcupaLaFila => Ancho ?? AnchoPorDefecto;

    /// <summary>Si el campo ocupa la fila cuando la pantalla no lo dice.</summary>
    protected virtual bool AnchoPorDefecto => false;

    /// <summary>El error que se ve: el del propio campo (lo escrito no se entiende, la búsqueda falló) o el que dijo la pantalla.</summary>
    public string? ErrorAMostrar => string.IsNullOrWhiteSpace(ErrorPropio) ? Error : ErrorPropio;

    /// <summary>La nota que se ve: la del propio campo (está buscando) o la que dijo la pantalla.</summary>
    public string? NotaAMostrar => string.IsNullOrWhiteSpace(NotaPropia) ? Nota : NotaPropia;

    public bool ConError => !string.IsNullOrWhiteSpace(ErrorAMostrar);

    /// <summary>Un error que el campo descubre solo.</summary>
    protected virtual string? ErrorPropio => null;

    /// <summary>Una nota que el campo pone solo mientras espera.</summary>
    protected virtual string? NotaPropia => null;

    /// <summary>La clase de Syncfusion que pinta el campo en rojo.</summary>
    protected string? ClaseDelMotor => ConError ? "e-error" : null;

    /// <summary>
    /// Los atributos del control: los que puso la pantalla, más la marca de error y de obligatorio que lee el lector de pantalla. El
    /// control se llama como su rótulo (036): Syncfusion le pone aria-label «datepicker» o «textbox», que tapaba el rótulo en español,
    /// y en el selector de fecha no se deja cambiar; aria-labelledby manda sobre aria-label.
    /// </summary>
    protected Dictionary<string, object> AtributosDelControl()
    {
        var atributos = Otros is null ? new Dictionary<string, object>() : new Dictionary<string, object>(Otros);
        if (!RotuloAlLado && Etiqueta is { Length: > 0 } && !atributos.ContainsKey("aria-label") && !atributos.ContainsKey("aria-labelledby"))
            atributos["aria-labelledby"] = IdDelRotulo;
        if (ConError)
        {
            atributos["aria-invalid"] = "true";
            atributos["aria-describedby"] = IdDelError;
        }
        if (Obligatorio) atributos["aria-required"] = "true";
        return atributos;
    }
}

/// <summary>Un campo del kit con un valor: se enlaza con <c>@bind-Valor</c>.</summary>
public abstract class CampoDelKit<TValor> : CampoDelKitBase
{
    [Parameter] public TValor Valor { get; set; } = default!;

    [Parameter] public EventCallback<TValor> ValorChanged { get; set; }

    protected Task CambiarAsync(TValor valor)
    {
        Valor = valor;
        return ValorChanged.InvokeAsync(valor);
    }
}
