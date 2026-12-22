using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.API.IntegrationTests.Lending;
using IngenIA365ERP.API.IntegrationTests.Lending.Deposits;
using IngenIA365ERP.API.IntegrationTests.Receipts;
using IngenIA365ERP.API.IntegrationTests.Ventas;
using IngenIA365ERP.Navegador.Tests.Infraestructura;

namespace IngenIA365ERP.Navegador.Tests.Siembra;

/// <summary>
/// Las cooperativas de los recorridos del piloto. Se siembran por la API con los mismos ayudantes de las pruebas de integración,
/// una vez por corrida y sólo si algún recorrido las pide. Ninguna trae datos de una cooperativa real: nombres, documentos y claves
/// son de la corrida. Los documentos salen de contadores del proceso: los recorridos los leen de aquí y los enmascaran en las capturas.
/// </summary>
internal static class UnaVez
{
    private static readonly Dictionary<(ProductoCompleto, string), Task<object>> Hechas = [];
    private static readonly object Cerrojo = new();

    public static async Task<T> PorProductoAsync<T>(ProductoCompleto producto, string clave, Func<Task<T>> preparar) where T : class
    {
        Task<object> tarea;
        lock (Cerrojo)
        {
            if (!Hechas.TryGetValue((producto, clave), out tarea!)) Hechas[(producto, clave)] = tarea = Envolver();
        }
        return (T)await tarea;

        async Task<object> Envolver() => await preparar();
    }
}

/// <summary>
/// Comercial: inventario con bodegas y productos con código de barras, lista de precios, punto de venta con dos cajas y medios de pago.
/// La usan Personas, Productos, Compra directa y factura de proveedor, Nueva factura y Punto de venta.
/// </summary>
public sealed class PilotoComercial
{
    public const string Nombre = "piloto";
    public const string NombreDelProveedor = "PROVEEDORPILOTO";
    public const string NombreDelCliente = "CLIENTEPILOTO";

    public required EscenarioDeVentas Ventas { get; init; }
    public required Usuario Administrador { get; init; }
    public required Guid Proveedor { get; init; }
    public required string DocumentoDelProveedor { get; init; }
    public required Guid Cliente { get; init; }
    public required string DocumentoDelCliente { get; init; }

    public string Token => Ventas.Admin;

    public static Task<PilotoComercial> PrepararAsync(ProductoCompleto producto) => PrepararAsync(producto, Nombre);

    /// <summary>La de los valores que no se entienden: vende, y una venta queda en «Pendientes de entrega» en las capturas del punto de venta.</summary>
    public static Task<PilotoComercial> DelValorAsync(ProductoCompleto producto) => PrepararAsync(producto, "pilotovalor");

    /// <summary>La de las ventanas de Compras: registra más facturas, y la numeración sale en las capturas del recorrido de Compras.</summary>
    public static Task<PilotoComercial> DeLasComprasAsync(ProductoCompleto producto) => PrepararAsync(producto, "pilotocompra");

    /// <summary>Las de Compras con el kit (T431): una para la compra y la factura, cuya numeración sale en las capturas, y otra para las demás ventanas.</summary>
    public static Task<PilotoComercial> DeLaCompraConElKitAsync(ProductoCompleto producto) => PrepararAsync(producto, "pilotocomprakit");

    /// <inheritdoc cref="DeLaCompraConElKitAsync"/>
    public static Task<PilotoComercial> DeLasVentanasDeComprasConElKitAsync(ProductoCompleto producto) => PrepararAsync(producto, "pilotocompravk");

    /// <summary>La del punto de venta con el kit (T451): la numeración de sus ventas sale en las capturas.</summary>
    public static Task<PilotoComercial> DelPuntoDeVentaConElKitAsync(ProductoCompleto producto) => PrepararAsync(producto, "pilotoposkit");

    /// <summary>El asociado que compra a crédito en la cooperativa de los cobros.</summary>
    public const string NombreDelAsociado = "ASOCIADOPILOTO";
    public const string DocumentoDelAsociado = "900100203";

