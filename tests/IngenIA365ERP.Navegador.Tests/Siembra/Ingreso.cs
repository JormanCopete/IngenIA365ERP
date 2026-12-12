using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using IngenIA365ERP.Navegador.Tests.Infraestructura;

namespace IngenIA365ERP.Navegador.Tests.Siembra;

/// <summary>Deja a un usuario de la corrida con segundo factor (TOTP) inscrito, para que pueda entrar por la pantalla.</summary>
public static class Ingreso
{
    /// <summary>
    /// Inscribe el TOTP de quien tiene <paramref name="token"/> (su sesión recién creada al aceptar la invitación) y devuelve
    /// el usuario con el secreto, que es con lo que el recorrido calcula el código de seis dígitos.
    /// </summary>
    public static async Task<Usuario> ConSegundoFactorAsync(HttpClient http, string token, string correo, string clave)
    {
        var inicio = await EnviarAsync(http, token, "/api/profile/mfa/enroll", new { });
        var secreto = inicio.GetProperty("secretBase32").GetString()
            ?? throw new InvalidOperationException("La inscripción del segundo factor no devolvió el secreto.");
        var usuario = new Usuario(correo, clave, secreto);
        await EnviarAsync(http, token, "/api/profile/mfa/confirm", new { code = usuario.CodigoTotp() });
        return usuario;
    }

    private static async Task<JsonElement> EnviarAsync(HttpClient http, string token, string url, object cuerpo)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(cuerpo) };
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var respuesta = await http.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        if (!respuesta.IsSuccessStatusCode) throw new InvalidOperationException($"POST {url} respondió {(int)respuesta.StatusCode}: {texto}");
        return string.IsNullOrWhiteSpace(texto) ? default : JsonSerializer.Deserialize<JsonElement>(texto);
    }
}
