using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.ElectronicInvoicing.Channels;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Application.Payroll.ElectronicPayroll;
using IngenIA365ERP.Application.Tests.ElectronicInvoicing.Canales.Conecta;
using IngenIA365ERP.Domain.Entities.Payroll;
using IngenIA365ERP.ElectronicInvoicing.Channels;
using IngenIA365ERP.ElectronicInvoicing.Channels.Conecta;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Payroll.ElectronicPayroll;

/// <summary>
/// Un Conecta falso en memoria con las reglas del contrato de la nómina: numera él, busca la clave antes de responder 409 o 422, y a la misma
/// clave le devuelve el mismo documento con 200.
/// </summary>
public sealed class ConectaDeNomina : HttpMessageHandler
{
    public sealed class Doc
    {
        public Guid Id { get; } = Guid.NewGuid();
        public required string Numero { get; init; }
        public required JsonNode Cuerpo { get; init; }
        public required string Ruta { get; init; }
        public string Estado { get; set; } = "Queued";
        public string? Mensaje { get; set; }
        public string Cune => string.Concat(Enumerable.Repeat(Id.ToString("N"), 3));
    }

    private int _numero;
    public Dictionary<string, Doc> PorClave { get; } = [];
    public List<(string Ruta, string Clave, string Tenant, string Cuerpo)> Entregas { get; } = [];
    public string EstadoFinal { get; set; } = "Accepted";
    public string? MensajeDian { get; set; }
    public string Ambiente { get; set; } = "Habilitation";
    public HashSet<string> SinArchivo { get; } = [];
    public string[]? FaltaParaNomina { get; set; } = [];

    /// <summary>Lo que hace la próxima entrega en vez de responder bien. «Después» crea el documento y luego falla.</summary>
    public Queue<Func<HttpResponseMessage>> AntesDeCrear { get; } = new();
    public Queue<Exception> DespuesDeCrear { get; } = new();

    public IEnumerable<string> Claves => Entregas.Select(e => e.Clave);

    public static HttpResponseMessage Problema(HttpStatusCode codigo, object cuerpo) =>
        new(codigo) { Content = new StringContent(JsonSerializer.Serialize(cuerpo), Encoding.UTF8, "application/problem+json") };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var ruta = request.RequestUri!.AbsolutePath;
        if (ruta.EndsWith("/token", StringComparison.Ordinal)) return Json(HttpStatusCode.OK, new { access_token = "t", expires_in = 900 });
        if (ruta.StartsWith("/v1/tenants/", StringComparison.Ordinal))
            return Json(HttpStatusCode.OK, new { id = Guid.NewGuid(), nit = "900123456", legalName = "Cooperativa de prueba", environment = Ambiente, missingToIssue = Array.Empty<string>(), missingForPayroll = FaltaParaNomina });
        if (request.Method == HttpMethod.Post) return Emitir(ruta, request, await request.Content!.ReadAsStringAsync(ct));

        var partes = ruta.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var doc = PorClave.Values.FirstOrDefault(d => d.Id == Guid.Parse(partes[2]));
        if (doc is null) return new HttpResponseMessage(HttpStatusCode.NotFound);
        if (partes.Length == 3)
        {
            if (doc.Estado == "Queued") { doc.Estado = EstadoFinal; doc.Mensaje = MensajeDian; }
            return Json(HttpStatusCode.OK, new
            {
                document = new
                {
                    id = doc.Id, family = "Payroll", documentNumber = doc.Numero, issueDate = doc.Cuerpo["issueDate"]!.GetValue<string>(), uniqueCode = doc.Cune, status = doc.Estado,
                    dianStatusCode = doc.Estado == "Rejected" ? "99" : "00", dianStatusMessage = doc.Mensaje, environment = Ambiente, qrUrl = "https://catalogo.prueba/qr",
                    createdAt = DateTimeOffset.UtcNow, updatedAt = DateTimeOffset.UtcNow,
                },
            });
        }
        if (SinArchivo.Contains(partes[3])) return new HttpResponseMessage(HttpStatusCode.NotFound);
        var archivo = new ByteArrayContent(Encoding.UTF8.GetBytes($"{partes[3]} de {doc.Numero}"));
        archivo.Headers.ContentType = new(partes[3] == "pdf" ? "application/pdf" : "application/xml");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = archivo };
    }

    private HttpResponseMessage Emitir(string ruta, HttpRequestMessage request, string cuerpo)
    {
        var clave = request.Headers.GetValues("Idempotency-Key").Single();
        Entregas.Add((ruta, clave, request.Headers.GetValues("X-Tenant-Id").Single(), cuerpo));
        if (AntesDeCrear.TryDequeue(out var falla)) return falla();
        var json = JsonNode.Parse(cuerpo)!;
        var repetido = PorClave.TryGetValue(clave, out var doc);
        if (!repetido) PorClave[clave] = doc = new Doc { Numero = $"{json["prefix"]!.GetValue<string>()}{++_numero}", Cuerpo = json, Ruta = ruta };
        if (DespuesDeCrear.TryDequeue(out var caida)) throw caida;
        var contenido = json["content"] ?? json["replacement"];
        return Json(repetido ? HttpStatusCode.OK : HttpStatusCode.Accepted, new
        {
            id = doc!.Id, family = "Payroll", documentNumber = doc.Numero, cune = doc.Cune, qrUrl = "https://catalogo.prueba/qr", status = doc.Estado, environment = Ambiente,
            totalEarnings = contenido is null ? 0m : Contenido(contenido).Earnings.Total(), totalDeductions = contenido is null ? 0m : Contenido(contenido).Deductions.Total(),
            totalPaid = 0m, referencedDocumentId = (Guid?)null, replayed = repetido,
        });
    }

    public static Domain.Payroll.ElectronicPayroll.PayrollDocumentContent Contenido(JsonNode n) =>
        n.Deserialize<Domain.Payroll.ElectronicPayroll.PayrollDocumentContent>(ElectronicPayrollMonthLoader.ContractJson)!;

    private static HttpResponseMessage Json(HttpStatusCode codigo, object cuerpo) =>
        new(codigo) { Content = new StringContent(JsonSerializer.Serialize(cuerpo), Encoding.UTF8, "application/json") };
}

