using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace IngenIA365ERP.Application.Integration.Inbound;

/// <summary>
/// Los secretos y los identificadores de los clientes de integración (feature 033, FR-004). Puro: sin base ni reloj.
/// <para>
/// El secreto son 32 bytes aleatorios (256 bits). Se guarda SHA-256 de una sal y el secreto: con esa entropía un hash lento no agrega
/// nada, porque nadie puede probar por fuerza bruta un espacio de 2^256. La comparación es en tiempo constante.
/// </para>
/// </summary>
public static class SecretosDeIntegracion
{
    /// <summary>El prefijo visible de un secreto: dice qué es si alguien lo encuentra pegado en un correo.</summary>
    public const string PrefijoDeSecreto = "isk_";

    public const string PrefijoDeCliente = "cli_";

    /// <summary>Un secreto nuevo, su sal, su huella y los caracteres que se muestran para reconocerlo.</summary>
    public static SecretoGenerado Generar()
    {
        var secreto = PrefijoDeSecreto + Base64Url(RandomNumberGenerator.GetBytes(32));
        var sal = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        return new SecretoGenerado(secreto, sal, Huella(sal, secreto), secreto[..10]);
    }

    /// <summary>Un <c>client_id</c> nuevo: <c>cli_</c> y 16 caracteres hexadecimales en minúsculas.</summary>
    public static string NuevoClientId() => PrefijoDeCliente + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();

    /// <summary>Un secreto de firma de webhook (no se guarda su huella: hay que poder firmar con él; va cifrado).</summary>
    public static string NuevoSecretoDeWebhook() => "whsec_" + Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string Huella(string sal, string secreto) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sal + ":" + secreto))).ToLowerInvariant();

    /// <summary>¿El secreto corresponde a la huella? En tiempo constante.</summary>
    public static bool Verificar(string? secreto, string sal, string huella)
    {
        if (string.IsNullOrEmpty(secreto) || secreto.Length > 200) return false;
        var calculada = Encoding.ASCII.GetBytes(Huella(sal, secreto));
        var guardada = Encoding.ASCII.GetBytes(huella.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(calculada, guardada);
    }

    /// <summary>
    /// ¿La dirección está en la lista? La lista son direcciones o redes CIDR separadas por coma; vacía admite cualquiera. Una entrada mal
    /// escrita no admite nada (se valida al guardar, pero aquí se falla cerrado).
    /// </summary>
    public static bool IpPermitida(string? lista, IPAddress? ip)
    {
        if (string.IsNullOrWhiteSpace(lista)) return true;
        if (ip is null) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        foreach (var entrada in Entradas(lista))
        {
            if (entrada.Contains('/'))
            {
                if (IPNetwork.TryParse(entrada, out var red) && red.Contains(ip)) return true;
            }
            else if (IPAddress.TryParse(entrada, out var una) && una.Equals(ip)) return true;
        }
        return false;
    }

    /// <summary>Las entradas de la lista que no son una dirección ni una red válida.</summary>
    public static IReadOnlyList<string> EntradasInvalidas(string? lista) =>
        string.IsNullOrWhiteSpace(lista)
            ? []
            : Entradas(lista).Where(e => e.Contains('/') ? !IPNetwork.TryParse(e, out _) : !IPAddress.TryParse(e, out _)).ToList();

    private static IEnumerable<string> Entradas(string lista) =>
        lista.Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <param name="Secreto">El secreto en claro: se muestra una vez y no se guarda.</param>
public sealed record SecretoGenerado(string Secreto, string Sal, string Huella, string Prefijo);
