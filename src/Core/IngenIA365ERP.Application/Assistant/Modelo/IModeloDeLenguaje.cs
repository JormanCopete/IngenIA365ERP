using IngenIA365ERP.Domain.Assistant;

namespace IngenIA365ERP.Application.Assistant.Modelo;

/// <summary>
/// El puerto al modelo de lenguaje (feature 041, plan §3.2). Neutro: quien lo usa no sabe qué proveedor responde. Lo implementa
/// <c>IngenIA365ERP.LanguageModels</c>, el único proyecto que conoce la biblioteca del proveedor.
/// </summary>
public interface IModeloDeLenguaje
{
    /// <summary>¿Hay con qué responder (la llave de la plataforma o el modelo simulado)?</summary>
    bool Disponible { get; }

    /// <summary>Una llamada al modelo: los pedazos de texto a medida que llegan y, al final, la respuesta completa.</summary>
    IAsyncEnumerable<EventoDelModelo> ResponderAsync(PeticionAlModelo peticion, CancellationToken ct);
}

/// <param name="InstruccionesFijas">Iguales para todas las cooperativas: van en la caché del proveedor. Nada variable entra aquí.</param>
/// <param name="Usuario">Lo de quien pregunta, después de la marca de caché.</param>
public sealed record PeticionAlModelo(
    string Modelo, string InstruccionesFijas, string Usuario, IReadOnlyList<HerramientaDelModelo> Herramientas, IReadOnlyList<TurnoDelModelo> Turnos, int MaximoDeSalida);

/// <summary>Una herramienta que el modelo puede pedir; <paramref name="EsquemaJson"/> es el JSON Schema de su entrada (un objeto).</summary>
public sealed record HerramientaDelModelo(string Nombre, string Descripcion, string EsquemaJson);

public enum PapelDelTurno { Usuario, Asistente }

public sealed record TurnoDelModelo(PapelDelTurno Papel, IReadOnlyList<BloqueDelModelo> Bloques)
{
    public static TurnoDelModelo Usuario(string texto) => new(PapelDelTurno.Usuario, [new BloqueDeTexto(texto)]);
    public static TurnoDelModelo Asistente(string texto) => new(PapelDelTurno.Asistente, [new BloqueDeTexto(texto)]);
}

public abstract record BloqueDelModelo;
public sealed record BloqueDeTexto(string Texto) : BloqueDelModelo;
public sealed record BloqueDeHerramienta(string Id, string Nombre, string EntradaJson) : BloqueDelModelo;
public sealed record BloqueDeResultado(string Id, string Contenido, bool EsError) : BloqueDelModelo;

/// <summary>Un bloque propio del proveedor (lo que pensó), que se le devuelve sin tocar dentro de la misma respuesta.</summary>
public sealed record BloqueOpaco(string Json) : BloqueDelModelo;

public enum MotivoDeParada { Terminado, PideHerramienta, LimiteDeSalida, Negativa, Otro }

public abstract record EventoDelModelo;
public sealed record PedazoDeTexto(string Texto) : EventoDelModelo;
public sealed record RespuestaDelModelo(IReadOnlyList<BloqueDelModelo> Bloques, MotivoDeParada Motivo, ConsumoDelModelo Consumo) : EventoDelModelo;

/// <summary>El modelo no respondió. <see cref="Codigo"/> es para el registro; al usuario se le dice con un mensaje llano.</summary>
public sealed class ModeloNoDisponibleException(string codigo, string mensaje, Exception? interna = null) : Exception(mensaje, interna)
{
    public string Codigo { get; } = codigo;
}