    /// <summary>
    /// La de los caminos del cobro (ola 4), una por ventana: vende con varios medios, a crédito y con rechazos, y su consecutivo no sale en las
    /// capturas de los demás recorridos. Trae un asociado, el único a quien se le vende a crédito.
    /// </summary>
    public static Task<PilotoComercial> DeLosCobrosAsync(ProductoCompleto producto, string ventana) => UnaVez.PorProductoAsync(producto, $"cobros:{ventana}", async () =>
    {
        var coop = await PrepararAsync(producto, $"pilotocobro{ventana}");
        using var http = producto.Api.CreateClient();
        await ContabilidadDeVentasE2E.AsociadoAsync(http, coop.Token, NombreDelAsociado, DocumentoDelAsociado);
        // El administrador descuenta hasta el 15 % sin pedir aprobación: los descuentos del cobro se prueban sin esperar a otro usuario.
        var roles = await InventarioE2E.GetAsync(http, coop.Token, "/api/admin/roles?includeBuiltIn=true&pageSize=50");
        foreach (var rol in roles.GetProperty("items").EnumerateArray().Where(r => r.GetProperty("code").GetString() is not ("CAJERO" or "SUPERVISOR")))
        {
            await InventarioE2E.ExitoAsync(http, coop.Token, HttpMethod.Post, "/api/inventory/discount-caps", new
            {
                rolePublicId = rol.GetProperty("publicId").GetGuid(), maxLinePercent = 0.15m, maxDocumentPercent = 0.15m,
                validFrom = InventarioE2E.HoyEnColombia.ToString("yyyy-MM-dd"), reason = "Tope del ensayo",
            });
        }
        return coop;
    });

    private static Task<PilotoComercial> PrepararAsync(ProductoCompleto producto, string nombre) => UnaVez.PorProductoAsync(producto, $"comercial:{nombre}", async () =>
    {
        var ventas = await EscenarioDeVentas.PrepararAsync(producto.Api, nombre);
        using var http = producto.Api.CreateClient();
        // El proveedor es responsable de IVA (sin eso la compra con IVA no confirma) y lleva la marca «Proveedor». El cliente lleva la
        // suya y no la de proveedor: F4 de las compras lo encuentra igual. Documentos fijos: salen en las capturas.
        var proveedor = await TerceroAsync(http, ventas.Admin, NombreDelProveedor, "900100201", new { isSupplier = true, isVatResponsible = true });
        var cliente = await TerceroAsync(http, ventas.Admin, NombreDelCliente, "900100202", new { isCustomer = true });
        // La caja CJ1 del punto de venta, abierta por el administrador: el punto de venta pide una sesión abierta y la factura de
        // oficina manda a ella los pagos en efectivo.
        await EscenarioDeVentas.AbrirAsync(http, ventas.Admin, ventas.Caja1, 200_000m);
        return new PilotoComercial
        {
            Ventas = ventas,
            Proveedor = proveedor,
            DocumentoDelProveedor = await ContabilidadE2E.DocumentoDeAsync(http, ventas.Admin, proveedor),
            Cliente = cliente,
            DocumentoDelCliente = await ContabilidadE2E.DocumentoDeAsync(http, ventas.Admin, cliente),
            Administrador = await Ingreso.ConSegundoFactorAsync(http, ventas.Admin, $"admin.{nombre}@coop.inventario.test", $"Inv-{nombre}-2026!"),
        };
    });

    internal static async Task<Guid> TerceroAsync(HttpClient http, string token, string nombre, string documento, object marcas)
    {
        var cuerpo = new Dictionary<string, object?>
        {
            ["idType"] = "C", ["taxId"] = documento, ["firstName"] = nombre, ["lastName"] = "Tercero",
            ["email"] = $"{nombre.ToLowerInvariant()}.{documento}@coop.navegador.test",
        };
        foreach (var marca in marcas.GetType().GetProperties()) cuerpo[marca.Name] = marca.GetValue(marcas);
        var resp = await ContabilidadE2E.EnviarAsync(http, token, HttpMethod.Post, "/api/core/people", cuerpo);
        resp.StatusCode.Should().Be(System.Net.HttpStatusCode.Created, $"persona {nombre}: «{await resp.Content.ReadAsStringAsync()}»");
        return (await ContabilidadE2E.LeerAsync(resp)).GetGuid();
    }
}

/// <summary>
/// Cartera con Recaudo y Tesorería activados: un asociado con dos créditos desembolsados, la caja de Recaudo con su sesión abierta y
/// el administrador como cajero. Hay tres iguales, una por recorrido que mueve la caja, para que ninguno dependa del orden:
/// «caja» (Caja de Recaudo, Estado de cuenta y Solicitud de crédito), «sesiones» (Sesiones de caja y cierre) y «valor» (valor sin entender).
/// </summary>
public sealed class PilotoDeCartera
{
    public required CajaE2E.Caja Caja { get; init; }
    public required Usuario Administrador { get; init; }

