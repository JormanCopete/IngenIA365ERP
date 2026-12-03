using FluentAssertions;
using IngenIA365ERP.Shared.Services.Security;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Security;

/// <summary>2026-11-19: el mapa del menú que usan la pantalla de Roles y el cierre de un clic de los módulos.</summary>
public class MapaDelMenuTests
{
    [Theory]
    [InlineData("Accounting.Vouchers.View", MapaDelMenu.Peso.Lectura)]
    [InlineData("Accounting.Vouchers.Create", MapaDelMenu.Peso.Operacion)]
    [InlineData("Accounting.Periods.Reopen", MapaDelMenu.Peso.Sensible)]
    [InlineData("Receipts.Voiding.Approve", MapaDelMenu.Peso.Sensible)]
    [InlineData("Security.Users.AssignRole", MapaDelMenu.Peso.Sensible)]
    [InlineData("Inventory.Warehouses.AcceptActivationDifference", MapaDelMenu.Peso.Sensible)]
    public void El_peso_sale_de_la_accion_y_del_modulo(string codigo, MapaDelMenu.Peso esperado) =>
        MapaDelMenu.PesoDe(codigo).Should().Be(esperado);

    [Fact]
    public void Roles_dice_en_que_opcion_del_menu_se_usa()
    {
        var usos = MapaDelMenu.DondeSeUsa("Security.Roles.View");

        usos.Should().Contain(u => u.Opcion.Ruta == "/security/roles" && u.Uso == MapaDelMenu.Uso.Abre);
        usos.First(u => u.Opcion.Ruta == "/security/roles").Opcion.Camino.Should().Be("Administracion › Roles y Permisos");
    }

    [Fact]
    public void Un_permiso_que_no_pide_ninguna_pantalla_no_tiene_opcion() =>
        MapaDelMenu.DondeSeUsa("No.Existe.Nunca").Should().BeEmpty();

    [Theory]
    [InlineData("Administracion", "/security/roles", true)]
    [InlineData("Administracion", "/security/roles/5b4c0a6e-1d1f-4c55-9d7e-0d5f7d1b8a10", true)]
    [InlineData("Administracion", "/security/roles?x=1", true)]
    [InlineData("Contabilidad", "/security/roles", false)]
    [InlineData("Contabilidad", "/contabilidad/comprobantes", true)]
    [InlineData("Sistema", "/contabilidad/comprobantes", false)]
    [InlineData("Sistema", "/", true)]
    public void Sabe_si_el_modulo_contiene_la_pantalla(string modulo, string ruta, bool esperado) =>
        MapaDelMenu.ElModuloContiene(modulo, ruta).Should().Be(esperado);

    /// <summary>2026-12-02: el submenú plegable sabe si contiene la pantalla actual, para abrirse solo y cerrarse con un clic.</summary>
    [Theory]
    [InlineData("Contabilidad", "Consultas e informes", "/contabilidad/libro-auxiliar", true)]
    [InlineData("Contabilidad", "Consultas e informes", "/contabilidad/libro-auxiliar?cuenta=1105", true)]
    [InlineData("Contabilidad", "Inventario", "/contabilidad/libro-auxiliar", false)]
    [InlineData("Contabilidad", "Consultas e informes", "/contabilidad/comprobantes", false)]
    [InlineData("Ventas", "Consultas e informes", "/contabilidad/libro-auxiliar", false)]
    public void Sabe_si_el_submenu_contiene_la_pantalla(string modulo, string subgrupo, string ruta, bool esperado) =>
        MapaDelMenu.ElSubgrupoContiene(modulo, subgrupo, ruta).Should().Be(esperado);

    [Fact]
    public void Sin_el_permiso_de_entrada_la_opcion_no_se_ve()
    {
        var roles = MapaDelMenu.Buscar("/security/roles")!;

        MapaDelMenu.PuedeVer(roles, new HashSet<string>()).Should().BeFalse();
        MapaDelMenu.PuedeVer(roles, new HashSet<string> { "Security.Roles.View" }).Should().BeTrue();
    }

    [Fact]
    public void Una_opcion_que_no_pide_nada_se_ve_siempre() =>
        MapaDelMenu.PuedeVer(MapaDelMenu.Buscar("/favoritos")!, new HashSet<string>()).Should().BeTrue();

    [Fact]
    public void Un_modulo_sin_nada_visible_se_oculta()
    {
        MapaDelMenu.ElModuloTieneAlgoVisible("Contabilidad", new HashSet<string>()).Should().BeFalse();
        MapaDelMenu.ElModuloTieneAlgoVisible("Contabilidad", new HashSet<string> { "Accounting.Vouchers.View" }).Should().BeTrue();
        MapaDelMenu.ElModuloTieneAlgoVisible("Mi Cuenta", new HashSet<string>()).Should().BeTrue();
        MapaDelMenu.ElModuloTieneAlgoVisible("Modulo que no existe", new HashSet<string>()).Should().BeTrue();
    }

    [Fact]
    public void Todo_modulo_de_permisos_tiene_nombre_en_espanol()
    {
        foreach (var codigo in new[] { "Accounting", "Inventory", "Lending", "Payroll", "Receipts", "Treasury", "Security", "Core" })
        {
            MapaDelMenu.NombreDelModulo(codigo).Should().NotBe(codigo);
        }
    }
}
