using System.Text.Json;
using FluentValidation;
using IngenIA365ERP.Domain.Entities.Admin;

namespace IngenIA365ERP.Application.Identity.Profile.Preferencias;

/// <summary>
/// Lista blanca estricta de claves y valores.
///
/// <para>
/// Esta tabla la escribe el propio usuario sobre su propia fila, así que la
/// tentación es no validar. Pero el valor de <c>ui.tema</c> termina como
/// atributo del elemento raíz del documento y la página de inicio termina en
/// una navegación: sin lista blanca serían texto arbitrario del usuario puesto
/// en el HTML, y la tabla se convertiría además en un almacén libre por
/// usuario.
/// </para>
/// </summary>
public sealed class SaveMyPreferencesCommandValidator : AbstractValidator<SaveMyPreferencesCommand>
{
    /// <summary>Tope de favoritos. Sin límite, el JSON crece sin control.</summary>
    private const int MaximoFavoritos = 30;

    public SaveMyPreferencesCommandValidator()
    {
        RuleFor(x => x.Preferencias)
            .NotNull().WithMessage("No se recibió ninguna preferencia.")
            .Must(p => p.Count > 0).WithMessage("No se recibió ninguna preferencia.")
            .Must(p => p.Count <= 10).WithMessage("Demasiadas preferencias en una sola llamada.");

        // WithMessage de dos argumentos: en un RuleForEach el de uno recibe el
        // comando entero, no el elemento, y no da acceso a la clave.
        RuleForEach(x => x.Preferencias)
            .Must(par => UserSettingKeys.EsValida(par.Key))
            .WithMessage((_, par) => $"La preferencia '{par.Key}' no existe.")
            .Must(EsValorAdmitido)
            .WithMessage((_, par) => $"El valor de '{par.Key}' no es válido.");
    }

    private static bool EsValorAdmitido(KeyValuePair<string, string?> par)
    {
        // Vacío siempre vale: es la forma de volver al valor por defecto.
        if (string.IsNullOrEmpty(par.Value))
            return true;

        if (UserSettingKeys.ValoresAdmitidos.TryGetValue(par.Key, out var admitidos))
            return admitidos.Contains(par.Value);

        return par.Key switch
        {
            UserSettingKeys.PaginaInicio => EsRutaInterna(par.Value),
            UserSettingKeys.Favoritos => EsListaDeRutasInternas(par.Value),
            UserSettingKeys.Accesos => EsListaDeAccesos(par.Value),
            UserSettingKeys.Tablero => Tablero.TarjetasDelTablero.EsJsonValido(par.Value),
            UserSettingKeys.ColumnasEstadoDeCuenta or UserSettingKeys.ColumnasHojaEstadoDeCuenta => EsListaDeColumnas(par.Value),
            UserSettingKeys.ColumnasLibroAuxiliar => EsListaDeColumnas(par.Value, Domain.Accounting.ColumnasDelLibroAuxiliar.Codigos),
            UserSettingKeys.ColumnasComprobantes => EsListaDeColumnas(par.Value, Domain.Accounting.ColumnasDeComprobantes.Codigos),
            UserSettingKeys.ComprobanteColumnas => EsListaDeColumnas(par.Value, Domain.Accounting.VistaDeDigitacion.Columnas),
            UserSettingKeys.VentanasNuevas => EsListaDeColumnas(par.Value, Domain.Platform.VentanasNuevas.Codigos),
            UserSettingKeys.VistasAuxiliarPorUsuario => EsListaDeVistas(par.Value),
            _ => false,
        };
    }

    /// <summary>
    /// Sólo rutas relativas de esta aplicación. Rechaza el absoluto y el
    /// protocolo-relativo (<c>//otro-sitio</c>), que el navegador resuelve
    /// contra un host externo: si no, configurar la página de inicio permitiría
    /// dejar a un usuario redirigido fuera del ERP al entrar.
    /// </summary>
    private static bool EsRutaInterna(string valor) =>
        valor.Length <= 200
        && valor.StartsWith('/')
        && !valor.StartsWith("//", StringComparison.Ordinal)
        && !valor.Contains(':', StringComparison.Ordinal)
        && !valor.Contains("..", StringComparison.Ordinal);

    private static bool EsListaDeRutasInternas(string json)
    {
        if (json.Length > 4000)
            return false;

        try
        {
            var rutas = JsonSerializer.Deserialize<List<string>>(json);
            return rutas is not null
                   && rutas.Count <= MaximoFavoritos
                   && rutas.TrueForAll(EsRutaInterna);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>2026-11-10: hasta diez accesos, cada uno con una ruta interna sin repetir y, si los trae, nombre, ícono y color admitidos.</summary>
    private static bool EsListaDeAccesos(string json)
    {
        if (json.Length > 4000)
            return false;

        try
        {
            var accesos = JsonSerializer.Deserialize<List<AccesoDirectoDto>>(json, Json);
            return accesos is not null
                   && accesos.Count <= AccesosDirectos.Maximo
                   && accesos.TrueForAll(a => a is not null
                       && EsRutaInterna(a.Ruta ?? "")
                       && (a.Nombre is null || a.Nombre.Trim().Length is > 0 and <= AccesosDirectos.MaximoNombre)
                       && (a.Icono is null || AccesosDirectos.Iconos.Contains(a.Icono))
                       && (a.Color is null || AccesosDirectos.Colores.Contains(a.Color)))
                   && accesos.Select(a => a.Ruta).Distinct(StringComparer.OrdinalIgnoreCase).Count() == accesos.Count;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>2026-11-13: las columnas del estado de cuenta: códigos del catálogo cerrado, sin repetir.</summary>
    /// <summary>Feature 037: hasta 10 vistas, nombres sin repetir y cada consulta sólo con las claves que admite el auxiliar.</summary>
    private static bool EsListaDeVistas(string json)
    {
        try
        {
            var vistas = JsonSerializer.Deserialize<List<VistaGuardadaDto>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (vistas is null || vistas.Count > Domain.Accounting.AuxiliarPorUsuario.MaximoDeVistas) return false;
            if (vistas.Any(v => v is null || !Domain.Accounting.AuxiliarPorUsuario.EsNombreDeVista(v.Nombre)
                                || !Domain.Accounting.AuxiliarPorUsuario.EsConsultaDeVista(v.Consulta))) return false;
            return vistas.Select(v => v.Nombre.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == vistas.Count;
        }
        catch (JsonException) { return false; }
    }

    private static bool EsListaDeColumnas(string json) =>
        EsListaDeColumnas(json, Domain.Lending.PersonStatement.ColumnasDelEstadoDeCuenta.Codigos);

    private static bool EsListaDeColumnas(string json, IReadOnlySet<string> codigos)
    {
        if (json.Length > 2000)
            return false;

        try
        {
            var columnas = JsonSerializer.Deserialize<List<string>>(json);
            return columnas is not null
                   && columnas.Count <= codigos.Count
                   && columnas.TrueForAll(c => c is not null && codigos.Contains(c))
                   && columnas.Distinct(StringComparer.Ordinal).Count() == columnas.Count;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}