    /// <summary>El asociado de la caja, con sus dos créditos.</summary>
    public required string DocumentoDelAsociado { get; init; }

    /// <summary>Otro asociado con un solo crédito que ningún recorrido paga: el del estado de cuenta.</summary>
    public Guid? PersonaDeConsulta { get; init; }
    public string? DocumentoDeConsulta { get; init; }

    /// <summary>Un asociado sin créditos, con sus autorizaciones: el de la solicitud nueva.</summary>
    public Guid? PersonaParaSolicitar { get; init; }
    public string? DocumentoParaSolicitar { get; init; }

    public string Token => Caja.Token;

    public static Task<PilotoDeCartera> DeLaCajaAsync(ProductoCompleto producto) => PrepararAsync(producto, "pilotocaja", conPersonas: true);

    /// <summary>
    /// La de la Caja de Recaudo con el kit (T456), aparte: la cuota que se paga es la primera. Su administrador queda con la versión nueva al
    /// sembrarla, mientras el testigo de sesión está fresco: en una corrida larga vence antes de que llegue el último recorrido que la usa.
    /// </summary>
    public static Task<PilotoDeCartera> DeLaCajaConElKitAsync(ProductoCompleto producto) =>
        UnaVez.PorProductoAsync(producto, "cartera:pilotocajakit:ventana", async () =>
        {
            // Los documentos salen de un contador y el del asociado de la caja está en sus capturas: esa cooperativa se siembra antes.
            await DeLaCajaAsync(producto);
            var coop = await PrepararAsync(producto, "pilotocajakit", conPersonas: false);
            using var http = producto.Api.CreateClient();
            using var respuesta = await CarteraE2E.ConClaveAsync(http, coop.Token, HttpMethod.Put, "/api/profile/preferencias",
                new { preferencias = new Dictionary<string, string> { ["ui.ventanas-nuevas"] = "[\"caja-de-recaudo\"]" } });
            if (!respuesta.IsSuccessStatusCode)
                throw new InvalidOperationException($"La versión nueva de la caja no quedó puesta: «{await respuesta.Content.ReadAsStringAsync()}»");
            return coop;
        });

    public static Task<PilotoDeCartera> DeLasSesionesAsync(ProductoCompleto producto) => PrepararAsync(producto, "pilotosesion", conPersonas: false);

    /// <summary>La de los valores que no se entienden: cobra y arquea, y la cuota pagada dos veces la rechazaría el servidor.</summary>
    public static async Task<PilotoDeCartera> DelValorAsync(ProductoCompleto producto)
    {
        // Los documentos salen de un contador y el del asociado de la caja está en sus capturas: esa cooperativa se siembra antes.
        await DeLaCajaAsync(producto);
        return await PrepararAsync(producto, "pilotovalor", conPersonas: false);
    }

    private static Task<PilotoDeCartera> PrepararAsync(ProductoCompleto producto, string nombre, bool conPersonas) =>
        UnaVez.PorProductoAsync(producto, $"cartera:{nombre}", async () =>
        {
            using var http = producto.Api.CreateClient();
            var caja = await CajaE2E.PreparadaAsync(producto.Api, http, nombre);
            var esc = caja.Escenario;
            // El administrador no trae alcance de Cartera (sin él no ve oficinas ni líneas): se le da el total, como al administrador de cartera.
            await CaptacionesE2E.AlcanceTotalDelAdministradorAsync(producto.Api, esc.Coop);

            Guid? deConsulta = null, paraSolicitar = null;
            string? documentoDeConsulta = null, documentoParaSolicitar = null;
            if (conPersonas)
            {
                var (_, persona, _) = await DesembolsoE2E.CreditoDesembolsadoAsync(http, esc, "Consulta");
                deConsulta = persona;
                documentoDeConsulta = await ContabilidadE2E.DocumentoDeAsync(http, caja.Token, persona);
                paraSolicitar = await OriginacionE2E.DeudorAsync(http, caja.Token, "Solicitante");
                documentoParaSolicitar = await ContabilidadE2E.DocumentoDeAsync(http, caja.Token, paraSolicitar.Value);
            }

            var correo = esc.Coop.CorreoAdmin ?? $"admin.recaudo_{nombre}@coop.cartera.test";
            return new PilotoDeCartera
            {
                Caja = caja,
                DocumentoDelAsociado = await ContabilidadE2E.DocumentoDeAsync(http, caja.Token, caja.Persona),
                PersonaDeConsulta = deConsulta,
                DocumentoDeConsulta = documentoDeConsulta,
                PersonaParaSolicitar = paraSolicitar,
                DocumentoParaSolicitar = documentoParaSolicitar,
                Administrador = await Ingreso.ConSegundoFactorAsync(http, caja.Token, correo, $"Car-recaudo_{nombre}-2026!"),
            };
        });
}

