using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using IngenIA365ERP.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 2026-11-30 (pedido del dueño: COOFLOPAL cobra el fondo de solidaridad por cada vehículo del parque): los cargos masivos de Cartera toman los
/// vehículos sólo por el puerto <c>Application.Common.Integration.Transport.IUnidadesDeCobroPorReferencia</c>, que implementa Transporte. Ningún
/// archivo de Cartera nombra los espacios de Transporte, sus tablas <c>TRN_</c> ni sus conjuntos (<c>Vehicles</c>, <c>TransportServices</c>…), y el
/// índice único de las líneas de cargo masivo lleva la referencia de la unidad (un cargo por vehículo y período, no por dueño).
/// </summary>
public class LaCarteraNoConoceTransporte
{
    private static readonly string[] CarpetasDeCartera =
    [
        "Core/IngenIA365ERP.Application/Lending",
        "Core/IngenIA365ERP.Domain/Lending",
        "Core/IngenIA365ERP.Domain/Entities/Lending",
    ];

    private static readonly (Regex Patron, string Que)[] HaciaTransporte =
    [
        (new Regex(@"IngenIA365ERP\.(Application|Domain|Domain\.Entities|Domain\.Enums)\.Transport\b", RegexOptions.Compiled), "depende de Transporte"),
        (new Regex("\"TRN_", RegexOptions.Compiled), "nombra una tabla TRN_"),
        (new Regex(@"\.(Vehicles|TransportServices|VehicleSubscriptions|ServiceCharges|VehicleOwners)\b", RegexOptions.Compiled), "lee un conjunto de Transporte"),
    ];

    [Fact]
    public void Cartera_no_nombra_a_Transporte_salvo_por_el_puerto_de_unidades_de_cobro()
    {
        var infracciones = ReglaSobreFuente.Infracciones(ReglaSobreFuente.ArchivosEn(CarpetasDeCartera), HaciaTransporte);
        Assert.True(infracciones.Count == 0,
            "Cartera toca Transporte fuera de IUnidadesDeCobroPorReferencia:\n" + string.Join('\n', infracciones));
    }

    [Fact]
    public void El_puerto_lo_implementa_Transporte()
    {
        var implementaciones = typeof(IngenIA365ERP.Application.Common.Integration.Transport.IUnidadesDeCobroPorReferencia).Assembly.GetTypes()
            .Where(t => !t.IsInterface && !t.IsAbstract
                        && typeof(IngenIA365ERP.Application.Common.Integration.Transport.IUnidadesDeCobroPorReferencia).IsAssignableFrom(t))
            .ToList();
        Assert.Single(implementaciones);
        Assert.StartsWith("IngenIA365ERP.Application.Transport", implementaciones[0].Namespace, StringComparison.Ordinal);
    }

    [Fact]
    public void La_unicidad_del_cargo_masivo_va_por_linea_persona_periodo_y_referencia()
    {
        var opciones = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=.;Database=x;Trusted_Connection=True")
            .ConfigureWarnings(w => w.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning))
            .Options;
        using var db = new ApplicationDbContext(opciones);
        var entidad = db.Model.FindEntityType(typeof(IngenIA365ERP.Domain.Entities.Lending.BulkCharges.BulkChargeLine))!;
        var unico = entidad.GetIndexes().Single(i => i.IsUnique && i.Properties.Any(p => p.Name == "Period"));
        Assert.Equal("UK_LND_BulkChargeLines_Line_Person_Period_Reference", unico.GetDatabaseName());
        Assert.Equal(["CreditLineId", "PersonId", "Period", "Reference"], unico.Properties.Select(p => p.Name));
        Assert.False(entidad.FindProperty("Reference")!.IsNullable);
    }
}
