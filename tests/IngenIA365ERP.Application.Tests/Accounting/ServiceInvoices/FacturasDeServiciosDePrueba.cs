using System.Globalization;
using System.IO.Compression;
using System.Text;
using IngenIA365ERP.Application.Accounting.ServiceInvoices;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.FacturasElectronicas;
using IngenIA365ERP.Application.Common.Integration.Treasury;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Common.Taxation;
using IngenIA365ERP.Application.Core.Taxes;
using IngenIA365ERP.Application.ElectronicInvoicing;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Application.ElectronicInvoicing.Numeracion;
using IngenIA365ERP.Application.Inventory.Integration;
using IngenIA365ERP.Application.Inventory.Purchasing;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Application.Tests.ElectronicInvoicing;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Common.Parametros;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.Payroll;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Dian;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Enums.Payroll;
using IngenIA365ERP.Domain.Payroll.Calculation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using P = IngenIA365ERP.Domain.Accounting.ServiceInvoices.ParametrosDeFacturasDeServicios;

namespace IngenIA365ERP.Application.Tests.Accounting.ServiceInvoices;

/// <summary>Feature 039, D1: la contabilidad de prueba con las cuentas, la configuración y dos proveedores inventados para las facturas de servicios.</summary>
public sealed class FacturasDeServiciosDePrueba
{
    public const string Cufe = "ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789";

    public ContabilidadTestData C { get; }
    public TestApplicationDbContext Db => C.Db;
    public ChartOfAccount Telefonia { get; }
    public ChartOfAccount Software { get; }
    public ChartOfAccount PorPagar { get; }
    public ChartOfAccount Redondeo { get; }
    public ChartOfAccount Iva { get; }
    public ChartOfAccount Retencion { get; }
    public ChartOfAccount Bancos { get; }
    public Person Operador { get; }
    public Person Desarrollador { get; }
    public ICuentasPorPagarEnTesoreria Tesoreria { get; } = Substitute.For<ICuentasPorPagarEnTesoreria>();

    public FacturasDeServiciosDePrueba()
    {
        C = new ContabilidadTestData();
        Telefonia = C.Cuenta("53153501", centro: true);
        Software = C.Cuenta("53159501");
        PorPagar = C.Cuenta("24959501", AccountNature.Credit, tercero: true, cruce: true);
        Redondeo = C.Cuenta("53959501");
        Iva = C.Cuenta("24080501");
        Retencion = C.Cuenta("24361501", AccountNature.Credit, tercero: true, baseGravable: true, tarifa: 0.04m);
        Bancos = C.Cuenta("11100501");
        Db.CrossDocumentTypes.Add(new CrossDocumentType { Code = "FC", Name = "Factura de compra", IsSeeded = true, CreatedBy = "test" });
        Operador = new Person { PersonType = "02", TaxId = "900000101", BusinessName = "Telefonía de Muestra S.A.S.", FirstName = "", LastName = "", IsVatResponsible = true, IsObligatedToInvoice = true };
        Desarrollador = new Person { PersonType = "02", TaxId = "900000202", BusinessName = "Software de Muestra S.A.S.", FirstName = "", LastName = "", IsObligatedToInvoice = true, IsIncomeTaxFiler = true };
        Db.People.AddRange(Operador, Desarrollador);
        Db.PayrollLegalParameters.Add(new PayrollLegalParameter { Code = LegalParameterCodes.Uvt, Name = "UVT", Kind = LegalParameterKind.Amount, Value = 50_000m, ValidFrom = new DateTime(2026, 1, 1) });
        Db.SaveChanges();
        Parametro(P.CuentaPorPagar, PorPagar.Code);
        Parametro(P.CuentaDeRedondeo, Redondeo.Code);
        Parametro(P.CuentaDeIvaDescontable, Iva.Code);
        Tesoreria.OrdenQueLaPagaAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((string?)null);
    }

