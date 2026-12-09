using FluentAssertions;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Inventory.Reports;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Inventory.Reports;

/// <summary>
/// Los filtros de punto, caja y sesión de las vistas de ventas toman la caja de la venta (la del POS o, en oficina, la caja donde se cobró:
/// <see cref="DatosDeVentasYCaja.DocumentosAsync"/>). Las pruebas de las vistas corren en memoria, que no traduce a SQL: ésta arma las mismas
/// consultas contra el modelo de PostgreSQL y el de SQL Server, sin conexión, para que una expresión que la base no sepa ejecutar no llegue a
/// producción. Pedido del dueño del 2026-12-09. (nuevo)
/// </summary>
public class LugarDeLaVentaEnSqlTests
{
    private static ApplicationDbContext Base(bool postgres)
    {
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>()
            .ConfigureWarnings(w => w.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning));
        builder = postgres
            ? builder.UseNpgsql("Host=localhost;Database=x;Username=y;Password=z")
            : builder.UseSqlServer("Server=localhost;Database=x;User Id=y;Password=z;TrustServerCertificate=True");
        return new ApplicationDbContext(builder.Options);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Los_filtros_de_caja_con_la_caja_donde_se_cobro_se_traducen_en_los_dos_motores(bool postgres)
    {
        using var db = Base(postgres);
        var alcance = Substitute.For<IAlcanceDeInventario>();
        alcance.ObtenerAsync(Arg.Any<CancellationToken>()).Returns(AlcanceDeInventario.Total);
        var datos = new DatosDeVentasYCaja(db, alcance);

        var documentos = await datos.DocumentosAsync(new FiltrosDeInformeDeInventario(), new FiltrosDeCaja(1, 2, 3), new DateOnly(2026, 12, 9), default);
        var ventas = documentos.Where(d => d.Status == DocumentStatus.Confirmed).Select(d => new { d.Id, d.CashRegisterId, d.Total });
        var pagos = from p in db.DocumentPayments
                    join d in documentos on p.DocumentId equals d.Id
                    where !p.IsDeleted
                    select new { p.Amount, d.Id, d.CashSessionId };

        var sqlVentas = ventas.ToQueryString();
        var sqlPagos = pagos.ToQueryString();

        sqlVentas.Should().ContainEquivalentOf("min(", "la venta de oficina toma la menor de las sesiones donde se arquean sus pagos");
        sqlPagos.Should().ContainEquivalentOf("min(");
    }
}
