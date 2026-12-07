using System.Net;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Platform.Modules;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Platform;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Integration.Inbound;

/// <summary>El cliente que pasó la autenticación: lo que lleva su token.</summary>
public sealed record ClienteAutenticado(Guid PublicId, string ClientId, Guid TenantId, InboundScopes Scopes, int SecurityVersion, int RateLimitPerMinute);

/// <summary>
/// La autenticación de los clientes de integración contra la base administrativa (feature 033, FR-003, FR-005). La usa la API al emitir
/// el token y al validar cada petición. Un solo error para todo fallo de credenciales (<c>invalid_client</c>): no se dice si fue el
/// identificador, el secreto, el estado o la dirección.
/// </summary>
public sealed class AutenticacionDeClientes(IAdminDbContext admin, IModulosHabilitados modulos, IDateTimeService reloj)
{
    public static readonly Error ClienteInvalido = new("Integracion.Token.Unauthorized", "invalid_client");

    /// <summary>
    /// Verifica <c>client_id</c> y secreto. Un cliente del canal no tiene secreto y nunca pasa por aquí. Marca el uso del secreto como
    /// mucho una vez por hora (no escribe en cada token).
    /// </summary>
    public async Task<Result<ClienteAutenticado>> AutenticarAsync(string? clientId, string? secreto, IPAddress? ip, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(clientId) || clientId.Length > 40 || string.IsNullOrEmpty(secreto))
            return Result.Failure<ClienteAutenticado>(ClienteInvalido);

        var cliente = await admin.IntegrationClients.Include(c => c.Secrets).FirstOrDefaultAsync(c => c.ClientId == clientId.Trim(), ct);
        var ahora = reloj.UtcNow;
        var acierto = cliente?.Secrets.FirstOrDefault(s => s.VigenteEn(ahora) && SecretosDeIntegracion.Verificar(secreto, s.Salt, s.Hash));
        if (cliente is null || acierto is null || cliente.Kind != InboundClientKind.External || cliente.Status != InboundClientStatus.Active
            || !SecretosDeIntegracion.IpPermitida(cliente.AllowedIps, ip)
            || !await modulos.EstaHabilitadoAsync(cliente.TenantId, ModulosHabilitables.IntegracionesEntrada, ct))
            return Result.Failure<ClienteAutenticado>(ClienteInvalido);

        if (acierto.LastUsedAt is null || ahora - acierto.LastUsedAt > TimeSpan.FromHours(1))
        {
            acierto.LastUsedAt = ahora;
            await admin.SaveChangesAsync(ct);
        }
        return Result.Success(Autenticado(cliente));
    }

    /// <summary>
    /// ¿Sigue valiendo un token ya emitido? El cliente activo, la misma versión de seguridad, la dirección permitida y el módulo encendido.
    /// </summary>
    public async Task<bool> SigueVigenteAsync(Guid publicId, int versionDelToken, IPAddress? ip, CancellationToken ct)
    {
        var cliente = await admin.IntegrationClients.AsNoTracking().FirstOrDefaultAsync(c => c.PublicId == publicId, ct);
        return cliente is not null && cliente.Status == InboundClientStatus.Active && cliente.SecurityVersion == versionDelToken
               && SecretosDeIntegracion.IpPermitida(cliente.AllowedIps, ip)
               && await modulos.EstaHabilitadoAsync(cliente.TenantId, ModulosHabilitables.IntegracionesEntrada, ct);
    }

    private static ClienteAutenticado Autenticado(Domain.Entities.Admin.IntegrationClient c) =>
        new(c.PublicId, c.ClientId, c.TenantId, c.Scopes, c.SecurityVersion, c.RateLimitPerMinute);

    /// <summary>Los nombres de los permisos en el token (<c>scope</c>).</summary>
    public static IReadOnlyList<string> NombresDe(InboundScopes s)
    {
        var nombres = new List<string>();
        if (s.HasFlag(InboundScopes.RegisterPayments)) nombres.Add(Alcances.RegistrarPagos);
        if (s.HasFlag(InboundScopes.QueryTransactions)) nombres.Add(Alcances.ConsultarTransacciones);
        return nombres;
    }

    /// <summary>Lo pedido en <c>scope</c> recortado a lo que el cliente tiene; vacío pide todo lo suyo. Nada en común: nulo.</summary>
    public static InboundScopes? Recortar(InboundScopes delCliente, string? pedido)
    {
        if (string.IsNullOrWhiteSpace(pedido)) return delCliente;
        var pedidos = InboundScopes.None;
        foreach (var p in pedido.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            pedidos |= p switch
            {
                Alcances.RegistrarPagos => InboundScopes.RegisterPayments,
                Alcances.ConsultarTransacciones => InboundScopes.QueryTransactions,
                _ => InboundScopes.None,
            };
        }
        var dados = pedidos & delCliente;
        return dados == InboundScopes.None ? null : dados;
    }
}

public static class Alcances
{
    public const string RegistrarPagos = "pagos:registrar";
    public const string ConsultarTransacciones = "transacciones:consultar";
}