    public void Parametro(string clave, string valor)
    {
        Db.ParameterVersions.Add(new ParameterVersion { Module = P.Modulo, Key = clave, ScopeKind = ParameterScopeKind.None, ScopeId = 0, Value = valor, ValidFrom = new DateOnly(2026, 1, 1), Reason = "prueba" });
        Db.SaveChanges();
    }

    // ---------------------------------------------------------------------------------------------- servicios --

    public LectorDeParametros Parametros() => new(Db);
    public ConfiguracionDeFacturasDeServicios Configuracion() => new(Db, Parametros());
    public ConstructorDeFactura Constructor() => new(Db, C.Clock, C.Alcance, Configuracion());
    public ArmadorDelAsiento Armador() => new(Db, C.Poster);
    public PropuestasDeLaFactura Propuestas() => new(Db, new LectorDeCatalogoTributario(Db, new LectorDeUvt(Db), Parametros()));
    public GuardaDeDuplicados Duplicados() => new(new FacturasDeServiciosRegistradas(Db), new FacturasDeCompraRegistradas(Db));
    public SaldoDeLaFactura Saldo() => new(Db);

    public IAlertas Alertas { get; } = Substitute.For<IAlertas>();

    public EmisionDeServicios Emision()
    {
        var servicios = new ServiceCollection();
        servicios.AddSingleton<IFuenteDeDocumentoElectronico>(_ => Fuente());
        var guardia = new GuardiaDeEmisionFiscal(Parametros(), Db, new CanalesDePrueba(new CanalDePrueba(GuardiaDeEmisionFiscal.CanalSimulado, CanalDePrueba.Completas())), EntregaDelComercio.I4);
        return new EmisionDeServicios(Db, guardia, new NumeradorFiscal(Db, Substitute.For<IngenIA365ERP.Application.Inventory.Common.ICerrojoDeInventario>()), Prefijos(), new RegistroDeDocumentoElectronico(Db, C.Clock),
            new ConstructorDelCanonico(Parametros()), servicios.BuildServiceProvider());
    }

    public PrefijosDeLosModulos Prefijos() => new(Db, [new PrefijosDeInventario(Db), new PrefijosDeContabilidad(Db, Parametros(), C.Clock)]);
    public FuenteDeEmisionDeContabilidad Fuente() => new(Db, C.Clock, C.User, Confirmacion(), Anulacion(), Radian());
    public EventosRadianDeServicios Radian() => new(Db, C.Clock, C.User, Alertas);
    public ConfirmacionDeFacturaDeServicios Confirmacion() => new(Db, C.Clock, C.User, Configuracion(), Armador(), Duplicados(), C.Poster, Emision(), Alertas);
    public AnulacionDeFacturaDeServicios Anulacion() => new(Db, C.Clock, C.User, C.Poster, Saldo(), Tesoreria, Alertas);

