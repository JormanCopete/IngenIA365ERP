using IngenIA365ERP.Application.Channel.Common;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;

namespace IngenIA365ERP.API.Filters;

/// <summary>
/// Feature 021 (contracts/canal-api.md, <c>POST /tenants/{t}/sync</c>): después de habilitar, inhabilitar o cargar habilitaciones, le avisa al canal
/// digital para que traiga el cambio ya, sin esperar su arrastre periódico (60 s). Va aquí y no en el comando porque el canal lee la base: el aviso
/// sólo sirve con la transacción confirmada. Es un apuro, no una garantía: si el canal no responde, la operación del usuario no cambia y el arrastre
/// trae lo mismo.
/// </summary>
public sealed class AvisoDeHabilitacionesAlCanalFilter(ICanalSatelite canal, ICurrentTenantService cooperativa, ILogger<AvisoDeHabilitacionesAlCanalFilter> logger)
    : IEndpointFilter
{
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(3);

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var respuesta = await next(context);
        if (HttpMethods.IsGet(context.HttpContext.Request.Method) || respuesta is Result { IsFailure: true } || !canal.Configurado
            || !Guid.TryParse(cooperativa.TenantId, out var publica)) return respuesta;

        using var limite = new CancellationTokenSource(Espera);
        try
        {
            await canal.SincronizarAsync(publica, limite.Token);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("[Canal.AvisoDeHabilitaciones] El canal no respondió en {Segundos} s; el cambio le llega con su arrastre periódico.", Espera.TotalSeconds);
        }
        return respuesta;
    }
}
