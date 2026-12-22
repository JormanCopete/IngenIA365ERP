using FluentAssertions;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace IngenIA365ERP.Application.Tests.Accounting.ServiceInvoices;

/// <summary>Feature 039: el modelo real de las facturas de servicios en los dos motores —InMemory no hace cumplir únicos ni traduce a SQL—.</summary>
public class ModeloDeFacturasDeServiciosTests
{
    private static ApplicationDbContext Contexto(bool postgres)
    {
        var b = new DbContextOptionsBuilder<ApplicationDbContext>().ConfigureWarnings(w => w.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning));
        return new ApplicationDbContext((postgres
            ? b.UseNpgsql("Host=localhost;Database=x;Username=y;Password=z")
            : b.UseSqlServer("Server=localhost;Database=x;User Id=y;Password=z;TrustServerCertificate=True")).Options);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Las_tablas_y_sus_unicos_existen_en_los_dos_motores(bool postgres)
    {
        using var db = Contexto(postgres);

        string? Tabla<T>() => db.Model.FindEntityType(typeof(T))!.GetTableName();
        new[] { Tabla<ServiceInvoice>(), Tabla<ServiceInvoiceLine>(), Tabla<ServiceInvoiceTax>(), Tabla<ServiceInvoicePartySnapshot>(), Tabla<ServiceInvoiceRadianEvent>(), Tabla<ServiceInvoiceDefault>() }
            .Should().Equal("ACC_ServiceInvoices", "ACC_ServiceInvoiceLines", "ACC_ServiceInvoiceTaxes", "ACC_ServiceInvoicePartySnapshots", "ACC_ServiceInvoiceRadianEvents", "ACC_ServiceInvoiceDefaults");
        string?[] Unicos<T>() => [.. db.Model.FindEntityType(typeof(T))!.GetIndexes().Where(i => i.IsUnique).Select(i => i.GetDatabaseName())];
        Unicos<ServiceInvoice>().Should().Contain(["UK_ACC_ServiceInvoices_Supplier_Kind_Number", "UK_ACC_ServiceInvoices_Cufe"]);
        Unicos<ServiceInvoiceRadianEvent>().Should().Contain("UK_ACC_ServiceInvoiceRadianEvents_Invoice_Event");
        Unicos<ServiceInvoiceDefault>().Should().Contain("UK_ACC_ServiceInvoiceDefaults_Supplier");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Las_consultas_del_informe_y_de_la_revision_se_traducen_a_SQL(bool postgres)
    {
        using var db = Contexto(postgres);
        var facturas = db.ServiceInvoices.AsNoTracking().Where(f => f.Status != ServiceInvoiceStatus.Discarded);

        var sql = new[]
        {
            facturas.OrderBy(f => f.IssueDate).Select(f => new { F = f, P = f.Supplier!, Tipo = f.AccountingDocument!.VoucherType!.Code, Contable = (Domain.Enums.Accounting.DocumentStatus?)f.AccountingDocument.Status }).ToQueryString(),
            (from f in facturas join e in db.ElectronicDocuments on f.PublicId equals e.SourceDocumentPublicId select new { f.Id, e.Status }).ToQueryString(),
            (from f in facturas join e in db.ServiceInvoiceRadianEvents on f.Id equals e.ServiceInvoiceId select new { f.Id, e.EventCode, e.Status }).ToQueryString(),
            facturas.Where(f => db.ServiceInvoiceRadianEvents.Any(e => e.ServiceInvoiceId == f.Id && e.Status == SupplierInvoiceEventStatus.Pending)).ToQueryString(),
        };

        sql.Should().OnlyContain(s => s.Contains("ACC_ServiceInvoices"));
    }
}