    /// <summary>Deja lista la emisión del documento soporte: configuración, resolución DSE del 1 al 100 y una persona no obligada a facturar.</summary>
    public (DianNumberingResolution Resolucion, Person Vendedor) ConEmision()
    {
        Db.ElectronicEmissionSettings.Add(new ElectronicEmissionSetting
        {
            Mode = EmissionMode.TechnologyProvider, ChannelCode = GuardiaDeEmisionFiscal.CanalSimulado, Environment = DianEnvironment.Testing, CredentialKey = "k.SIMULADO.json",
            CredentialVerifiedAt = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), IssuerTaxId = "900555444", IssuerCheckDigit = "1", IssuerBusinessName = "Empresa de Muestra",
            IssuerAddress = "Calle 1", IssuerMunicipalityDaneCode = "76001", IssuerEmail = "fe@muestra.example", IsEnabled = true, ValidFrom = new DateOnly(2026, 1, 1), Reason = "prueba",
        });
        var resolucion = new DianNumberingResolution
        {
            Kind = ResolutionKind.SupportDocument, ResolutionNumber = "18760000001", ResolutionDate = new DateOnly(2025, 12, 20), Prefix = "DSE", RangeTo = 100, RangeFrom = 1,
            ValidFrom = new DateOnly(2026, 1, 1), ValidTo = new DateOnly(2026, 12, 31), Environment = DianEnvironment.Testing, IsActive = true,
        };
        resolucion.Channels.Add(new DianResolutionChannel { Resolution = resolucion, ChannelCode = GuardiaDeEmisionFiscal.CanalSimulado, ValidFrom = new DateOnly(2026, 1, 1) });
        Db.DianNumberingResolutions.Add(resolucion);
        var vendedor = new Person
        {
            PersonType = "01", IdType = "CC", TaxId = "1000000301", FirstName = "Persona", LastName = "De Muestra", IsObligatedToInvoice = false, Address = "Carrera 2", DaneCityCode = "76001",
            Email = "persona@muestra.example", Mobile = "3000000000",
        };
        Db.People.Add(vendedor);
        Db.SaveChanges();
        return (resolucion, vendedor);
    }

    /// <summary>Un documento soporte de aseo, una línea, a una persona no obligada.</summary>
    public ServiceInvoiceInput DeAseo(Person vendedor, decimal valor = 200_000m, DateOnly? fecha = null, bool semanal = false) => new()
    {
        Kind = ServiceInvoiceKind.SupportDocument, SupplierPublicId = vendedor.PublicId, IssueDate = fecha ?? ContabilidadTestData.Marzo15, PostingDate = fecha ?? ContabilidadTestData.Marzo15,
        IsWeekly = semanal, Lines = [new ServiceInvoiceLineInput { Description = "Servicio de aseo", UnitPrice = valor, AccountCode = Software.Code }],
    };

    public Task<Result<ServiceInvoicePrefillDto>> PrellenarAsync(byte[] contenido, string nombre = "factura.xml") =>
        new PrefillServiceInvoiceQueryHandler(Db, C.Clock, new LectorDeFacturaUbl(), Configuracion(), Propuestas(), Duplicados()).Handle(new PrefillServiceInvoiceQuery(contenido, nombre), default);

    public Task<Result<ServiceInvoiceSavedDto>> GuardarAsync(ServiceInvoiceInput e, Guid? id = null) =>
        new SaveServiceInvoiceCommandHandler(Db, C.Clock, C.User, Constructor(), Armador(), Duplicados()).Handle(new SaveServiceInvoiceCommand(id, e), default);

    public Task<Result<ServiceInvoiceConfirmedDto>> ConfirmarAsync(Guid id) =>
        new ConfirmServiceInvoiceCommandHandler(Confirmacion()).Handle(new ConfirmServiceInvoiceCommand(id), default);

    public Task<Result<ServiceInvoiceConfirmedDto>> AnularAsync(Guid id, string motivo = "Se digitó mal") =>
        new VoidServiceInvoiceCommandHandler(Db, C.Clock, C.User, Anulacion(), Confirmacion()).Handle(new VoidServiceInvoiceCommand(id, motivo), default);

    public async Task<ServiceInvoiceDetailDto> DetalleAsync(Guid id) => (await new GetServiceInvoiceQueryHandler(Db, Saldo(), C.Alcance).Handle(new GetServiceInvoiceQuery(id), default)).Value;

    public async Task<Guid> ConfirmadaAsync(ServiceInvoiceInput e)
    {
        var guardada = await GuardarAsync(e);
        if (guardada.IsFailure) throw new InvalidOperationException(guardada.Error.Message);
        var r = await ConfirmarAsync(guardada.Value.PublicId);
        if (r.IsFailure) throw new InvalidOperationException(r.Error.Message);
        return guardada.Value.PublicId;
    }

    public async Task<List<(string Cuenta, decimal Debito, decimal Credito)>> AsientoAsync(Guid factura)
    {
        var f = await Db.ServiceInvoices.AsNoTracking().SingleAsync(x => x.PublicId == factura);
        return (await Db.JournalEntries.AsNoTracking().Include(j => j.Account).Where(j => j.DocumentId == f.AccountingDocumentId).OrderBy(j => j.LineNumber).ToListAsync())
            .Select(j => (j.Account!.Code, j.Debit, j.Credit)).ToList();
    }

    // ----------------------------------------------------------------------------------------------- facturas --

    /// <summary>Una factura digitada de una línea al desarrollador.</summary>
    public ServiceInvoiceInput DeSoftware(string numero = "77", decimal valor = 1_933_750m, bool credito = true) => new()
    {
        SupplierPublicId = Desarrollador.PublicId, Prefix = "SW", Number = numero, IssueDate = ContabilidadTestData.Marzo15, PostingDate = ContabilidadTestData.Marzo15,
        DueDate = credito ? new DateOnly(2026, 4, 14) : null, IsCredit = credito,
        Lines = [new ServiceInvoiceLineInput { Description = "Licencia mensual", UnitPrice = valor, AccountCode = Software.Code }],
    };

    private sealed record LineaXml(string Descripcion, decimal Valor, decimal Iva, decimal Consumo);

    /// <summary>
    /// La factura tipo de telefonía con datos inventados: diez líneas, IVA del 19 %, consumo del 4 % en dos, 50,52 en las líneas contra 50,53 del total,
    /// 66.330,00 a pagar, autorretenedor y vencimiento a cuatro días.
    /// </summary>
    public static byte[] XmlDeTelefonia()
    {
        LineaXml[] lineas =
        [
            new("Ajuste", 2.00m, 0, 0), new("Identificador", 78.95m, 15, 0), new("Datos", 1_221.05m, 232, 48.84m), new("Plan de voz", 49_031.58m, 9_316, 0), new("Correo de voz", 1_678.95m, 319, 0),
            new("Larga distancia", 1_594.74m, 303, 0), new("Mensajes", 505.26m, 96, 0), new("Contenido", 42.11m, 8, 1.68m), new("Seguro", 1_257.89m, 239, 0), new("Llamada en espera", 284.21m, 54, 0),
        ];
        return Xml("TEL", "1001", "900000101", "Telefonía de Muestra S.A.S.", "O-13;O-15", new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 14), 2, 55_697.00m, 55_694.74m, 66_330.00m,
            lineas, 10_582.00m, 50.53m);
    }

    /// <summary>La factura tipo de software con datos inventados: una línea sin impuestos, dice contado y vence a treinta días.</summary>
    public static byte[] XmlDeSoftware() =>
        Xml("SW", "501", "900000202", "Software de Muestra S.A.S.", "R-99-PN", new DateOnly(2026, 3, 12), new DateOnly(2026, 4, 11), 1, 1_933_750m, 0m, 1_933_750m,
            [new("Licencia mensual", 1_933_750m, 0, 0)], 0m, 0m);

    public static byte[] Zip(byte[] xml)
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var s = zip.CreateEntry("factura.xml").Open()) s.Write(xml);
            using (var s = zip.CreateEntry("factura.pdf").Open()) s.Write("%PDF-1.4 muestra"u8);
        }
        return memoria.ToArray();
    }

    private static byte[] Xml(string prefijo, string numero, string nit, string nombre, string responsabilidades, DateOnly emision, DateOnly vence, int formaDePago, decimal subtotal,
        decimal gravado, decimal aPagar, LineaXml[] lineas, decimal iva, decimal consumo)
    {
        static string N(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        static string Impuesto(string codigo, string nombre, decimal b, decimal tarifa, decimal valor) => valor == 0m ? string.Empty :
            $"<cac:TaxTotal><cbc:TaxAmount currencyID=\"COP\">{N(valor)}</cbc:TaxAmount><cac:TaxSubtotal><cbc:TaxableAmount currencyID=\"COP\">{N(b)}</cbc:TaxableAmount>"
            + $"<cbc:TaxAmount currencyID=\"COP\">{N(valor)}</cbc:TaxAmount><cac:TaxCategory><cbc:Percent>{N(tarifa)}</cbc:Percent><cac:TaxScheme><cbc:ID>{codigo}</cbc:ID>"
            + $"<cbc:Name>{nombre}</cbc:Name></cac:TaxScheme></cac:TaxCategory></cac:TaxSubtotal></cac:TaxTotal>";
        var cuerpo = new StringBuilder();
        for (var i = 0; i < lineas.Length; i++)
        {
            var l = lineas[i];
            cuerpo.Append($"<cac:InvoiceLine><cbc:ID>{i + 1}</cbc:ID><cbc:InvoicedQuantity unitCode=\"94\">1</cbc:InvoicedQuantity>"
                + $"<cbc:LineExtensionAmount currencyID=\"COP\">{N(l.Valor)}</cbc:LineExtensionAmount>{Impuesto("01", "IVA", l.Valor, 19, l.Iva)}{Impuesto("04", "INC", l.Valor, 4, l.Consumo)}"
                + $"<cac:Item><cbc:Description>{l.Descripcion}</cbc:Description></cac:Item><cac:Price><cbc:PriceAmount currencyID=\"COP\">{N(l.Valor)}</cbc:PriceAmount>"
                + "<cbc:BaseQuantity unitCode=\"94\">1</cbc:BaseQuantity></cac:Price></cac:InvoiceLine>");
        }
        var conConsumo = lineas.Where(l => l.Consumo != 0m).Sum(l => l.Valor);
        return Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Invoice xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:Invoice-2\" "
            + "xmlns:cac=\"urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2\" xmlns:cbc=\"urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2\" "
            + "xmlns:ext=\"urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2\" xmlns:sts=\"dian:gov:co:facturaelectronica:Structures-2-1\">"
            + $"<ext:UBLExtensions><ext:UBLExtension><ext:ExtensionContent><sts:DianExtensions><sts:InvoiceControl><sts:AuthorizedInvoices><sts:Prefix>{prefijo}</sts:Prefix>"
            + "</sts:AuthorizedInvoices></sts:InvoiceControl></sts:DianExtensions></ext:ExtensionContent></ext:UBLExtension></ext:UBLExtensions>"
            + $"<cbc:ID>{prefijo}{numero}</cbc:ID><cbc:UUID schemeName=\"CUFE-SHA384\">{Cufe[..88]}{nit[^8..]}</cbc:UUID><cbc:IssueDate>{emision:yyyy-MM-dd}</cbc:IssueDate>"
            + $"<cbc:DueDate>{vence:yyyy-MM-dd}</cbc:DueDate><cbc:InvoiceTypeCode>01</cbc:InvoiceTypeCode><cac:AccountingSupplierParty><cbc:AdditionalAccountID>1</cbc:AdditionalAccountID><cac:Party>"
            + $"<cac:PartyTaxScheme><cbc:RegistrationName>{nombre}</cbc:RegistrationName><cbc:CompanyID schemeID=\"1\" schemeName=\"31\">{nit}</cbc:CompanyID>"
            + $"<cbc:TaxLevelCode listName=\"48\">{responsabilidades}</cbc:TaxLevelCode></cac:PartyTaxScheme></cac:Party></cac:AccountingSupplierParty>"
            + $"<cac:PaymentMeans><cbc:ID>{formaDePago}</cbc:ID><cbc:PaymentMeansCode>ZZZ</cbc:PaymentMeansCode><cbc:PaymentDueDate>{vence:yyyy-MM-dd}</cbc:PaymentDueDate></cac:PaymentMeans>"
            + Impuesto("01", "IVA", gravado, 19, iva) + Impuesto("04", "INC", conConsumo, 4, consumo)
            + $"<cac:LegalMonetaryTotal><cbc:LineExtensionAmount currencyID=\"COP\">{N(subtotal)}</cbc:LineExtensionAmount><cbc:TaxExclusiveAmount currencyID=\"COP\">{N(gravado)}</cbc:TaxExclusiveAmount>"
            + $"<cbc:TaxInclusiveAmount currencyID=\"COP\">{N(aPagar)}</cbc:TaxInclusiveAmount><cbc:PayableAmount currencyID=\"COP\">{N(aPagar)}</cbc:PayableAmount></cac:LegalMonetaryTotal>"
            + cuerpo + "</Invoice>");
    }
}
