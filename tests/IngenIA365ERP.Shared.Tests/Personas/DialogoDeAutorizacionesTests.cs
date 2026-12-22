using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Personas;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Adjuntos;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Cartera;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Personas;

/// <summary>Feature 039: el diálogo dibujado: dice de quién es, qué falta, no trae nada marcado y registra lo que se elija.</summary>
public class DialogoDeAutorizacionesTests : PruebaDelKit
{
    private static readonly Guid Ana = Guid.Parse("8d1f0c3e-0000-4000-8000-000000000001");

    private readonly ServidorDeCartera _servidor;

    private static string[] _permisos = [EstadoDeAutorizaciones.PermisoDeRegistrar];

    public DialogoDeAutorizacionesTests() : this(new ServidorDeCartera()) { }

    private DialogoDeAutorizacionesTests(ServidorDeCartera servidor) : base(s =>
    {
        _permisos = [EstadoDeAutorizaciones.PermisoDeRegistrar];
        servidor.Responder = req => (req.Method.Method, req.RequestUri!.AbsolutePath) switch
        {
            ("GET", "/api/admin/permissions/mine") => ServidorDeCartera.Json(HttpStatusCode.OK, new { isGlobalMasterAdmin = false, permissions = _permisos }),
            ("GET", "/api/compliance/habeas-data/authorizations/status") => ServidorDeCartera.Json(HttpStatusCode.OK, new
            {
                personPublicId = Ana,
                personName = "ANA PEREZ",
                policy = new { publicId = Guid.NewGuid(), version = 3, title = "Aviso", text = "Texto del aviso" },
                items = new[] { new { purpose = 1, contactChannel = (int?)null, status = "Missing", hasEvidence = false, requiresEvidence = false, decidedAt = (DateTime?)null } },
            }),
            ("POST", _) => ServidorDeCartera.Json(HttpStatusCode.OK, new { publicId = Guid.NewGuid() }),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
        var (http, auth) = servidor.Sesion();
        INotificationService avisos = new NotificacionesGrabadas { Advertencias = [] };
        s.AddSingleton(avisos);
        s.AddSingleton(new ConfiguracionDeCarteraClient(http, auth));
        s.AddSingleton(new PersonasClient(http, auth));
        s.AddSingleton(p => new AdjuntosClient(http, auth, p.GetRequiredService<IJSRuntime>()));
        s.AddSingleton(new PermisosDelUsuario(http, auth, new EstadoDeAutenticacionFalso { Claims = [("active_tenant_id", "x")] }, avisos));
    }) => _servidor = servidor;

    [Fact]
    public void Muestra_lo_que_falta_sin_nada_marcado_y_registra_lo_elegido()
    {
        Guid? registrada = null;
        var vista = Render<DialogoDeAutorizaciones>(p => p.Add(d => d.Visible, true).Add(d => d.Persona, Ana).Add(d => d.AlRegistrar, id => registrada = id));
        vista.WaitForAssertion(() => vista.Markup.Should().Contain("Autorizaciones de ANA PEREZ").And.Contain("Falta").And.Contain("Texto del aviso"));
        var opciones = vista.FindAll("input[type=radio]");
        opciones.Should().HaveCount(2, "en el diálogo, omitir es el botón de cerrar");
        opciones.Should().OnlyContain(o => !o.HasAttribute("checked"), "autorizar es un acto explícito");

        vista.FindAll("button").Single(b => b.TextContent.Trim() == "Registrar").Click();
        vista.WaitForAssertion(() => vista.Markup.Should().Contain("Elija qué autoriza el titular."));
        registrada.Should().BeNull();

        vista.FindAll("input[type=radio]")[1].Click();
        vista.FindAll("button").Single(b => b.TextContent.Trim() == "Registrar").Click();

        vista.WaitForAssertion(() => registrada.Should().Be(Ana));
        _servidor.Vistas.Should().ContainSingle(v => v.Metodo == "POST").Which.Ruta.Should().EndWith("/habeas-data/authorizations");
    }

    [Fact]
    public void Sin_permiso_dice_a_quien_pedirselo_y_no_ofrece_registrar()
    {
        _permisos = [];

        var vista = Render<DialogoDeAutorizaciones>(p => p.Add(d => d.Visible, true).Add(d => d.Persona, Ana));

        vista.WaitForAssertion(() => vista.Markup.Should().Contain("Registrar consentimiento de un titular"));
        vista.FindAll("input[type=radio]").Should().BeEmpty();
        vista.FindAll("button").Should().NotContain(b => b.TextContent.Trim() == "Registrar");
    }
}