/// <summary>El escenario de la transmisión: la nómina de prueba, el adaptador real y un Conecta falso.</summary>
public sealed class TransmisionDePrueba
{
    public static readonly EsperasDeReintento Esperas = new([TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(1)], TimeSpan.FromHours(1), TimeSpan.FromMinutes(2));

    public NominaElectronicaDePrueba P { get; } = new();
    public ConectaDeNomina Conecta { get; } = new();
    public ICredencialesDeCanal Credenciales { get; } = Substitute.For<ICredencialesDeCanal>();
    public DateTime Ahora { get; private set; } = new(2027, 1, 4, 15, 0, 0, DateTimeKind.Utc);
    public IElectronicPayrollGateway Servicio { get; }

    public TransmisionDePrueba()
    {
        Credenciales.ResolverAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(ci => Result.Success(ConectaDePrueba.Credencial(ci.Arg<string>())));
        var canal = new CanalConecta("CONECTA-PRUEBAS", new FabricaDeClientesDePrueba(Conecta), Options.Create(ConectaDePrueba.Opciones()), new TokensDeConecta(), NullLogger<CanalConecta>.Instance);
        Servicio = new NominaEnConecta(new CanalesDeEmision([canal]), Credenciales, new FabricaDeClientesDePrueba(Conecta), new TokensDeConecta(), NullLogger<NominaEnConecta>.Instance);
        P.Habilitar();
        P.Pagar(P.Diciembre, P.Ana, new DateTime(2026, 12, 30, 15, 0, 0));
    }

    public Domain.Entities.Payroll.Transactions.ElectronicPayrollDocument Doc => P.Documento(P.Ana);

    public void Avanzar(TimeSpan cuanto) => P.D.HoyEs(Ahora += cuanto);

    public Task<Result<ElectronicPayrollQueuedDto>> TransmitirAsync(params Guid[] documentos) =>
        new TransmitElectronicPayrollCommandHandler(P.D.Db, P.Loader, Servicio, P.D.Clock, P.D.User, P.D.AuditEmitter)
            .Handle(new TransmitElectronicPayrollCommand(documentos.Length > 0 ? documentos : [Doc.PublicId]), CancellationToken.None);

    public async Task<ElectronicPayrollAttemptDto> ProcesarAsync() =>
        (await new ProcessElectronicPayrollCommandHandler(P.D.Db, Servicio, Esperas, P.D.Clock, P.Sender, P.D.AuditEmitter)
            .Handle(new ProcessElectronicPayrollCommand(Doc.PublicId), CancellationToken.None)).Value;

    public Task<Result> ReintentarAsync() =>
        new RetryElectronicPayrollCommandHandler(P.D.Db, P.D.Clock, P.D.User, P.D.AuditEmitter).Handle(new RetryElectronicPayrollCommand(Doc.PublicId), CancellationToken.None);

    /// <summary>Genera y pide transmitir a Ana.</summary>
    public async Task EnColaAsync()
    {
        await P.GenerarAsync();
        var r = await TransmitirAsync();
        if (r.IsFailure || r.Value.Queued != 1) throw new InvalidOperationException(r.IsFailure ? r.Error.Message : string.Join(" ", r.Value.NotQueued.Select(n => n.Reason)));
    }
}
