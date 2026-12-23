using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Inventario;
using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.Shared.Tests.Seguridad;

/// <summary>Los permisos de quien puede todo, para dibujar una pantalla con sus <c>PermissionGate</c> abiertos sin preguntar al servidor. (nuevo)</summary>
internal static class PermisosDePrueba
{
    public static void DelMaestro(IServiceCollection servicios)
    {
        var avisos = new NotificacionesGrabadas();
        var estado = new EstadoDeAutenticacionFalso { Claims = [("is_global_master_admin", "true")] };
        var (http, auth) = new ServidorDeIntegracion().ConSesion();
        servicios.AddSingleton<INotificationService>(avisos);
        servicios.AddSingleton(new PermisosDelUsuario(http, auth, estado, avisos));
    }
}
