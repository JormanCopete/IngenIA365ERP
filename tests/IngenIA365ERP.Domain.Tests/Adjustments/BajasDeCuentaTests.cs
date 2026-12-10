using System.Text.RegularExpressions;
using IngenIA365ERP.Domain.Adjustments;

namespace IngenIA365ERP.Domain.Tests.Adjustments;

/// <summary>
/// 2026-12-10 (feature 035, pedido del dueño): el texto del parámetro <c>Ajustes.BajarCuentas</c>. Vacío de fábrica: una nota no baja ninguna cuenta; un nombre
/// desconocido tampoco deja bajar nada (lo seguro).
/// </summary>
public class BajasDeCuentaTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Aportes,Desconocido")]
    public void Vacio_o_con_un_nombre_desconocido_no_baja_nada(string? texto) =>
        Assert.Equal(BajaDeCuenta.Ninguna, BajasDeCuenta.Leer(texto));

    [Fact]
    public void Lee_los_dos_nombres_sin_importar_mayusculas_ni_espacios()
    {
        Assert.Equal(BajaDeCuenta.Todas, BajasDeCuenta.Leer("aportes, AHORROS"));
        Assert.Equal(BajaDeCuenta.Aportes, BajasDeCuenta.Leer("Aportes"));
        Assert.False(BajasDeCuenta.Leer("Ahorros").HasFlag(BajaDeCuenta.Aportes));
    }

    [Fact]
    public void Escribir_y_leer_dan_lo_mismo()
    {
        Assert.Equal(BajaDeCuenta.Todas, BajasDeCuenta.Leer(BajasDeCuenta.Escribir(BajaDeCuenta.Todas)));
        Assert.Equal("Aportes,Ahorros", BajasDeCuenta.Escribir(BajaDeCuenta.Todas));
        Assert.Equal(string.Empty, BajasDeCuenta.Escribir(BajaDeCuenta.Ninguna));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("Aportes", true)]
    [InlineData("Aportes,Ahorros", true)]
    [InlineData("Aportes, Ahorros", false)]
    [InlineData("Ahorros,", false)]
    [InlineData("Todas", false)]
    public void El_patron_admite_solo_nombres_separados_por_coma(string texto, bool admite) =>
        Assert.Equal(admite, Regex.IsMatch(texto, BajasDeCuenta.Patron));

    [Fact]
    public void Cada_nombre_tiene_su_propio_texto_para_la_persona()
    {
        var textos = BajasDeCuenta.Nombres.Select(n => BajasDeCuenta.Texto(Enum.Parse<BajaDeCuenta>(n))).ToList();
        Assert.All(textos, t => Assert.False(string.IsNullOrWhiteSpace(t)));
        Assert.Equal(textos.Count, textos.Distinct().Count());
        Assert.Equal(Enum.GetValues<BajaDeCuenta>().Count(v => v is not (BajaDeCuenta.Ninguna or BajaDeCuenta.Todas)), BajasDeCuenta.Nombres.Count);
    }
}
