using IngenIA365ERP.Application.Identity.Profile.Preferencias;
using IngenIA365ERP.Domain.Entities.Admin;

namespace IngenIA365ERP.Application.Tests.Accounting.Reports;

/// <summary>
/// Feature 037: las vistas guardadas del auxiliar por usuario y módulo son una preferencia que escribe el propio usuario: lista cerrada de
/// claves, sin fechas, sin marcado y hasta diez.
/// </summary>
public class VistasDelAuxiliarTests
{
    private static bool Valida(string valor) => new SaveMyPreferencesCommandValidator().Validate(
        new SaveMyPreferencesCommand(new Dictionary<string, string?> { [UserSettingKeys.VistasAuxiliarPorUsuario] = valor })).IsValid;

    [Theory]
    [InlineData("[]", true)]
    [InlineData("[{\"nombre\":\"Fuera de caja\",\"consulta\":\"modules=REC,INV&modulesMode=exclude&groupBy=account,user\"}]", true)]
    [InlineData("[{\"nombre\":\"Con fecha\",\"consulta\":\"from=2026-12-01&groupBy=user\"}]", false)]
    [InlineData("[{\"nombre\":\"<script>\",\"consulta\":\"groupBy=user\"}]", false)]
    [InlineData("[{\"nombre\":\"A\",\"consulta\":\"groupBy=user\"},{\"nombre\":\"a\",\"consulta\":\"detail=line\"}]", false)]
    [InlineData("no es json", false)]
    public void Solo_se_guardan_vistas_con_las_claves_del_auxiliar(string valor, bool valida) => Assert.Equal(valida, Valida(valor));

    [Fact]
    public void No_se_guardan_mas_de_diez()
    {
        var once = "[" + string.Join(",", Enumerable.Range(1, 11).Select(i => $"{{\"nombre\":\"V{i}\",\"consulta\":\"groupBy=user\"}}")) + "]";
        Assert.False(Valida(once));
    }
}
