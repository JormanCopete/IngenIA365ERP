using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IngenIA365ERP.Application.Assistant.Common;

/// <summary>
/// Un texto del usuario que no debe quedar en la auditoría ni en los registros (feature 041, FR-072): <c>AuditBehavior</c> copia el comando
/// entero, así que al serializarse sólo dice su largo y una huella (la que necesita la clave de operación para reconocer una repetición). El
/// texto se lee con <see cref="Leer"/>, que no es una propiedad a propósito.
/// </summary>
[JsonConverter(typeof(Convertidor))]
public sealed class TextoPrivado(string? texto)
{
    private readonly string _texto = texto ?? string.Empty;

    public string Leer() => _texto;

    public override string ToString() => $"[texto privado, {_texto.Length} caracteres]";

    public static implicit operator TextoPrivado(string? texto) => new(texto);

    private sealed class Convertidor : JsonConverter<TextoPrivado>
    {
        public override TextoPrivado Read(ref Utf8JsonReader lector, Type tipo, JsonSerializerOptions opciones) => new(lector.GetString());

        public override void Write(Utf8JsonWriter escritor, TextoPrivado valor, JsonSerializerOptions opciones)
        {
            escritor.WriteStartObject();
            escritor.WriteNumber("largo", valor._texto.Length);
            escritor.WriteString("huella", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(valor._texto)))[..16]);
            escritor.WriteEndObject();
        }
    }
}
