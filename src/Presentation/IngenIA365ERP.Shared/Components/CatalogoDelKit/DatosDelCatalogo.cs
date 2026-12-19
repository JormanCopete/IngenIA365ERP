using IngenIA365ERP.Shared.Components.Kit;

namespace IngenIA365ERP.Shared.Components.CatalogoDelKit;

/// <summary>
/// Feature 036 (etapa 3, T323): los datos inventados del catálogo del kit. Ninguno sale de una cooperativa ni de la API: el catálogo
/// se abre sin sesión y se ve igual en cualquier equipo, que es lo que permite compararlo con sus capturas de referencia.
/// </summary>
public static class DatosDelCatalogo
{
    public static readonly IReadOnlyList<OpcionDeLista<int>> Bancos =
    [
        new(1, "Banco de ejemplo uno"),
        new(2, "Banco de ejemplo dos"),
        new(3, "Banco de ejemplo tres"),
    ];

    public static readonly IReadOnlyList<OpcionDeLista<string>> Municipios =
    [
        new("76001", "Cali"), new("11001", "Bogotá"), new("05001", "Medellín"), new("76520", "Palmira"), new("76111", "Buga"),
        new("76834", "Tuluá"), new("76147", "Cartago"), new("76364", "Jamundí"), new("76892", "Yumbo"), new("19001", "Popayán"),
    ];

    public static readonly IReadOnlyList<(string Valor, string Texto)> Medios =
        [("efectivo", "Efectivo"), ("tarjeta", "Tarjeta"), ("transferencia", "Transferencia"), ("cheque", "Cheque")];

    /// <summary>La búsqueda del selector de catálogo: local y sin espera, para que el catálogo no dependa de la red.</summary>
    public static Task<IEnumerable<OpcionDeLista<string>>> BuscarMunicipiosAsync(string texto, CancellationToken _) =>
        Task.FromResult(Municipios.Where(m => m.Texto.Contains(texto, StringComparison.CurrentCultureIgnoreCase)));

    public sealed record Cuota(int Numero, DateOnly Vence, decimal Capital, decimal Interes, bool EnMora = false)
    {
        public decimal Total => Capital + Interes;
    }

    public static readonly IReadOnlyList<Cuota> Cuotas =
    [
        new(1, new DateOnly(2026, 1, 31), 250000m, 18500m),
        new(2, new DateOnly(2026, 2, 28), 252000m, 16500m, EnMora: true),
        new(3, new DateOnly(2026, 3, 31), 254000m, 14500m),
    ];

    public sealed class Linea
    {
        public string Producto { get; init; } = "";
        public string Unidad { get; set; } = "UND";
        public decimal Cantidad { get; set; }
        public decimal Precio { get; set; }
        public decimal Subtotal => Cantidad * Precio;
    }

    public static readonly IReadOnlyList<OpcionDeLista<string>> Unidades = [new("UND", "UND"), new("CAJA", "CAJA"), new("BULTO", "BULTO")];

    public static List<Linea> LineasNuevas() =>
    [
        new() { Producto = "PRD-001 · Producto de ejemplo uno", Cantidad = 2m, Precio = 4500m },
        new() { Producto = "PRD-002 · Producto de ejemplo dos", Cantidad = 1.5m, Precio = 12800m },
    ];

    public sealed record Asociado(int Codigo, string Nombre, string Ciudad, decimal Saldo, DateTime Ingreso);

    /// <summary>25 filas: más de una página de 20, para que se vea el paginador.</summary>
    public static readonly IReadOnlyList<Asociado> Asociados = Enumerable.Range(1, 25)
        .Select(i => new Asociado(1000 + i, $"Persona de ejemplo {i:00}", Municipios[i % Municipios.Count].Texto, 125000m * i + 0.5m * (i % 3),
            new DateTime(2020, 1, 1).AddDays(37 * i)))
        .ToList();

    public sealed record Centro(int Id, int? PadreId, string Nombre, decimal Presupuesto);

    public static readonly IReadOnlyList<Centro> Centros =
    [
        new(1, null, "Administración", 1800000m),
        new(2, 1, "Gerencia", 900000m),
        new(3, 1, "Contabilidad", 900000m),
        new(4, null, "Operación", 2500000m),
        new(5, 4, "Cajas", 1500000m),
        new(6, 4, "Cartera", 1000000m),
    ];

    /// <summary>
    /// Feature 037: un informe agrupado como lo manda el servidor (cuenta › módulo), con datos de ficción: la caja principal con su saldo
    /// inicial y final y lo que movió cada módulo, y el total.
    /// </summary>
    public static readonly Services.Reportes.TablaReporteDto Informe = System.Text.Json.JsonSerializer.Deserialize<Services.Reportes.TablaReporteDto>("""
        {"titulo":"Auxiliar por usuario y módulo","subtitulo":"18/12/2026","notas":[],
         "columnas":[{"nombre":"Concepto","tipo":"Texto"},{"nombre":"Saldo inicial","tipo":"Moneda"},{"nombre":"Débitos","tipo":"Moneda"},
                     {"nombre":"Créditos","tipo":"Moneda"},{"nombre":"Neto","tipo":"Moneda"},{"nombre":"Saldo","tipo":"Moneda"},
                     {"nombre":"Id","tipo":"Texto","clave":"_id"},{"nombre":"Padre","tipo":"Texto","clave":"_padre"}],
         "filas":[
           {"valores":["11050501 · Caja principal",1250000,6530000,4050000,2480000,3730000,"/0",""],"nivel":0,"clase":"Grupo","resaltada":false},
           {"valores":["Recaudo",null,4830000,3900000,930000,null,"/0/0","/0"],"nivel":1,"clase":"Grupo","resaltada":false},
           {"valores":["Inventario",null,1620000,0,1620000,null,"/0/1","/0"],"nivel":1,"clase":"Grupo","resaltada":false},
           {"valores":["Ajustes de cartera",null,0,150000,-150000,null,"/0/2","/0"],"nivel":1,"clase":"Grupo","resaltada":false},
           {"valores":["Contabilidad",null,80000,0,80000,null,"/0/3","/0"],"nivel":1,"clase":"Grupo","resaltada":false}],
         "totales":{"valores":["Total",1250000,6530000,4050000,2480000,3730000,null,null],"resaltada":false}}
        """, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
}
