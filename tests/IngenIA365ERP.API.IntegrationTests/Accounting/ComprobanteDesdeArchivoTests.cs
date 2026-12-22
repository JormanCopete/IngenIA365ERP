using System.Net;
using System.Net.Http.Headers;
using ClosedXML.Excel;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Identity;
using static IngenIA365ERP.API.IntegrationTests.Accounting.ContabilidadE2E;

namespace IngenIA365ERP.API.IntegrationTests.Accounting;

/// <summary>
/// Feature 038 por HTTP, con el lector de archivos y la base reales: la plantilla descargada se llena y se carga; revisar no guarda; con errores no se
/// aplica; lo cargado es un borrador que se contabiliza; y el mismo archivo se avisa la segunda vez.
/// </summary>
[Collection(ContabilidadCollection.Nombre)]
public class ComprobanteDesdeArchivoTests(CentralIdentityApiFixture fx)
{
    private const string Ruta = "/api/accounting/documents/plano";
    private const string Caja = "11050501";
    private const string Cartera = "14050501";

    [Fact]
    public async Task Se_descarga_se_revisa_se_corrige_se_carga_y_se_contabiliza()
    {
        var coop = await CooperativaAisladaAsync(fx, "comprobantearchivo", 2026);
        using var http = fx.CreateClient();
        var admin = coop.TokenAdmin;
        await CrearAuxiliarAsync(http, admin, Caja, "Caja general");
        await CrearCuentaAsync(http, admin, Cartera, "Créditos de consumo", "140505", ["CNT"], tercero: true, cruce: true);
        var persona = await CrearPersonaAsync(http, admin, "Asociado");
        var documento = await DocumentoDeAsync(http, admin, persona);

        foreach (var ruta in new[] { "guide", "guide.pdf" })
            (await EnviarAsync(http, admin, HttpMethod.Get, $"{Ruta}/{ruta}", null)).StatusCode.Should().Be(HttpStatusCode.OK, ruta);
        var plantilla = await EnviarAsync(http, admin, HttpMethod.Get, $"{Ruta}/template.xlsx", null);
        plantilla.StatusCode.Should().Be(HttpStatusCode.OK, await plantilla.Content.ReadAsStringAsync());
        var vacia = await plantilla.Content.ReadAsByteArrayAsync();

        // Con errores: la revisión responde 200 y los dice todos; aplicar, 422 y nada guardado.
        var malo = Llenar(vacia, (Cartera, 250_000.55m, null, "9999999990"), (Caja, 250_000m));
        var revision = await LeerAsync(await ImportarAsync(http, admin, "review", malo));
        revision.GetProperty("valid").GetBoolean().Should().BeFalse();
        revision.GetProperty("errors").EnumerateArray().Select(e => (e.GetProperty("row").GetInt32(), e.GetProperty("column").GetString()))
            .Should().BeEquivalentTo(new[] { (0, "debito"), (2, "tercero"), (2, "tipoDocumento") });
        var rechazo = await ImportarAsync(http, admin, "apply", malo);
        rechazo.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodigoDeErrorAsync(rechazo)).Should().Be("Import.Invalid");
        (await GetAsync(http, admin, "/api/accounting/documents")).GetProperty("totalCount").GetInt32().Should().Be(0, "nada a medias");

        // Sin el tipo, la fecha ni la descripción no se revisa.
        (await ImportarAsync(http, admin, "review", malo, conDatos: false)).IsSuccessStatusCode.Should().BeFalse();

        // Corregido, con los centavos de una celda numérica de Excel.
        var bueno = Llenar(vacia, (Cartera, 250_000.55m, "CR-77", documento), (Caja, 250_000.55m));
        revision = await LeerAsync(await ImportarAsync(http, admin, "review", bueno));
        revision.GetProperty("valid").GetBoolean().Should().BeTrue(revision.GetRawText());
        revision.GetProperty("warnings").GetArrayLength().Should().Be(0);
        var carga = await ImportarAsync(http, admin, "apply", bueno);
        carga.StatusCode.Should().Be(HttpStatusCode.OK, await carga.Content.ReadAsStringAsync());
        var borrador = (await LeerAsync(carga)).GetProperty("extra").GetProperty("draftPublicId").GetGuid();

        var guardado = await GetAsync(http, admin, $"/api/accounting/documents/{borrador}");
        guardado.GetProperty("status").GetString().Should().Be("Draft");
        guardado.GetProperty("voucherTypeCode").GetString().Should().Be("CG");
        guardado.GetProperty("description").GetString().Should().Be("Desde archivo");
        guardado.GetProperty("totalDebit").GetDecimal().Should().Be(250_000.55m);
        var linea = guardado.GetProperty("lines").EnumerateArray().Single(l => l.GetProperty("accountCode").GetString() == Cartera);
        linea.GetProperty("personPublicId").GetGuid().Should().Be(persona);
        linea.GetProperty("crossDocumentNumber").GetString().Should().Be("CR-77");

        await ContabilizarBorradorAsync(http, admin, borrador);
        (await EventosDeAuditoriaAsync(http, admin, "Accounting", "Accounting.Vouchers.Imported")).Should().ContainSingle();

        // El mismo archivo otra vez: se avisa y no se impide (la auditoría se escribe aparte: se espera).
        await EventosDeAuditoriaAsync(http, admin, "Accounting", "Import.Applied");
        revision = await LeerAsync(await ImportarAsync(http, admin, "review", bueno));
        revision.GetProperty("valid").GetBoolean().Should().BeTrue();
        revision.GetProperty("warnings").EnumerateArray().Should().ContainSingle(a => a.GetProperty("code").GetString() == "Accounting.Vouchers.FileAlreadyImported");
    }

    /// <summary>Llena la plantilla tal como se descargó: por el nombre de sus encabezados y con números de verdad.</summary>
    private static byte[] Llenar(byte[] plantilla, (string Cuenta, decimal Valor, string? Cruce, string Tercero) debito, (string Cuenta, decimal Valor) credito)
    {
        using var libro = new XLWorkbook(new MemoryStream(plantilla));
        var hoja = libro.Worksheet("Datos");
        IXLCell Celda(int fila, string columna) => hoja.Cell(fila, hoja.Row(1).CellsUsed().Single(c => c.GetString() == columna).Address.ColumnNumber);
        Celda(2, "cuenta").Value = debito.Cuenta;
        Celda(2, "debito").Value = debito.Valor;
        Celda(2, "tercero").Value = debito.Tercero;
        if (debito.Cruce is { } cruce)
        {
            Celda(2, "tipoDocumento").Value = "PG";
            Celda(2, "numeroDocumento").Value = cruce;
        }
        Celda(3, "cuenta").Value = credito.Cuenta;
        Celda(3, "credito").Value = credito.Valor;
        using var salida = new MemoryStream();
        libro.SaveAs(salida);
        return salida.ToArray();
    }

    private static async Task<HttpResponseMessage> ImportarAsync(HttpClient http, string token, string modo, byte[] libro, bool conDatos = true)
    {
        using var contenido = new MultipartFormDataContent { { new ByteArrayContent(libro), "archivo", "comprobante.xlsx" } };
        if (conDatos)
        {
            contenido.Add(new StringContent("CG"), "voucherType");
            contenido.Add(new StringContent("2026-01-15"), "date");
            contenido.Add(new StringContent("Desde archivo"), "description");
        }
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{Ruta}/import?mode={modo}") { Content = contenido };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await http.SendAsync(req);
    }
}
