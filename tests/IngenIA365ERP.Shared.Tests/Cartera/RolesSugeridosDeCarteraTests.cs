using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Cartera;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>
/// El botón que crea los roles que pide la activación de Cartera y la de captaciones: hasta el 2026-12-16 sólo los creaba la API y una cooperativa
/// nueva no podía activar desde la pantalla.
/// </summary>
public sealed class RolesSugeridosDeCarteraTests : PruebaDelKit
{
    private const string Crear = "Security.Roles.Create";

    private readonly ServidorDeCartera _servidor;
    private readonly NotificacionesGrabadas _avisos;

    public RolesSugeridosDeCarteraTests() : base(Registrar)
    {
        _servidor = Services.GetRequiredService<ServidorDeCartera>();
        _avisos = Services.GetRequiredService<NotificacionesGrabadas>();
    }

    private void Responder(string[] permisos, HttpStatusCode creacion = HttpStatusCode.OK) => _servidor.Responder = req =>
        req.RequestUri!.AbsolutePath == "/api/admin/permissions/mine"
            ? ServidorDeCartera.Json(HttpStatusCode.OK, new { isGlobalMasterAdmin = false, permissions = permisos })
            : creacion == HttpStatusCode.OK
                ? ServidorDeCartera.Json(creacion, new
                {
                    created = new[] { new { templateKey = "cartera.asesor", rolePublicId = Guid.NewGuid(), code = "CARTERA-ASESOR", omitted = Array.Empty<string>() } },
                    alreadyExisting = Array.Empty<string>(), omitted = Array.Empty<string>(),
                })
                : ServidorDeCartera.Json(creacion, new { code = "X", message = "No se pudo." });

    private static RequisitoDeActivacionDto Requisito(string codigo, bool cumple) => new(codigo, cumple, "", null, cumple ? "Met" : "Missing");

    private IRenderedComponent<RolesSugeridosDeCartera> Pintar(Action? alCrear, params RequisitoDeActivacionDto[] requisitos) =>
        Render<RolesSugeridosDeCartera>(p => p.Add(x => x.Requisitos, requisitos).Add(x => x.AlCrear, () => alCrear?.Invoke()));

    [Theory]
    [InlineData("LendingRolesCreated")]
    [InlineData("DepositRolesCreated")]
    public void Si_faltan_los_crea_con_su_clave_y_avisa_a_la_pantalla(string requisito)
    {
        Responder([Crear]);
        var avisada = false;
        var c = Pintar(() => avisada = true, Requisito(requisito, false));

        c.WaitForElement("button").Click();

        c.WaitForAssertion(() => avisada.Should().BeTrue());
        var creacion = _servidor.Vistas.Single(v => v.Metodo == "POST");
        creacion.Ruta.Should().Be("/api/lending/activation/suggested-roles");
        creacion.Clave.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Si_ya_estan_no_sale() =>
        Pintar(null, Requisito("LendingRolesCreated", true), Requisito("MigrationLoadApplied", false)).Markup.Trim().Should().BeEmpty();

    [Fact]
    public void Sin_permiso_de_crear_roles_no_sale()
    {
        Responder(["Lending.Activation.Execute"]);
        var c = Pintar(null, Requisito("LendingRolesCreated", false));

        c.WaitForAssertion(() => _servidor.Vistas.Should().Contain(v => v.Ruta == "/api/admin/permissions/mine"));
        c.FindAll("button").Should().BeEmpty();
    }

    [Fact]
    public void Si_falla_lo_dice_y_no_da_por_creados_los_roles()
    {
        Responder([Crear], HttpStatusCode.UnprocessableEntity);
        var avisada = false;
        var c = Pintar(() => avisada = true, Requisito("LendingRolesCreated", false));

        c.WaitForElement("button").Click();

        c.WaitForAssertion(() => _avisos.Errores.Should().ContainSingle());
        avisada.Should().BeFalse();
    }

    private static void Registrar(IServiceCollection servicios)
    {
        var servidor = new ServidorDeCartera();
        var avisos = new NotificacionesGrabadas();
        var (http, auth) = servidor.Sesion();
        var estado = new EstadoDeAutenticacionFalso { Claims = [("active_tenant_id", "coop-1")] };
        servicios.AddSingleton(servidor);
        servicios.AddSingleton(avisos);
        servicios.AddSingleton<INotificationService>(avisos);
        servicios.AddSingleton(new CarteraClient(http, auth));
        servicios.AddSingleton(new PermisosDelUsuario(http, auth, estado, avisos));
    }
}
