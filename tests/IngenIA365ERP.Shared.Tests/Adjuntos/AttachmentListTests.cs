using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Services.Adjuntos;
using IngenIA365ERP.Shared.Tests.Inventario;
using IngenIA365ERP.Shared.Tests.Kit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Adjuntos;

/// <summary>
/// 2026-12-16: la pantalla llama a <c>RefreshAsync</c> por referencia tras subir un archivo, y sus parámetros no cambian, así que la pantalla no
/// vuelve a pintar la lista. Antes, el archivo recién subido no aparecía hasta volver a abrirla. Ninguna prueba de aquí puede pintar el
/// componente a mano: eso taparía la falla.
/// </summary>
public class AttachmentListTests : PruebaDelKit
{
    private static readonly Guid Dueno = Guid.NewGuid();
    private readonly ServidorDeIntegracion _servidor;
    private readonly PuertaDeRespuestas _puerta;
    private readonly IRenderedComponent<AttachmentList> _vista;

    public AttachmentListTests() : this(new ServidorDeIntegracion()) { }

    private AttachmentListTests(ServidorDeIntegracion servidor) : this(servidor, new PuertaDeRespuestas(servidor)) { }

    private AttachmentListTests(ServidorDeIntegracion servidor, PuertaDeRespuestas puerta) : base(servicios => servicios.AddSingleton(s =>
        new AdjuntosClient(new HttpClient(puerta) { BaseAddress = new Uri("https://erp.pruebas") }, servidor.ConSesion().Auth, s.GetRequiredService<IJSRuntime>())))
    {
        (_servidor, _puerta) = (servidor, puerta);
        Responde();
        _puerta.Abrir();
        _vista = Render<AttachmentList>(p => p.Add(x => x.OwnerEntityType, "AccountingDocument").Add(x => x.OwnerEntityPublicId, Dueno));
        _vista.WaitForAssertion(() => _vista.Markup.Should().Contain("Sin soportes."));
        Cargando.Should().BeFalse();
        _puerta.Cerrar();
    }

    [Fact]
    public async Task El_archivo_recien_subido_aparece_al_recargar()
    {
        Responde(Adjunto("acta.pdf"));

        await RecargarAsync();

        _vista.Markup.Should().Contain("acta.pdf").And.NotContain("Sin soportes.");
        Cargando.Should().BeFalse();
    }

    [Fact]
    public async Task La_subida_con_la_autorizacion_vencida_se_confirma_y_se_ve_como_quedo()
    {
        var confirmada = false;
        _servidor.Responder = peticion =>
        {
            if (peticion.Method == HttpMethod.Post) confirmada = true;
            return ServidorDeIntegracion.Json(HttpStatusCode.OK, peticion.Method == HttpMethod.Post
                ? new { }
                : new[] { Adjunto("acta.pdf", porConfirmar: !confirmada) });
        };

        await RecargarAsync();

        confirmada.Should().BeTrue();
        _vista.Markup.Should().Contain("acta.pdf").And.Contain("Disponible").And.NotContain("Subiendo…");
        Cargando.Should().BeFalse();
    }

    [Fact]
    public async Task Si_la_lista_no_se_puede_leer_se_dice()
    {
        _servidor.Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        await RecargarAsync();

        _vista.FindAll(".aviso-error").Should().ContainSingle();
        Cargando.Should().BeFalse();
    }

    [Fact]
    public async Task Al_fallar_despues_de_cargar_tambien_se_pinta_lo_cargado()
    {
        _servidor.Responder = peticion => peticion.Method == HttpMethod.Post
            ? throw new TaskCanceledException("tiempo agotado")
            : ServidorDeIntegracion.Json(HttpStatusCode.OK, new[] { Adjunto("acta.pdf", porConfirmar: true) });

        try { await RecargarAsync(); }
        catch (TaskCanceledException) { _servidor.Vistas.Should().NotBeEmpty("el error es de la confirmación, no de la prueba"); }

        _vista.Markup.Should().Contain("acta.pdf");
        Cargando.Should().BeFalse();
    }

    private bool Cargando => _vista.Find(".zona-cargable").GetAttribute("aria-busy") == "true";

    /// <summary>Como la pantalla tras subir: llama al método por referencia y espera, sin volver a pintar.</summary>
    private async Task RecargarAsync()
    {
        Task recarga = null!;
        await _vista.InvokeAsync(() => { recarga = _vista.Instance.RefreshAsync(); });
        _puerta.Abrir();
        await recarga;
    }

    private void Responde(params object[] adjuntos) => _servidor.Responder = _ => ServidorDeIntegracion.Json(HttpStatusCode.OK, adjuntos);

    private static object Adjunto(string nombre, bool porConfirmar = false) => new
    {
        publicId = Guid.NewGuid(), ownerEntityType = "AccountingDocument", ownerEntityPublicId = Dueno, fileName = nombre, contentType = "application/pdf",
        sizeBytes = 2048L, sha256Hex = "", createdAt = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc), createdBy = "pruebas", canDelete = true,
        status = porConfirmar ? EstadosDeAdjunto.Subiendo : EstadosDeAdjunto.Disponible, format = 2, rejectionReason = (string?)null, needsConfirmation = porConfirmar,
    };
}
