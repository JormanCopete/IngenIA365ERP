using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Inventario;
using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Cartera;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Inventario;

/// <summary>2026-12-22: la pantalla de Períodos muestra las remisiones sin facturar y deja aceptarlas con motivo, a quien tiene el permiso.</summary>
public sealed class RemisionesDelCierreTests : PruebaDelKit
{
    private const string Permiso = "Inventory.Periods.AcceptUnbilledShipments";
    private static readonly RemisionSinFacturarDto[] Una = [new(Guid.NewGuid(), "REM-7", "Cliente de prueba", 1_234_567.5m, "Price")];

    private string[] _permisos = [Permiso];

    public RemisionesDelCierreTests() : base(s =>
    {
        var servidor = new ServidorDeCartera();
        var avisos = new NotificacionesGrabadas();
        var (http, auth) = servidor.Sesion();
        s.AddSingleton(servidor);
        s.AddSingleton<INotificationService>(avisos);
        s.AddSingleton(new PermisosDelUsuario(http, auth, new EstadoDeAutenticacionFalso { Claims = [("active_tenant_id", "x")] }, avisos));
    }) => Services.GetRequiredService<ServidorDeCartera>().Responder = _ => ServidorDeCartera.Json(HttpStatusCode.OK, new { isGlobalMasterAdmin = false, permissions = _permisos });

    [Fact]
    public void Sin_remisiones_no_dice_nada() =>
        Render<RemisionesDelCierre>(p => p.Add(x => x.Remisiones, [])).Markup.Trim().Should().BeEmpty();

    [Fact]
    public void Con_el_permiso_se_aceptan_y_pide_el_motivo()
    {
        var aceptadas = false;
        var c = Render<RemisionesDelCierre>(p => p.Add(x => x.Remisiones, Una).Add(x => x.Total, 1_234_567.5m).Add(x => x.Aceptadas, false)
            .Add(x => x.AceptadasChanged, (bool v) => aceptadas = v));

        c.WaitForAssertion(() => c.FindComponents<CampoCasilla>().Should().ContainSingle());
        c.Markup.Should().Contain("REM-7").And.Contain("1,234,567.50");
        c.FindComponents<CampoTexto>().Should().BeEmpty("el motivo se pide al aceptarlas");
        c.InvokeAsync(() => c.FindComponent<CampoCasilla>().Instance.ValorChanged.InvokeAsync(true));
        aceptadas.Should().BeTrue();
        c.Render(p => p.Add(x => x.Aceptadas, true));
        c.FindComponent<CampoTexto>().Instance.Etiqueta.Should().Be("Motivo");
    }

    [Fact]
    public void Sin_el_permiso_lo_dice()
    {
        _permisos = [];
        var c = Render<RemisionesDelCierre>(p => p.Add(x => x.Remisiones, Una));

        c.WaitForAssertion(() => c.Markup.Should().Contain("un permiso que usted no tiene"));
        c.FindComponents<CampoCasilla>().Should().BeEmpty();
    }
}
