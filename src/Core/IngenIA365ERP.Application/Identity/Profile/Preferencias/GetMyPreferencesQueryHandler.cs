using System.Text.Json;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Identity;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Admin;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.Identity.Profile.Preferencias;

public sealed class GetMyPreferencesQueryHandler(
    IAdminDbContext db,
    ICurrentCentralUserContext currentUser,
    ILogger<GetMyPreferencesQueryHandler> logger)
    : IRequestHandler<GetMyPreferencesQuery, Result<PreferenciasUsuarioDto>>
{
    public async Task<Result<PreferenciasUsuarioDto>> Handle(
        GetMyPreferencesQuery request, CancellationToken ct)
    {
        if (currentUser.CentralUserId is null || !currentUser.IsAuthenticated)
            return Result.Failure<PreferenciasUsuarioDto>(
                "Identity.Unauthenticated", "Se requiere autenticación válida.");

        var centralUserId = currentUser.CentralUserId.Value;
        var tenant = currentUser.ActiveTenantPublicId ?? Guid.Empty;

        // Una sola consulta para los dos ámbitos. Guid.Empty es el ámbito
        // global; cuando el usuario todavía no eligió cooperativa, ambos
        // términos coinciden y la comparación sigue siendo válida.
        var filas = await db.UserSettings
            .AsNoTracking()
            .Where(s => s.CentralUserId == centralUserId
                        && (s.TenantPublicId == Guid.Empty || s.TenantPublicId == tenant))
            .Select(s => new { s.SettingKey, s.SettingValue, s.TenantPublicId })
            .ToListAsync(ct);

        // Si por lo que sea existieran las dos filas para una misma clave, manda
        // la de la cooperativa: es la más específica.
        string? Valor(string clave) => filas
            .Where(f => f.SettingKey == clave)
            .OrderByDescending(f => f.TenantPublicId != Guid.Empty)
            .Select(f => f.SettingValue)
            .FirstOrDefault();

        return Result.Success(new PreferenciasUsuarioDto(
            Tema: Valor(UserSettingKeys.Tema),
            Densidad: Valor(UserSettingKeys.Densidad),
            Escala: Valor(UserSettingKeys.Escala),
            Contraste: Valor(UserSettingKeys.Contraste),
            PaginaInicio: Valor(UserSettingKeys.PaginaInicio),
            Favoritos: LeerFavoritos(Valor(UserSettingKeys.Favoritos), centralUserId),
            // Feature 022 (T031): sólo «no» lo apaga; sin fila (o vacía) queda encendido.
            EnterAvanza: Valor(UserSettingKeys.EnterAvanza) != "no",
            Accesos: LeerAccesos(Valor(UserSettingKeys.Accesos), centralUserId),
            // 2026-11-13: las columnas del estado de cuenta (vacía = las de por defecto, que decide la pantalla).
            ColumnasEstadoDeCuenta: LeerFavoritos(Valor(UserSettingKeys.ColumnasEstadoDeCuenta), centralUserId),
            // 2026-11-15: las columnas del libro auxiliar y si abre con sólo cuentas de movimiento.
            ColumnasLibroAuxiliar: LeerFavoritos(Valor(UserSettingKeys.ColumnasLibroAuxiliar), centralUserId),
            LibroAuxiliarSoloMovimiento: Valor(UserSettingKeys.LibroAuxiliarSoloMovimiento) == "si",
            // 2026-11-16: tamaño del texto y centavos del estado de cuenta (sin fila = normal y sin centavos).
            TamanoTextoEstadoDeCuenta: Valor(UserSettingKeys.TamanoTextoEstadoDeCuenta) ?? "normal",
            DecimalesEstadoDeCuenta: Valor(UserSettingKeys.DecimalesEstadoDeCuenta) == "si",
            // 2026-12-17: las columnas y la orientación del PDF y del Word (sin fila = las de por defecto, vertical).
            ColumnasHojaEstadoDeCuenta: LeerFavoritos(Valor(UserSettingKeys.ColumnasHojaEstadoDeCuenta), centralUserId),
            HojaEstadoDeCuenta: Valor(UserSettingKeys.HojaEstadoDeCuenta) ?? "vertical",
            // 2026-11-23: cómo imprime la caja el recibo (sin fila = preguntar).
            ImpresionReciboCaja: Valor(UserSettingKeys.ImpresionReciboCaja) ?? "preguntar",
            // 2026-11-29: el balance de prueba con débito y crédito separados, salvo que el usuario elija por naturaleza.
            BalanceDePruebaPresentacion: Valor(UserSettingKeys.BalanceDePruebaPresentacion) ?? "debito-credito",
            // 2026-12-02: las columnas de la lista de comprobantes (vacía = las de por defecto).
            ColumnasComprobantes: LeerFavoritos(Valor(UserSettingKeys.ColumnasComprobantes), centralUserId),
            // Feature 036 (T400): las ventanas nuevas del usuario; un código que ya no exista se deja de lado (sin fila = ninguna).
            VentanasNuevas: LeerFavoritos(Valor(UserSettingKeys.VentanasNuevas), centralUserId)
                .Where(Domain.Platform.VentanasNuevas.EsCodigo).Distinct(StringComparer.Ordinal).ToList(),
            // Feature 037: las vistas guardadas del auxiliar por usuario y módulo; una que ya no valga se deja de lado.
            VistasAuxiliarPorUsuario: LeerVistas(Valor(UserSettingKeys.VistasAuxiliarPorUsuario), centralUserId),
            // 2026-12-20: si el libro auxiliar abre con los movimientos de cada cuenta.
            LibroAuxiliarMovimientosPorCuenta: Valor(UserSettingKeys.LibroAuxiliarMovimientosPorCuenta) == "si",
            LibroAuxiliarTamanoDeLetra: Valor(UserSettingKeys.LibroAuxiliarTamanoDeLetra) ?? "normal",
            // 2026-12-21: la ventana del comprobante contable (sin filas = automático, detalle con botón, tamaños normales).
            VistaDelComprobante: new VistaDelComprobanteDto(
                LeerFavoritos(Valor(UserSettingKeys.ComprobanteColumnas), centralUserId),
                Valor(UserSettingKeys.ComprobanteDetalle) ?? "boton",
                Valor(UserSettingKeys.ComprobanteAnchoDeCampos) ?? "normal",
                Valor(UserSettingKeys.ComprobanteTamanoDeLetra) ?? "normal",
                Valor(UserSettingKeys.ComprobanteTamanoDeBotones) ?? "normal"),
            // 2026-12-21: los informes contables en pesos, del rango y sin comparar; los estados financieros, contra el año anterior.
            PresentacionContable: new PresentacionContableDto(
                Valor(UserSettingKeys.InformesContablesUnidad) ?? "units",
                Valor(UserSettingKeys.InformesContablesAcumulado) == "si",
                Valor(UserSettingKeys.InformesContablesComparar) ?? "none",
                Valor(UserSettingKeys.EstadosFinancierosComparar) ?? "previous-year")));
    }

    private IReadOnlyList<VistaGuardadaDto> LeerVistas(string? json, Guid centralUserId)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            var vistas = JsonSerializer.Deserialize<List<VistaGuardadaDto>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
            return vistas.Where(v => v is not null && Domain.Accounting.AuxiliarPorUsuario.EsNombreDeVista(v.Nombre)
                                     && Domain.Accounting.AuxiliarPorUsuario.EsConsultaDeVista(v.Consulta))
                .Take(Domain.Accounting.AuxiliarPorUsuario.MaximoDeVistas).ToList();
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Vistas del auxiliar ilegibles para el usuario central {UsuarioId}; se devuelve lista vacía.", centralUserId);
            return [];
        }
    }

    private IReadOnlyList<AccesoDirectoDto> LeerAccesos(string? json, Guid centralUserId)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        try
        {
            return JsonSerializer.Deserialize<List<AccesoDirectoDto>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
        }
        catch (JsonException ex)
        {
            // Como los favoritos: una fila ilegible no impide entrar; queda el rastro.
            logger.LogWarning(ex, "Accesos directos ilegibles para el usuario central {UsuarioId}; se devuelve lista vacía.", centralUserId);
            return [];
        }
    }

    private IReadOnlyList<string> LeerFavoritos(string? json, Guid centralUserId)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch (JsonException ex)
        {
            // Devolver la lista vacía y no propagar: un JSON corrupto no puede
            // impedir que el usuario entre a la aplicación. Se registra para
            // que quede rastro de que la fila está mal, no se silencia.
            logger.LogWarning(ex,
                "Favoritos ilegibles para el usuario central {UsuarioId}; se devuelve lista vacía.",
                centralUserId);
            return [];
        }
    }
}
