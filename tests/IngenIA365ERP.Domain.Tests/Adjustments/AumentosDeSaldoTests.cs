using System.Text.RegularExpressions;
using IngenIA365ERP.Domain.Adjustments;

namespace IngenIA365ERP.Domain.Tests.Adjustments;

/// <summary>
/// Feature 035 (T040, D2): el texto del parámetro <c>Ajustes.AumentarSaldos</c>. Vacío de fábrica: una nota no sube ningún saldo; un nombre desconocido
/// tampoco deja subir nada (lo seguro).
/// </summary>
public class AumentosDeSaldoTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Capital,Desconocido")]
    public void Vacio_o_con_un_nombre_desconocido_no_sube_nada(string? texto) =>
        Assert.Equal(AumentoDeSaldo.Ninguno, AumentosDeSaldo.Leer(texto));

    [Fact]
    public void Lee_varios_nombres_sin_importar_mayusculas_ni_espacios() =>
        Assert.Equal(AumentoDeSaldo.Capital | AumentoDeSaldo.Aportes | AumentoDeSaldo.SaldoAFavor, AumentosDeSaldo.Leer("capital, Aportes ,SALDOAFAVOR"));

    [Fact]
    public void Escribir_y_leer_dan_lo_mismo()
    {
        Assert.Equal(AumentoDeSaldo.Todos, AumentosDeSaldo.Leer(AumentosDeSaldo.Escribir(AumentoDeSaldo.Todos)));
        Assert.Equal("Interes,Ahorros", AumentosDeSaldo.Escribir(AumentoDeSaldo.Ahorros | AumentoDeSaldo.Interes));
        Assert.Equal(string.Empty, AumentosDeSaldo.Escribir(AumentoDeSaldo.Ninguno));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("Capital", true)]
    [InlineData("Capital,Mora,Anticipos", true)]
    [InlineData("Capital, Mora", false)]
    [InlineData("Capital,", false)]
    [InlineData("Todos", false)]
    public void El_patron_admite_solo_nombres_separados_por_coma(string texto, bool admite) =>
        Assert.Equal(admite, Regex.IsMatch(texto, AumentosDeSaldo.Patron));

    [Fact]
    public void Cada_nombre_tiene_su_propio_texto_para_la_persona()
    {
        var textos = AumentosDeSaldo.Nombres.Select(n => AumentosDeSaldo.Texto(Enum.Parse<AumentoDeSaldo>(n))).ToList();
        Assert.All(textos, t => Assert.False(string.IsNullOrWhiteSpace(t)));
        Assert.Equal(textos.Count, textos.Distinct().Count());
        Assert.Equal(Enum.GetValues<AumentoDeSaldo>().Count(v => v is not (AumentoDeSaldo.Ninguno or AumentoDeSaldo.Todos)), AumentosDeSaldo.Nombres.Count);
    }
}
