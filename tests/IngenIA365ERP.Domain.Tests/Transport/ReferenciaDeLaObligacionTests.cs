using System.Text.RegularExpressions;
using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Transport;

namespace IngenIA365ERP.Domain.Tests.Transport;

/// <summary>Feature 039, B1 (2026-12-21): la referencia de la obligación de la facturación mensual, con las partes y el orden de la cooperativa. (nuevo)</summary>
public sealed class ReferenciaDeLaObligacionTests
{
    private static readonly PeriodoDeServicio Diciembre = new(2026, 12);

    [Theory]
    [InlineData("Placa,Lateral,Periodo", "ABC123", "045", "ABC123 · 045 · DIC-2026")]
    [InlineData("Periodo,Placa", "ABC123", "045", "DIC-2026 · ABC123")]
    [InlineData("Placa,Lateral,Periodo", "ABC123", "  ", "ABC123 · DIC-2026")]
    [InlineData("Lateral", "ABC123", null, null)]
    [InlineData("", "ABC123", "045", null)]
    public void Se_compone_con_las_partes_elegidas_en_su_orden_y_sin_separadores_sueltos(string partes, string placa, string? lateral, string? esperada) =>
        Assert.Equal(esperada, ReferenciaDeLaObligacion.Componer(partes, placa, lateral, Diciembre));

    [Fact]
    public void La_factura_se_pone_al_confirmar_y_sin_numero_se_omite()
    {
        var pendiente = ReferenciaDeLaObligacion.Componer("Placa,Factura,Periodo", "ABC123", "045", Diciembre);

        Assert.Equal("ABC123 · FE-1234 · DIC-2026", ReferenciaParaMostrar.ConNumero(pendiente, "FE-1234"));
        Assert.Equal("ABC123 · DIC-2026", ReferenciaParaMostrar.ConNumero(pendiente, null));
        Assert.Equal("ABC123 · 045", ReferenciaParaMostrar.ConNumero("ABC123 · 045", "FE-1234"));
        Assert.Null(ReferenciaParaMostrar.ConNumero(null, "FE-1234"));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("Placa", true)]
    [InlineData("Factura,Periodo,Lateral,Placa", true)]
    [InlineData("Placa,Placa", false)]
    [InlineData("Placa,Lateral,Placa", false)]
    [InlineData("Placa, Lateral", false)]
    [InlineData("Placa,", false)]
    [InlineData("Color", false)]
    public void El_parametro_admite_partes_conocidas_sin_repetir(string valor, bool admitido)
    {
        var definicion = ParametrosDeTransporte.Definiciones.Single(d => d.Clave == ParametrosDeTransporte.ReferenciaDeLaObligacion);
        Assert.Equal(admitido, Regex.IsMatch(valor, definicion.Patron!));
        Assert.True(definicion.OpcionesConOrden);
        Assert.Equal(ReferenciaDeLaObligacion.PorDefecto, definicion.DefectoSeguro);
        Assert.Equal(definicion.OpcionesMultiples!.Order(), definicion.MuestrasDeOpciones!.Keys.Order());
    }

    [Fact]
    public void Nunca_pasa_del_largo_de_la_columna() =>
        Assert.True(ReferenciaParaMostrar.Componer(Enumerable.Repeat("ABCDEFGHIJ", 20))!.Length <= ReferenciaParaMostrar.LargoMaximo);
}
