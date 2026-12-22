using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Contabilidad;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Tests.Cartera;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>
/// Feature 038: la ventana «Cargar desde archivo». Con errores no se puede cargar y cada uno se ve bajo su línea; sin errores se carga y se abre el
/// borrador; y cambiar cualquier cosa después de revisar obliga a revisar otra vez.
/// </summary>
public class CargarComprobanteDesdeArchivoTests : PruebaDelKit
{
    private static readonly Guid Borrador = Guid.NewGuid();
    private readonly ServidorDeCartera _servidor;
    private bool _conErrores;

    public CargarComprobanteDesdeArchivoTests() : this(new ServidorDeCartera()) { }

    private CargarComprobanteDesdeArchivoTests(ServidorDeCartera servidor) : base(servicios =>
    {
        var (http, auth) = servidor.Sesion();
        servicios.AddSingleton(new ContabilidadClient(http, auth));
        servicios.AddSingleton(new InventarioClient(http, auth));
        servicios.AddSingleton<INotificationService>(new NotificacionesGrabadas());
        servicios.AddScoped<DescargaDeArchivos>();
    })
    {
        _servidor = servidor;
        servidor.Responder = Responder;
    }

    private HttpResponseMessage Responder(HttpRequestMessage p)
    {
        var ruta = p.RequestUri!.PathAndQuery;
        if (ruta.Contains("/guide")) return ServidorDeCartera.Json(HttpStatusCode.OK, new { key = "k", name = "n", steps = new[] { "Paso uno" }, columns = Array.Empty<object>() });
        if (!ruta.Contains("/import"))
            return ServidorDeCartera.Json(HttpStatusCode.OK, new[]
            {
                new { publicId = Guid.NewGuid(), code = "CG", name = "General", usage = "Manual", nextNumber = 1, isActive = true, isSeeded = true },
                new { publicId = Guid.NewGuid(), code = "AP", name = "Apertura", usage = "Opening", nextNumber = 1, isActive = true, isSeeded = true },
            });
        var aplica = ruta.Contains("mode=apply");
        return ServidorDeCartera.Json(HttpStatusCode.OK, new
        {
            valid = !_conErrores, applied = aplica, totalErrors = _conErrores ? 1 : 0,
            errors = _conErrores ? new[] { new { row = 3, column = "tercero", code = "X", message = "No hay una persona con documento 555." } } : [],
            warnings = new[] { new { row = 0, column = "archivo", code = "Y", message = "Este mismo archivo ya se cargó." } },
            extra = new
            {
                totalDebit = 100.5m, totalCredit = 100.5m, draftPublicId = aplica ? Borrador : (Guid?)null,
                lines = new object[]
                {
                    new { row = 2, account = "51100101", accountName = "Papelería", debit = 100.5m, status = "Ok" },
                    new { row = 3, account = "11050501", accountName = "Caja", thirdParty = "555", credit = 100.5m, status = _conErrores ? "Error" : "Ok" },
                },
            },
        });
    }

    private IRenderedComponent<CargarComprobanteDesdeArchivo> Abierta()
    {
        var vista = Render<CargarComprobanteDesdeArchivo>();
        Boton(vista, "Cargar desde archivo").Click();
        vista.WaitForAssertion(() => vista.Markup.Should().Contain("Paso uno"));
        return vista;
    }

    private static AngleSharp.Dom.IElement Boton(IRenderedComponent<CargarComprobanteDesdeArchivo> vista, string texto) =>
        vista.FindAll("button").First(b => b.TextContent.Trim() == texto);

    private static bool Habilitado(IRenderedComponent<CargarComprobanteDesdeArchivo> vista, string texto) => !Boton(vista, texto).HasAttribute("disabled");

    private static void Llenar(IRenderedComponent<CargarComprobanteDesdeArchivo> vista)
    {
        Describir(vista, "Nómina de marzo");
        vista.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("cuenta;debito;credito", "marzo.csv"));
        vista.WaitForAssertion(() => vista.Markup.Should().Contain("marzo.csv"));
    }

    private static void Describir(IRenderedComponent<CargarComprobanteDesdeArchivo> vista, string texto)
    {
        var campo = vista.FindComponents<IngenIA365ERP.Shared.Components.Kit.CampoTexto>().Single(c => c.Instance.Etiqueta == "Descripción");
        vista.InvokeAsync(() => campo.Instance.ValorChanged.InvokeAsync(texto)).GetAwaiter().GetResult();
    }

    [Fact]
    public void Sin_los_datos_ni_el_archivo_no_se_revisa_ni_se_carga()
    {
        var vista = Abierta();
        Habilitado(vista, "Revisar").Should().BeFalse();
        Habilitado(vista, "Cargar como borrador").Should().BeFalse();
        Llenar(vista);
        Habilitado(vista, "Revisar").Should().BeTrue("CG es el único tipo manual y ya viene elegido");
        Habilitado(vista, "Cargar como borrador").Should().BeFalse("falta revisar");
    }

    [Fact]
    public void Con_errores_se_ven_bajo_su_linea_y_no_se_puede_cargar()
    {
        _conErrores = true;
        var vista = Abierta();
        Llenar(vista);
        Boton(vista, "Revisar").Click();

        vista.WaitForAssertion(() => vista.Markup.Should().Contain("No hay una persona con documento 555."));
        vista.Markup.Should().Contain("Con error").And.Contain("un error").And.NotContain("51100101", "sólo se ven las líneas con errores");
        Habilitado(vista, "Cargar como borrador").Should().BeFalse();
        _servidor.Vistas.Should().NotContain(v => v.Ruta.Contains("mode=apply"));
    }

    [Fact]
    public void Sin_errores_se_carga_y_se_abre_el_borrador()
    {
        var vista = Abierta();
        Llenar(vista);
        Boton(vista, "Revisar").Click();
        vista.WaitForAssertion(() => Habilitado(vista, "Cargar como borrador").Should().BeTrue());
        vista.Markup.Should().Contain("Este mismo archivo ya se cargó.").And.Contain("51100101");

        Boton(vista, "Cargar como borrador").Click();
        vista.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith($"/contabilidad/comprobantes/{Borrador}"));
        _servidor.Vistas.Single(v => v.Ruta.Contains("mode=apply")).Clave.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Cambiar_un_dato_despues_de_revisar_obliga_a_revisar_otra_vez()
    {
        var vista = Abierta();
        Llenar(vista);
        Boton(vista, "Revisar").Click();
        vista.WaitForAssertion(() => Habilitado(vista, "Cargar como borrador").Should().BeTrue());

        Describir(vista, "Otra cosa");
        vista.WaitForAssertion(() => Habilitado(vista, "Cargar como borrador").Should().BeFalse());
        Habilitado(vista, "Revisar").Should().BeTrue();
    }
}
