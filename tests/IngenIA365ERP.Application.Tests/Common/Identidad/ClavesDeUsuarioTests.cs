using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Identidad;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Security;
using IngenIA365ERP.Domain.Enums.Integration;

namespace IngenIA365ERP.Application.Tests.Common.Identidad;

/// <summary>
/// Decisión del dueño del 2026-12-20: las columnas de «quién» guardan la clave del usuario (su correo; sin correo, su usuario del documento) y los
/// filtros eligen por nombre y apellido y buscan por todas las formas en que quedó guardado. Antes unos cuarenta sitios guardaban el nombre, y el
/// auxiliar por usuario partía a una persona en dos («Karen V.» y «KAREN VALENCIA»).
/// </summary>
public class ClavesDeUsuarioTests
{
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();

    public ClavesDeUsuarioTests()
    {
        var karen = new Person { FirstName = "KAREN", LastName = "VALENCIA", TaxId = "1000000001", Status = "A", CreatedBy = "test" };
        var leidy = new Person { FirstName = "LEIDY", LastName = "AGUDELO", TaxId = "1000000002", Status = "A", CreatedBy = "test" };
        var otraLeidy = new Person { FirstName = "LEIDY", LastName = "AGUDELO", TaxId = "1000000003", Status = "A", CreatedBy = "test" };
        var sinCorreo = new Person { FirstName = "JUAN", LastName = "SINCORREO", TaxId = "1000000004", Status = "A", CreatedBy = "test" };
        _db.People.AddRange(karen, leidy, otraLeidy, sinCorreo);
        _db.SaveChanges();
        _db.Users.AddRange(
            new User { Id = 1, Username = "karen", Email = "karen@coop.co", PersonId = karen.Id, IsActive = true, PasswordHash = "x" },
            new User { Id = 2, Username = "leidy1", Email = "leidy1@coop.co", PersonId = leidy.Id, IsActive = true, PasswordHash = "x" },
            new User { Id = 3, Username = "leidy2", Email = "leidy2@coop.co", PersonId = otraLeidy.Id, IsActive = false, PasswordHash = "x" },
            new User { Id = 4, Username = "CC1000000004", PersonId = sinCorreo.Id, IsActive = true, PasswordHash = "x" });
        _db.SaveChanges();
    }

    [Fact]
    public void La_clave_es_el_correo_y_sin_correo_el_usuario()
    {
        Assert.Equal("ana@coop.co", ClavesDeUsuario.Clave(" ana@coop.co ", "ana"));
        Assert.Equal("CC123", ClavesDeUsuario.Clave(null, "CC123"));
        Assert.Equal("ana@coop.co", new Actor(ActorKind.Person, 1, null, null, "Ana Pérez", "ana@coop.co", default, "web", null, null) { Usuario = "CC1" }.Clave);
        Assert.Equal("CC1", new Actor(ActorKind.Person, 1, null, null, "Ana Pérez", null, default, "web", null, null) { Usuario = "CC1" }.Clave);
    }

    [Fact]
    public async Task El_nombre_de_antes_y_el_correo_son_la_misma_persona()
    {
        var r = await new ClavesDeUsuario(_db).ResolverAsync(["karen@coop.co", "KAREN VALENCIA", "Karen@Coop.co"], default);
        Assert.All(r.Values, u => Assert.Equal("karen@coop.co", u.Clave));
        Assert.All(r.Values, u => Assert.Equal("KAREN VALENCIA", u.Texto));
    }

    [Fact]
    public async Task El_filtro_busca_por_todas_las_formas_guardadas()
    {
        var formas = await new ClavesDeUsuario(_db).FormasGuardadasAsync(["karen@coop.co"], default);
        Assert.Contains("karen@coop.co", formas);
        Assert.Contains("karen valencia", formas);
        Assert.Contains("karen", formas);
    }

    [Fact]
    public async Task Un_nombre_de_dos_usuarios_no_se_adivina()
    {
        var c = new ClavesDeUsuario(_db);
        var r = await c.ResolverAsync(["LEIDY AGUDELO"], default);
        Assert.Equal("LEIDY AGUDELO", r["LEIDY AGUDELO"].Clave);
        Assert.Null(await c.FormasSiEsUsuarioAsync("LEIDY AGUDELO", default));
    }

    [Fact]
    public async Task La_lista_del_filtro_lee_nombres_y_separa_los_repetidos()
    {
        var lista = await new ClavesDeUsuario(_db).UsuariosAsync(incluirInactivos: true, default);
        Assert.Contains(lista, u => u.Clave == "karen@coop.co" && u.Texto == "KAREN VALENCIA");
        Assert.Contains(lista, u => u.Clave == "CC1000000004" && u.Texto == "JUAN SINCORREO");
        Assert.Contains(lista, u => u.Clave == "leidy1@coop.co" && u.Texto == "LEIDY AGUDELO (leidy1@coop.co)");
        Assert.Contains(lista, u => u.Clave == "leidy2@coop.co" && u.Texto == "LEIDY AGUDELO (leidy2@coop.co) (inactivo)");

        var activos = await new ClavesDeUsuario(_db).UsuariosAsync(incluirInactivos: false, default);
        Assert.DoesNotContain(activos, u => u.Clave == "leidy2@coop.co");
    }
}
