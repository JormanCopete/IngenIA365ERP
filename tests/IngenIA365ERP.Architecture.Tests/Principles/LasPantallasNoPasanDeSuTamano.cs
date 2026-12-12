using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 036 (etapa 2, T222): un <c>.razor</c> no pasa de 400 líneas. Al medir, 109 pasaban y las mayores eran las más usadas:
/// la Caja (1.780), el punto de venta (1.563), la nota de ajuste (1.492). Un archivo así no se puede leer entero antes de
/// cambiarlo, y cada cambio arriesga lo que no se leyó. Lo que no cabe se parte en componentes de la pantalla (su carpeta en
/// <c>Shared/Components/&lt;Módulo&gt;/</c>) o baja a un servicio; no se parte en archivos <c>partial</c> para esconder las líneas.
///
/// <para>
/// Las que hoy pasan quedan en <c>Pendientes/LasPantallasNoPasanDeSuTamano.txt</c> con su tamaño de hoy como techo: no pueden
/// crecer ni una línea, y cuando bajan el techo baja con ellas (ver <see cref="EstandarDeInterfaz.Comprobar"/>). El límite es el
/// de <c>tools/scripts/estandar-de-interfaz.json</c> y la carpeta del kit queda fuera.
/// </para>
/// </summary>
public class LasPantallasNoPasanDeSuTamano
{
    private const string Regla = nameof(LasPantallasNoPasanDeSuTamano);

    [Fact]
    public void Ninguna_pantalla_nueva_pasa_del_limite_y_las_que_pasaban_no_crecen()
    {
        var limite = EstandarDeInterfaz.LaTabla.LimiteDeLineas;
        var largas = EstandarDeInterfaz.Pantallas
            .Where(p => p.TotalDeLineas > limite)
            .ToDictionary(p => p.Ruta, p => p.TotalDeLineas, StringComparer.Ordinal);

        var problemas = EstandarDeInterfaz.Comprobar(
            Regla,
            $"archivos .razor de más de {limite} líneas, con su tamaño como techo.",
            $"líneas (el límite es {limite})",
            largas);

        Assert.True(problemas.Count == 0, EstandarDeInterfaz.Mensaje(Regla, problemas));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("una", 1)]
    [InlineData("una\n", 1)]
    [InlineData("una\r\ndos\r\n", 2)]
    [InlineData("una\n\ntres", 3)]
    [InlineData("@* comentario\n de dos líneas *@\n<p>tres</p>\n", 3)]
    public void Las_lineas_se_cuentan_como_las_cuenta_un_editor(string fuente, int esperadas)
    {
        Assert.Equal(esperadas, EstandarDeInterfaz.Lineas(fuente).Count);
    }
}
