using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Assistant.Lecturas;
using IngenIA365ERP.Domain.Assistant;

namespace IngenIA365ERP.Application.Tests.Assistant;

/// <summary>Feature 041 (FR-034): lo que sale de un informe hacia el modelo no dice de qué empresa es ni quién lo generó.</summary>
public class ResumidorDeTablasTests
{
    [Fact]
    public void Las_notas_que_nombran_a_la_empresa_o_a_una_persona_no_salen()
    {
        var tabla = JsonSerializer.Deserialize<JsonElement>("""
            { "titulo": "Balance de prueba", "columnas": [ { "nombre": "Código", "tipo": "Texto" } ], "filas": [],
              "notas": [ "Empresa: Entidad de ejemplo · NIT 900000001", "Período: 01/12/2026 – 31/12/2026", "Filtros: tercero Persona de ejemplo",
                         "Generado por alguien@ejemplo.test el 22/12/2026", "Los totales deben cuadrar." ] }
            """);
        var lectura = CatalogoDeLecturasDelAsistente.Todas.First(l => l.Ruta.EndsWith("/trial-balance", StringComparison.Ordinal));
        var texto = ResumidorDeTablas.Resumir(lectura, new Dictionary<string, string>(), tabla, EnmascaradorDeIdentidades.Desde(null));
        texto.Should().Contain("Período: 01/12/2026").And.Contain("Los totales deben cuadrar.");
        texto.Should().NotContain("ejemplo").And.NotContain("900000001");
    }
}
