using System.Net;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Personas;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Tests.Cartera;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Personas;

/// <summary>
/// Feature 036 (hallazgos de la etapa 1) en el diálogo de persona, que usan Personas y las altas desde Caja, Punto de venta y Compras:
/// al editar, el título dice «Editar persona» desde que abre (antes decía «Nueva persona» hasta terminar de leerla), y guardar con datos
/// que faltan deja el mensaje junto al campo, además del aviso.
/// </summary>
public class EstadoDelDialogoDePersonaTests
{
    private static readonly Guid Ana = Guid.Parse("8d1f0c3e-0000-4000-8000-000000000001");

    private readonly ServidorDeCartera _servidor = new();
    private readonly NotificacionesGrabadas _avisos = new() { Advertencias = [] };
    private readonly EstadoDelDialogoDePersona _estado;

    public EstadoDelDialogoDePersonaTests()
    {
        _servidor.Responder = req => (req.Method.Method, req.RequestUri!.AbsolutePath) switch
        {
            ("GET", "/api/core/cities") => ServidorDeCartera.Json(HttpStatusCode.OK, new { items = Array.Empty<object>(), totalCount = 0 }),
            ("GET", var ruta) when ruta == $"/api/core/people/{Ana}" => ServidorDeCartera.Json(HttpStatusCode.OK, new
            {
                publicId = Ana, idType = "C", taxId = "1001", firstName = "ANA", lastName = "PEREZ", personType = "N",
            }),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
        var (http, auth) = _servidor.Sesion();
        _estado = new EstadoDelDialogoDePersona(new PersonasClient(http, auth), _avisos);
    }

    private static ParametrosDelDialogoDePersona Abrir(Guid? persona) => new(persona, null, null, false, null, false);

    [Fact]
    public async Task Al_editar_el_titulo_dice_editar_persona_desde_que_abre()
    {
        _estado.Parametros = Abrir(Ana);

        _estado.Titulo.Should().Be("Editar persona", "mientras lee a la persona el diálogo ya es el de editar");

        await _estado.AlAbrirAsync();
        _estado.Titulo.Should().StartWith("Editar persona: ").And.Contain("ANA");
    }

    [Fact]
    public async Task Al_crear_despues_de_editar_el_titulo_dice_nueva_persona_desde_que_abre()
    {
        _estado.Parametros = Abrir(Ana);
        await _estado.AlAbrirAsync();
        _estado.AlCerrar();

        _estado.Parametros = Abrir(null);
        _estado.Titulo.Should().Be("Nueva persona", "el modelo de la persona anterior no le da el título al alta");

        await _estado.AlAbrirAsync();
        _estado.Titulo.Should().Be("Nueva persona");
    }

    [Fact]
    public async Task Guardar_sin_documento_deja_el_mensaje_junto_al_campo_y_el_aviso()
    {
        _estado.Parametros = Abrir(null);
        await _estado.AlAbrirAsync();
        // En el diálogo lo hace el DataAnnotationsValidator del EditForm; aquí, lo mismo sobre el contexto que el diálogo le da.
        using var validacion = _estado.Contexto.EnableDataAnnotationsValidation(new ServiceCollection().BuildServiceProvider());

        await _estado.GuardarAsync();

        _estado.Contexto.GetValidationMessages(FieldIdentifier.Create(() => _estado.Modelo.TaxId))
            .Should().Contain("Número de documento obligatorio.", "el mensaje sale junto al campo");
        _avisos.Advertencias.Should().Contain("El número de documento es obligatorio.", "el aviso sigue");
        _servidor.Vistas.Should().NotContain(v => v.Metodo == "POST", "sin el documento no se guarda");
    }

    [Fact]
    public async Task El_contexto_del_formulario_es_el_del_modelo_de_esta_apertura()
    {
        _estado.Parametros = Abrir(Ana);
        await _estado.AlAbrirAsync();
        _estado.Contexto.Model.Should().BeSameAs(_estado.Modelo);

        _estado.AlCerrar();
        _estado.Parametros = Abrir(null);
        await _estado.AlAbrirAsync();
        _estado.Contexto.Model.Should().BeSameAs(_estado.Modelo, "un formulario nuevo no arrastra los mensajes de la persona anterior");
    }
}