/// <summary>Contabilidad iniciada, con el ejercicio abierto y tres auxiliares de movimiento que no exigen tercero, cruce ni centro.</summary>
public sealed class PilotoContable
{
    public const string Sufijo = "pilotoconta";

    public required string Token { get; init; }
    public required Usuario Administrador { get; init; }

    /// <summary>Gasto (seguros), gasto (aseo) y caja, en ese orden.</summary>
    public IReadOnlyList<string> Cuentas { get; } = [ContabilidadE2E.GastoSeguros, ContabilidadE2E.GastoAseo, ContabilidadE2E.CajaNorte];

    public static Task<PilotoContable> PrepararAsync(ProductoCompleto producto) => PrepararAsync(producto, Sufijo);

    /// <summary>La del recorrido del comprobante, una por versión (T436): cada una contabiliza y deja su lista y su consecutivo como los espera.</summary>
    public static Task<PilotoContable> DelComprobanteAsync(ProductoCompleto producto, bool conElKit) => PrepararAsync(producto, conElKit ? "pilotocontakit" : Sufijo);

    /// <summary>La de los soportes: deja un borrador, que saldría en las capturas del recorrido del comprobante.</summary>
    public static Task<PilotoContable> DeLosSoportesAsync(ProductoCompleto producto) => PrepararAsync(producto, "pilotosoporte");

    private static Task<PilotoContable> PrepararAsync(ProductoCompleto producto, string sufijo) => UnaVez.PorProductoAsync(producto, $"contable:{sufijo}", async () =>
    {
        var coop = await ContabilidadE2E.CooperativaAisladaAsync(producto.Api, sufijo, DateTime.Today.Year);
        using var http = producto.Api.CreateClient();
        await ContabilidadE2E.CrearAuxiliarAsync(http, coop.TokenAdmin, ContabilidadE2E.GastoSeguros, "Seguros generales");
        await ContabilidadE2E.CrearAuxiliarAsync(http, coop.TokenAdmin, ContabilidadE2E.GastoAseo, "Aseo y elementos");
        await ContabilidadE2E.CrearAuxiliarAsync(http, coop.TokenAdmin, ContabilidadE2E.CajaNorte, "Caja general");
        return new PilotoContable
        {
            Token = coop.TokenAdmin,
            Administrador = await Ingreso.ConSegundoFactorAsync(http, coop.TokenAdmin, $"admin.{sufijo}@coop.contabilidad.test", $"Conta-{sufijo}-2026!"),
        };
    });
}

/// <summary>
/// La contabilidad de las ventanas del comprobante que el recorrido de la etapa 1 no abre (T435): una cuenta que exige tercero y documento cruce, con
/// dos terceros que ya tienen saldo, otra que exige centro de costo, dos sucursales y un comprobante contabilizado. Documentos fijos: salen en las capturas.
/// </summary>
public sealed class PilotoDelComprobante
{
    public const string Cartera = "14050501";
    public const string Centro = "Administración";
    public const string SucursalPrincipal = "Principal";
    public const string OtraSucursal = "Norte";
    public const string DocumentoDeUno = "900100301";
    public const string DocumentoDeDos = "900100302";
    public const string NombreDeUno = "TERCEROUNO";
    public const string NombreDeDos = "TERCERODOS";

    public required string Token { get; init; }
    public required Usuario Administrador { get; init; }
    public required Guid Uno { get; init; }
    public required Guid Dos { get; init; }
    public required Guid Principal { get; init; }
    public required Guid CentroId { get; init; }

    /// <summary>La cartera de los dos terceros contra la caja: 300.000 (FV 900) y 120.000 (FV 901).</summary>
    public required Guid Contabilizado { get; init; }

    public static Task<PilotoDelComprobante> PrepararAsync(ProductoCompleto producto) => PrepararAsync(producto, "pilotoventanas");

    /// <summary>2026-12-21: con doce cuentas más de aseo (51101011 a 51101022), para ver cuántas muestra la lista del buscador.</summary>
    public static Task<PilotoDelComprobante> ConMuchasCuentasAsync(ProductoCompleto producto) => UnaVez.PorProductoAsync(producto, "comprobante:cuentas", async () =>
    {
        var coop = await PrepararAsync(producto, "pilotoancho");
        using var http = producto.Api.CreateClient();
        for (var i = 11; i <= 22; i++)
            await ContabilidadE2E.CrearCuentaAsync(http, coop.Token, $"511010{i}", $"Aseo y elementos de la sede número {i}", "511010", ["CNT"]);
        return coop;
    });

