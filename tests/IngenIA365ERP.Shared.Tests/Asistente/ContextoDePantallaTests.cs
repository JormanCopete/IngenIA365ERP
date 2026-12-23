using System.Net;
using FluentAssertions;
using IngenIA365ERP.Shared.Services.Asistente;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Asistente;

/// <summary>Feature 041 (FR-020): la pregunta lleva el informe y el error de la pantalla actual, y de ninguna otra.</summary>
public class ContextoDePantallaTests
{
    private string _ruta = "/contabilidad/libro-auxiliar?x=1";

    private async Task<ContextoDePantalla> ConsultarAsync(string url, HttpStatusCode estado = HttpStatusCode.OK)
    {
        var contexto = new ContextoDePantalla { RutaActual = () => _ruta };
        using var cliente = new HttpClient(new ConsultasDeInformeHandler(contexto) { InnerHandler = new Respuesta(estado) }) { BaseAddress = new Uri("https://api.test") };
        await cliente.GetAsync(url);
        return contexto;
    }

    [Theory]
    [InlineData("/api/reports/accounting/ledger?from=2026-01-01")]
    [InlineData("/api/lending/person-statement?personPublicId=5")]
    public async Task Anota_el_informe_que_la_pantalla_consulto(string url)
    {
        var contexto = await ConsultarAsync(url);
        contexto.Actual().Query.Should().Be(url);
        contexto.Actual().Route.Should().Be("/contabilidad/libro-auxiliar");
        _ruta = "/personas";
        contexto.Actual().Query.Should().BeNull("ese informe era de otra pantalla");
    }

    [Theory]
    [InlineData("/api/persons?q=ana", HttpStatusCode.OK)]
    [InlineData("/api/reports/accounting/ledger", HttpStatusCode.Forbidden)]
    public async Task No_anota_lo_que_no_es_informe_o_fallo(string url, HttpStatusCode estado) => (await ConsultarAsync(url, estado)).Actual().Query.Should().BeNull();

    [Fact]
    public void El_error_es_de_su_pantalla()
    {
        var contexto = new ContextoDePantalla { RutaActual = () => _ruta };
        contexto.AnotarError("El período está cerrado.");
        contexto.Actual().LastError.Should().Be("El período está cerrado.");
        _ruta = "/personas";
        contexto.Actual().LastError.Should().BeNull();
    }

    private sealed class Respuesta(HttpStatusCode estado) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(estado) { RequestMessage = request });
    }
}
