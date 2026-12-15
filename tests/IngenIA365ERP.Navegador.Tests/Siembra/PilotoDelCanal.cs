using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.API.IntegrationTests.CanalDigital;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.API.IntegrationTests.Lending;
using IngenIA365ERP.API.IntegrationTests.Lending.Deposits;
using IngenIA365ERP.API.IntegrationTests.Receipts;
using IngenIA365ERP.Navegador.Tests.Infraestructura;

namespace IngenIA365ERP.Navegador.Tests.Siembra;

/// <summary>
/// Dos cooperativas con el canal digital encendido (feature 021), para recorrer <c>specs/021-canal-asociados-pagos/quickstart.md</c> con el
/// canal de verdad: una asociada con dos créditos y aportes habilitada en las dos, y otra persona habilitada sin correo ni celular. Las
/// credenciales de la pasarela no se siembran: se guardan por la pantalla de destinos o por su ruta.
/// </summary>
public sealed class PilotoDelCanal
{
    public required string Token { get; init; }
    public required Usuario Administrador { get; init; }
    public required Guid Cooperativa { get; init; }
    public required Guid Destino { get; init; }
    public required Guid Asociado { get; init; }
    public required string DocumentoDelAsociado { get; init; }
    public required Guid CreditoA { get; init; }
    public required Guid CreditoB { get; init; }
    public required Guid CuentaDeAportes { get; init; }
    public required Guid PersonaSinContacto { get; init; }
    public required string DocumentoSinContacto { get; init; }
    public required Guid SegundaCooperativa { get; init; }
    public required Usuario AdministradorDeLaSegunda { get; init; }
    public required Guid PersonaEnLaSegunda { get; init; }

    public static Task<PilotoDelCanal> PrepararAsync(ProductoCompleto producto) => UnaVez.PorProductoAsync(producto, "canal", async () =>
    {
        if (CanalDeLaCorrida.Url is null) throw new InvalidOperationException("Falta CANAL_URL: la dirección del canal digital ya arriba.");
        using var http = producto.Api.CreateClient();
        var una = await CanalE2E.PreparadoAsync(producto.Api, http, "canaluno");
        var t = una.Token;
        await CaptacionesE2E.AlcanceTotalDelAdministradorAsync(producto.Api, una.Caja.Escenario.Coop);
        var aportes = await CajaE2E.CuentaDeAportesAsync(producto.Api, http, una.Caja);
        await PublicarAportesAsync(http, t, una.Destino);
        var documento = await ContabilidadE2E.DocumentoDeAsync(http, t, una.Persona);
        var sinContacto = await AsociadoAsync(http, t, "Sincontacto", "66990011", correo: null);
        await HabilitarAsync(http, t, sinContacto);

        var dos = await CanalE2E.PreparadoAsync(producto.Api, http, "canaldos");
        var enLaSegunda = await AsociadoAsync(http, dos.Token, "Cajacanaluno", documento, $"cajacanaluno.{documento}@coop.desembolso.test");

        return new PilotoDelCanal
        {
            Token = t,
            Administrador = await Ingreso.ConSegundoFactorAsync(http, t, una.Caja.Escenario.Coop.CorreoAdmin!, "Car-recaudo_canaluno-2026!"),
            Cooperativa = una.Cooperativa,
            Destino = una.Destino,
            Asociado = una.Persona,
            DocumentoDelAsociado = documento,
            CreditoA = una.Caja.CreditoA,
            CreditoB = una.Caja.CreditoB,
            CuentaDeAportes = aportes,
            PersonaSinContacto = sinContacto,
            DocumentoSinContacto = "66990011",
            SegundaCooperativa = dos.Cooperativa,
            AdministradorDeLaSegunda = await Ingreso.ConSegundoFactorAsync(http, dos.Token, dos.Caja.Escenario.Coop.CorreoAdmin!, "Car-recaudo_canaldos-2026!"),
            PersonaEnLaSegunda = enLaSegunda,
        };
    });

    private static Task PublicarAportesAsync(HttpClient http, string token, Guid destino) =>
        InventarioE2E.ExitoAsync(http, token, HttpMethod.Post, "/api/channel/concepts", new
        {
            kind = "Contribution", lineCode = (string?)null, destinationPublicId = destino, allowDue = true, allowPartial = true, partialMinimum = 10_000m,
            allowPrepayment = false, allowPayoff = false, canCombine = true, defaultPrepaymentChoice = (string?)null, publishStatement = false,
            publishCertificate = false, publishTaxCertificate = false,
        });

    private static Task HabilitarAsync(HttpClient http, string token, Guid persona) =>
        InventarioE2E.ExitoAsync(http, token, HttpMethod.Post, "/api/channel/enablements", new { personPublicId = persona });

    private static async Task<Guid> AsociadoAsync(HttpClient http, string token, string nombre, string documento, string? correo)
    {
        var alta = await CarteraE2E.EnviarAsync(http, token, HttpMethod.Post, "/api/core/associates/with-person", new
        {
            person = new { idType = "C", taxId = documento, firstName = nombre, lastName = "Desembolso", mobile = correo is null ? null : "3001234560", email = correo },
            associate = new { joinDate = new DateOnly(2024, 1, 15), contributionRate = 5m },
        });
        alta.StatusCode.Should().Be(System.Net.HttpStatusCode.Created, $"asociado {nombre}: «{await alta.Content.ReadAsStringAsync()}»");
        return (await CarteraE2E.LeerAsync(alta)).GetProperty("personPublicId").GetGuid();
    }
}
