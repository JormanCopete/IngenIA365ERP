using System.Net.Http.Json;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace IngenIA365ERP.Shared.Components.Personas;

/// <summary>
/// La lógica de Maestros › Personas: la búsqueda, los filtros, la lista y lo que abre cada acción. La pantalla
/// (<c>Pages/Maestros/Personas.razor</c>) sólo dibuja (feature 036, etapa 4: «partir sin cambiar nada»); la versión con el kit
/// dibujará sobre esta misma clase, así las dos buscan, abren y eliminan igual.
/// </summary>
public sealed class EstadoDeLaListaDePersonas(
    HttpClient http,
    INotificationService notification,
    NavigationManager nav,
    PermisosDelUsuario permisos)
{
    /// <summary>Desde cuántas letras busca sola; con menos, con Enter.</summary>
    public const int MinimoDeLetras = 3;

    private readonly Dictionary<FiltroDePersonas, string> _filtros = new();
    private CancellationTokenSource? _searchDebounce;
    private Guid _deleteId;

    /// <summary>Indicador de carga de la lista (ver docs/manual/indicador-de-carga.md).</summary>
    public EstadoDeCarga Carga { get; } = new();

    public List<PersonaDeLaLista> Items { get; private set; } = new();
    public string Search { get; private set; } = "";
    public string RoleFilter { get; set; } = "";
    public int Total { get; private set; }

    public bool MostrarDialogo { get; set; }
    public bool MostrarConfirmacion { get; set; }
    public bool MostrarCotitular { get; set; }
    public bool MostrarImportacion { get; set; }
    public Guid? CotitularId { get; private set; }
    public string? CotitularNombre { get; private set; }
    public Guid? EditId { get; private set; }

    /// <summary>Roles con ficha que este usuario puede registrar desde la pestaña Roles («Registrar como…»).</summary>
    public IReadOnlyCollection<string> RolesRegistrables { get; private set; } = [];

    public IReadOnlyList<OpcionDeRol> RoleFilters { get; } =
    [
        new("", "Todos"),
        new("associate", "Asociados"),
        new("employee", "Empleados"),
        new("salesperson", "Vendedores"),
        new("supplier", "Proveedores"),
        new("customer", "Clientes"),
        new("thirdparty", "Terceros"),
        new("advisor", "Asesores")
    ];

    /// <summary>Lo que hace la pantalla al terminar cada carga (repintarse y refrescar su tabla).</summary>
    public Func<Task>? AlCargar { get; set; }

    public Task IniciarAsync() => Task.WhenAll(CargarAsync(), CalcularRolesRegistrablesAsync());

    public async Task CalcularRolesRegistrablesAsync()
    {
        var roles = new List<string>();
        if (await permisos.TieneAsync("Payroll.Employees.Create")) roles.Add("employee");
        if (await permisos.TieneAsync("Core.Associates.Create")) roles.Add("associate");
        if (await permisos.TieneAsync("Inventory.Salespeople.Manage")) roles.Add("salesperson");
        RolesRegistrables = roles;
    }

    public string Filtro(FiltroDePersonas campo) => _filtros.TryGetValue(campo, out var v) ? v : "";

    public async Task CargarAsync()
    {
        using var carga = Carga.Iniciar();
        try
        {
            var url = $"/api/core/people?PageNumber=1&PageSize=500";
            if (!string.IsNullOrWhiteSpace(Search)) url += $"&SearchTerm={Uri.EscapeDataString(Search.Trim())}";
            foreach (var (campo, valor) in _filtros.Where(f => !string.IsNullOrWhiteSpace(f.Value)))
                url += $"&{campo}={Uri.EscapeDataString(valor.Trim())}";

            switch (RoleFilter)
            {
                case "associate": url += "&IsAssociate=true"; break;
                case "employee": url += "&IsEmployee=true"; break;
                case "thirdparty": url += "&IsThirdParty=true"; break;
                case "advisor": url += "&IsAdvisor=true"; break;
                case "salesperson": url += "&IsSalesperson=true"; break;
                case "supplier": url += "&IsSupplier=true"; break;
                case "customer": url += "&IsCustomer=true"; break;
            }

            var pagina = await http.GetFromJsonAsync<PaginaDePersonas>(url);
            Items = pagina?.Items ?? new List<PersonaDeLaLista>();
            Total = pagina?.TotalCount ?? Items.Count;
        }
        catch (Exception ex)
        {
            Items = new List<PersonaDeLaLista>();
            Total = 0;
            await notification.ErrorAsync($"No se pudieron cargar las personas: {ex.Message}");
        }
        finally
        {
            if (AlCargar is not null) await AlCargar();
        }
    }

    /// <summary>
    /// 2026-11-16 (pedido del dueño): escribir en la búsqueda o en un filtro busca sola (tras una pausa corta) desde la tercera letra o al
    /// borrarlo todo; con una o dos letras espera el Enter.
    /// </summary>
    public async Task AlEscribir(FiltroDePersonas campo, string? valor)
    {
        valor ??= "";
        if (campo == FiltroDePersonas.Global) Search = valor; else _filtros[campo] = valor;
        _searchDebounce?.Cancel();
        var largo = valor.Trim().Length;
        if (largo is > 0 and < MinimoDeLetras) return;
        _searchDebounce = new CancellationTokenSource();
        var token = _searchDebounce.Token;
        // La carga va dentro del try, como antes de partir la ventana (036): una cancelación que salga de ella tampoco llega a Blazor.
        try
        {
            await Task.Delay(350, token);
            if (!token.IsCancellationRequested) await CargarAsync();
        }
        catch (TaskCanceledException)
        {
            return; // llegó otra tecla antes de terminar la pausa: la búsqueda la hace esa
        }
    }

    /// <summary>Enter busca ya, con lo que haya escrito (también una o dos letras).</summary>
    public async Task AlTeclear(KeyboardEventArgs e)
    {
        if (e.Key is not ("Enter" or "NumpadEnter")) return;
        _searchDebounce?.Cancel();
        await CargarAsync();
    }

    // ---------- Crear / editar (el diálogo compartido hace el resto) ----------

    public void AbrirNueva()
    {
        EditId = null;
        MostrarDialogo = true;
    }

    public void AbrirEdicion(PersonaDeLaLista row)
    {
        EditId = row.PublicId;
        MostrarDialogo = true;
    }

    public Task AlGuardarAsync(Guid _) => CargarAsync();

    /// <summary>«Registrar como…»: con la persona cargada en el diálogo, que puede no ser <see cref="EditId"/> (tras «Abrir esa persona»).</summary>
    public void RegistrarRol(RolARegistrar registro)
    {
        var (rol, persona) = (registro.Rol, registro.PersonaPublicId);
        MostrarDialogo = false;
        var destino = rol switch
        {
            "employee" => $"/nomina/empleados?persona={persona}",
            "associate" => $"/asociados/registro?persona={persona}",
            "salesperson" => $"/ventas/vendedores?persona={persona}",
            _ => null,
        };
        if (destino is not null) nav.NavigateTo(destino);
    }

    public void IrACuentasBancarias(PersonaDeLaLista row) => nav.NavigateTo($"/maestros/personas/{row.PublicId}/cuentas-bancarias");

    // ---------- Cuentas como cotitular (feature 014, D20) ----------

    public void AbrirCotitular(PersonaDeLaLista row)
    {
        CotitularId = row.PublicId;
        CotitularNombre = row.FullName;
        MostrarCotitular = true;
    }

    // ---------- Eliminar ----------

    public void PedirEliminar(PersonaDeLaLista row)
    {
        _deleteId = row.PublicId;
        MostrarConfirmacion = true;
    }

    public async Task ConfirmarEliminarAsync()
    {
        try
        {
            var res = await http.DeleteAsync($"/api/core/people/{_deleteId}");
            if (res.IsSuccessStatusCode)
            {
                await notification.SuccessAsync("Persona eliminada.");
                await CargarAsync();
            }
            else
            {
                await notification.ShowErrorAsync(res, "Error al eliminar persona");
            }
        }
        catch (Exception ex)
        {
            await notification.ErrorAsync($"Error inesperado: {ex.Message}");
        }
    }
}

/// <summary>Los campos que filtran la lista: la búsqueda global y una caja por columna (van al servidor, sin distinguir mayúsculas).</summary>
public enum FiltroDePersonas { Global, IdType, TaxId, Name, Email, Mobile, City }

/// <summary>Coincide con PersonListItemDto.</summary>
public sealed class PersonaDeLaLista
{
    public Guid PublicId { get; set; }
    public string TaxId { get; set; } = "";
    public string IdType { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string? BusinessName { get; set; }
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone1 { get; set; }
    public string? Mobile { get; set; }
    public string? CityName { get; set; }
    public bool IsAssociate { get; set; }
    public bool IsEmployee { get; set; }
    public bool IsThirdParty { get; set; }
    public bool IsAdvisor { get; set; }
    public string? Status { get; set; }
}

/// <summary>Una opción del filtro por rol.</summary>
public sealed record OpcionDeRol(string Value, string Name);

/// <summary>La página que devuelve <c>GET /api/core/people</c> (PagedList).</summary>
public sealed class PaginaDePersonas
{
    public List<PersonaDeLaLista> Items { get; set; } = new();
    public int TotalCount { get; set; }
}