    /// <summary>La que busca con F2 en una ventana (<c>Accounting.VoucherSearchMode</c>), y la de la apertura; una por versión, que crea un tercero y la apertura.</summary>
    public static Task<PilotoDelComprobante> ConVentanaF2Async(ProductoCompleto producto, bool conElKit) => UnaVez.PorProductoAsync(producto, $"comprobante:f2:{conElKit}", async () =>
    {
        var coop = await PrepararAsync(producto, conElKit ? "pilotofkit" : "pilotof");
        using var http = producto.Api.CreateClient();
        var parametros = await ContabilidadE2E.GetAsync(http, coop.Token, "/api/admin/parametros");
        var modo = parametros.EnumerateArray().Single(p => p.GetProperty("clave").GetString() == "Accounting.VoucherSearchMode").GetProperty("publicId").GetGuid();
        var resp = await ContabilidadE2E.EnviarAsync(http, coop.Token, HttpMethod.Put, $"/api/admin/parametros/{modo}", new { valor = "VentanaF2" });
        resp.IsSuccessStatusCode.Should().BeTrue($"buscar con F2 en una ventana: «{await resp.Content.ReadAsStringAsync()}»");
        return coop;
    });

    private static Task<PilotoDelComprobante> PrepararAsync(ProductoCompleto producto, string sufijo) => UnaVez.PorProductoAsync(producto, $"comprobante:{sufijo}", async () =>
    {
        var coop = await ContabilidadE2E.CooperativaAisladaAsync(producto.Api, sufijo, DateTime.Today.Year);
        using var http = producto.Api.CreateClient();
        var t = coop.TokenAdmin;
        await ContabilidadE2E.CrearAuxiliarAsync(http, t, ContabilidadE2E.CajaNorte, "Caja general");
        await ContabilidadE2E.CrearAuxiliarAsync(http, t, ContabilidadE2E.GastoSeguros, "Seguros generales");
        await ContabilidadE2E.CrearCuentaAsync(http, t, Cartera, "Créditos de consumo", "140505", ["CNT"], tercero: true, cruce: true);
        await ContabilidadE2E.CrearCuentaAsync(http, t, ContabilidadE2E.GastoAseo, "Aseo y elementos", "511010", ["CNT"], centro: true);
        var centro = await ContabilidadE2E.EnviarAsync(http, t, HttpMethod.Post, "/api/core/cost-centers", new { code = "ADM", name = Centro });
        centro.StatusCode.Should().Be(System.Net.HttpStatusCode.Created, $"centro de costo: «{await centro.Content.ReadAsStringAsync()}»");
        var sucursal = await ContabilidadE2E.EnviarAsync(http, t, HttpMethod.Post, "/api/core/branches", new { name = OtraSucursal, shortName = "NTE" });
        sucursal.IsSuccessStatusCode.Should().BeTrue($"sucursal: «{await sucursal.Content.ReadAsStringAsync()}»");
        var uno = await PilotoComercial.TerceroAsync(http, t, NombreDeUno, DocumentoDeUno, new { });
        var dos = await PilotoComercial.TerceroAsync(http, t, NombreDeDos, DocumentoDeDos, new { });
        var contabilizado = await ContabilidadE2E.ContabilizarAsync(http, t, DateOnly.FromDateTime(DateTime.Today), "Cartera de los dos terceros",
        [
            ContabilidadE2E.Linea(Cartera, coop.SucursalPrincipal, 300_000m, 0m, uno, "FV", "900"),
            ContabilidadE2E.Linea(Cartera, coop.SucursalPrincipal, 120_000m, 0m, dos, "FV", "901"),
            ContabilidadE2E.Linea(ContabilidadE2E.CajaNorte, coop.SucursalPrincipal, 0m, 420_000m),
        ]);
        return new PilotoDelComprobante
        {
            Token = t, Uno = uno, Dos = dos, Principal = coop.SucursalPrincipal, Contabilizado = contabilizado,
            CentroId = (await ContabilidadE2E.LeerAsync(centro)).GetGuid(),
            Administrador = await Ingreso.ConSegundoFactorAsync(http, t, $"admin.{sufijo}@coop.contabilidad.test", $"Conta-{sufijo}-2026!"),
        };
    });
}
