using System.Globalization;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Reports;

// ----------------------------------------------------------------------------------------------------- daily-sales --

/// <summary>
/// <c>daily-sales</c>: el informe diario de ventas (pedido del dueño del 2026-12-09). Es un informe de control, sin consecutivo propio: el
/// comprobante de informe diario dejó de ser obligatorio con el documento equivalente electrónico (Resolución DIAN 165 de 2023; Oficio
/// 6259 de 2024). Filtros <c>from</c>/<c>to</c> (sin ellos, el día de hoy; con uno solo, ese día), <c>pointOfSale</c>,
/// <c>cashRegister</c>, <c>documentType</c> y el propio <c>categoryLevel</c> (<c>main</c>, de fábrica, o <c>sub</c>). (nuevo)
/// </summary>
public sealed record DailySalesReportQuery(FiltrosDeInformeDeInventario Filtros, string? CategoryLevel = null) : IRequest<Result<TablaExportable>>;

/// <summary>
/// Arma el informe diario como una tabla con encabezado y bloques (<see cref="TablaExportable.Encabezado"/>,
/// <see cref="TablaExportable.Bloques"/>): numeración por serie, por categoría, por tarifa de IVA, por medio de pago, por punto de venta y
/// caja, notas crédito y, con más de un día, por día. Las cifras son las que cada documento guardó al confirmarse (bruto, descuento e
/// impuestos de cada línea, total, retenciones y pagos): no se recalcula nada. Suma sólo lo confirmado; los anulados se cuentan en la
/// numeración. Los documentos son los de <see cref="DatosDeVentasYCaja.DocumentosAsync"/>, con el alcance por punto de venta de quien
/// pregunta (<c>IAlcanceDeInventario</c>); los huecos de la numeración sólo se cuentan, sin decir de qué documento son. (nuevo)
/// </summary>
public sealed class DailySalesReportQueryHandler(IApplicationDbContext db, IAlcanceDeInventario alcanceDeLaPeticion, IDateTimeService reloj)
    : IRequestHandler<DailySalesReportQuery, Result<TablaExportable>>
{
    public const string NivelPrincipal = "main";
    public const string NivelSubcategoria = "sub";
    public const string Titulo = "Informe diario de ventas";

    public static readonly VistaDeInformeDeInventario Vista = new(
        "daily-sales", Titulo,
        "El día en una hoja: numeración, ventas por categoría y por tarifa de IVA, medios de pago, puntos de venta y notas crédito.",
        "informe-diario-de-ventas", ["from", "to", "pointOfSale", "cashRegister", "documentType"], ["categoryLevel"]);

    private static readonly CultureInfo Cultura = FormatoDelProducto.Cultura;
    private const TipoDeColumna Pesos = TipoDeColumna.MonedaConCentavos;

    public async Task<Result<TablaExportable>> Handle(DailySalesReportQuery request, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var pedido = request.Filtros;
        var desde = pedido.From ?? pedido.To ?? hoy;
        var hasta = pedido.To ?? pedido.From ?? hoy;
        if (hasta < desde) return Result.Failure<TablaExportable>(FiltrosDeInformeDeInventario.RangoInvalido);
        var f = new FiltrosDeInformeDeInventario
        {
            From = desde, To = hasta, PointOfSale = pedido.PointOfSale, CashRegister = pedido.CashRegister, Session = pedido.Session,
            DocumentType = pedido.DocumentType,
        };
        var porSubcategoria = string.Equals(request.CategoryLevel?.Trim(), NivelSubcategoria, StringComparison.OrdinalIgnoreCase);

        var datos = new DatosDeVentasYCaja(db, alcanceDeLaPeticion);
        var filtros = await datos.FiltrosAsync(f, ct);
        if (filtros.IsFailure) return Result.Failure<TablaExportable>(filtros.Error);

        var clasesDeVenta = DatosDeVentasYCaja.ClasesDeVenta.ToList();
        var clases = clasesDeVenta.Concat(DatosDeVentasYCaja.ClasesDeDevolucion).ToList();
        var consulta = (await datos.DocumentosAsync(f, filtros.Value, hoy, ct))
            .Where(d => clases.Contains(d.Class) && (d.Status == DocumentStatus.Confirmed || d.Status == DocumentStatus.Voided));
        if (f.DocumentType is { } tipoPedido)
            consulta = consulta.Where(d => db.InventoryDocumentTypes.Any(t => t.Id == d.DocumentTypeId && t.PublicId == tipoPedido));
        var ventasConfirmadas = consulta.Where(d => d.Status == DocumentStatus.Confirmed && clasesDeVenta.Contains(d.Class));

        var documentos = await consulta
            .Select(d => new Documento(d.Id, d.DocumentTypeId, d.Class, d.Status, d.Prefix, d.Number, d.OperationDate, d.PointOfSaleId, d.CashRegisterId,
                d.CashSessionId,
                d.Subtotal, d.DiscountTotal, d.TaxTotal, d.WithholdingTotal, d.Total))
            .ToListAsync(ct);
        var encabezado = await EncabezadoBaseAsync(datos, filtros.Value, f, desde, hasta, porSubcategoria, ct);
        var subtitulo = TextoDeFechas(desde, hasta);
        var membrete = await MembreteAsync(ct);
        if (documentos.Count == 0)
            return Result.Success(new TablaExportable(Titulo, subtitulo, [], [], null, ["No hay documentos de venta en el período elegido."])
            {
                Encabezado = encabezado,
                Membrete = membrete, Ubicacion = Ubicacion, GeneradoEl = reloj.AhoraLocal,
            });

        var lineas = await (from l in db.InventoryDocumentLines.AsNoTracking()
                            join d in ventasConfirmadas on l.DocumentId equals d.Id
                            where !l.IsDeleted
                            select new Linea(l.Id, l.DocumentId, l.ProductId, l.GrossAmount, l.DiscountAmount)).ToListAsync(ct);
        var impuestos = await (from t in db.DocumentTaxLines.AsNoTracking()
                               join d in ventasConfirmadas on t.DocumentId equals d.Id
                               where !t.IsDeleted
                               select new Impuesto(t.DocumentId, t.DocumentLineId, t.Kind, t.Rate, t.Amount)).ToListAsync(ct);
        var pagos = await (from p in db.DocumentPayments.AsNoTracking()
                           join d in consulta on p.DocumentId equals d.Id
                           where !p.IsDeleted && d.Status == DocumentStatus.Confirmed
                           select new Pago(p.DocumentId, p.MeansCode, p.MeansName, p.MeansClass, p.Direction, p.Amount)).ToListAsync(ct);

        var productoIds = lineas.Select(l => l.ProductId).Distinct().ToList();
        var productos = await db.Products.AsNoTracking().IgnoreQueryFilters().Where(p => productoIds.Contains(p.Id))
            .Select(p => new Producto(p.Id, p.CategoryId, p.VatSaleTreatment)).ToDictionaryAsync(p => p.Id, ct);
        var categorias = await db.ProductCategories.AsNoTracking().IgnoreQueryFilters()
            .Select(c => new Categoria(c.Id, c.Name, c.Path)).ToDictionaryAsync(c => c.Id, ct);
        var tipoIds = documentos.Select(d => d.DocumentTypeId).Distinct().ToList();
        var tipos = await db.InventoryDocumentTypes.AsNoTracking().IgnoreQueryFilters().Where(t => tipoIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Code, ct);

        var ventas = documentos.Where(d => d.Confirmado && !d.EsNota).ToList();
        var notas = documentos.Where(d => d.Confirmado && d.EsNota).ToList();
        // La caja de cada documento es la de la venta: la del POS o, en oficina, la caja donde se cobró (pedido del dueño del 2026-12-09).
        var lugares = await datos.LugaresAsync(ventas.Concat(notas).Select(d => (d.Id, d.PointOfSaleId, d.CashRegisterId, d.CashSessionId)), ct);
        var puntos = await datos.PuntosAsync(lugares.Values.Select(l => l.PuntoId).OfType<int>(), ct);
        var cajas = await datos.CajasAsync(lugares.Values.Select(l => l.CajaId).OfType<int>(), ct);
        var totalVentas = ventas.Sum(d => d.Total);
        var totalNotas = notas.Sum(d => d.Total);
        var retenciones = ventas.Sum(d => d.WithholdingTotal);

        encabezado.Add(new("Documentos de venta", ventas.Count, TipoDeColumna.Entero));
        encabezado.Add(new("Anulados", documentos.Count(d => d.Status == DocumentStatus.Voided && !d.EsNota), TipoDeColumna.Entero));
        encabezado.Add(new("Valor de las transacciones", totalVentas, Pesos));
        if (retenciones != 0m) encabezado.Add(new("Retenciones practicadas por clientes", retenciones, Pesos));
        encabezado.Add(new("Notas crédito", notas.Count, TipoDeColumna.Entero));
        encabezado.Add(new("Valor de las notas crédito", totalNotas, Pesos));
        encabezado.Add(new("Neto", totalVentas - totalNotas, Pesos, Destacado: true));

        var movimientos = Movimientos(lineas, impuestos, productos, categorias);
        var delDocumento = ImpuestosDelDocumento(impuestos);
        var bloques = new List<TablaExportable>
        {
            await NumeracionAsync(documentos, tipos, ct),
            PorCategoria(movimientos, delDocumento, totalVentas, porSubcategoria),
            PorTarifa(movimientos, delDocumento, totalVentas),
            PorMedio(ventas, pagos, totalVentas, retenciones),
            PorPunto(ventas, notas, lugares, puntos, cajas),
        };
        if (notas.Count > 0) bloques.Add(await NotasAsync(notas, pagos, ct));
        if (desde != hasta) bloques.Add(PorDia(ventas, notas));

        return Result.Success(new TablaExportable(Titulo, subtitulo, [], [], null,
        [
            "Las cifras son las que cada documento guardó al confirmarse: bruto, descuento e impuestos de cada línea, total, retenciones y pagos. No se recalculan.",
            "Suman sólo los documentos confirmados. Los anulados se cuentan en la numeración. Las notas crédito se muestran aparte y se restan en el neto.",
            "La tarifa de IVA es la de la factura; «Exento», «Excluido» o «Sin IVA» sale de cómo está marcado hoy el producto.",
            "La factura de oficina cuenta en la caja donde se cobró; la que no pasó por ninguna caja (a crédito, facturación masiva) va como «" + SinCaja + "».",
        ])
        {
            Encabezado = encabezado,
            Bloques = bloques,
            Membrete = membrete, Ubicacion = Ubicacion, GeneradoEl = reloj.AhoraLocal,
        });
    }

    /// <summary>Dónde está el informe en el menú, para el pie del PDF.</summary>
    public const string Ubicacion = "Ventas › Informes de ventas";

    /// <summary>La cooperativa que emite el informe (la empresa viva más antigua, como en los demás impresos), con el NIT en puntos y su dígito.</summary>
    private async Task<MembreteDeInforme?> MembreteAsync(CancellationToken ct)
    {
        var empresa = await db.Companies.AsNoTracking().Where(c => !c.IsDeleted).OrderBy(c => c.Id)
            .Select(c => new { c.Name, c.TaxId, c.TaxIdCheckDigit }).FirstOrDefaultAsync(ct);
        if (empresa is null || string.IsNullOrWhiteSpace(empresa.Name)) return null;
        return new MembreteDeInforme(empresa.Name.Trim(), NitConPuntos(empresa.TaxId, empresa.TaxIdCheckDigit));
    }

    /// <summary>«800.121.426-5»: el número en grupos de mil si es sólo dígitos, y el dígito de verificación si lo hay. Nulo sin número.</summary>
    internal static string? NitConPuntos(string? numero, string? digito)
    {
        if (string.IsNullOrWhiteSpace(numero)) return null;
        var limpio = numero.Trim();
        var conPuntos = limpio.All(char.IsAsciiDigit) && long.TryParse(limpio, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            ? FormatoDelProducto.NumeroDeDocumento(n)
            : limpio;
        return string.IsNullOrWhiteSpace(digito) ? conPuntos : $"{conPuntos}-{digito.Trim()}";
    }

    // ------------------------------------------------------------------------------------------------- encabezado --

    private async Task<List<DatoDeEncabezado>> EncabezadoBaseAsync(DatosDeVentasYCaja datos, FiltrosDeCaja filtros, FiltrosDeInformeDeInventario f,
        DateOnly desde, DateOnly hasta, bool porSubcategoria, CancellationToken ct)
    {
        var punto = filtros.PuntoId is int p ? (await datos.PuntosAsync([p], ct)).GetValueOrDefault(p) : null;
        var caja = filtros.CajaId is int k ? (await datos.CajasAsync([k], ct)).GetValueOrDefault(k) : null;
        string? tipo = null;
        if (f.DocumentType is { } t)
            tipo = await db.InventoryDocumentTypes.AsNoTracking().IgnoreQueryFilters().Where(x => x.PublicId == t)
                .Select(x => x.Code + " · " + x.Name).FirstOrDefaultAsync(ct);
        return
        [
            new(desde == hasta ? "Fecha" : "Fechas", TextoDeFechas(desde, hasta)),
            new("Punto de venta", punto ?? "Todos"),
            new("Caja", caja ?? "Todas"),
            new("Tipo de documento", tipo ?? "Todos"),
            new("Agrupado por", porSubcategoria ? "Subcategoría" : "Categoría principal"),
        ];
    }

    private static string TextoDeFechas(DateOnly desde, DateOnly hasta) =>
        desde == hasta ? desde.ToString("dd/MM/yyyy", Cultura) : $"Del {desde.ToString("dd/MM/yyyy", Cultura)} al {hasta.ToString("dd/MM/yyyy", Cultura)}";

    // -------------------------------------------------------------------------------------------------- numeración --

    private async Task<TablaExportable> NumeracionAsync(List<Documento> documentos, Dictionary<int, string> tipos, CancellationToken ct)
    {
        var filas = new List<FilaExportable>();
        foreach (var serie in documentos.GroupBy(d => string.IsNullOrWhiteSpace(d.Prefix) ? $"·{tipos.GetValueOrDefault(d.DocumentTypeId)}" : d.Prefix.Trim())
                     .OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var prefijo = serie.First().Prefix.Trim();
            var numerados = serie.Where(d => d.Number is not null).ToList();
            var primero = numerados.MinBy(d => d.Number);
            var ultimo = numerados.MaxBy(d => d.Number);
            int? enOtros = null;
            long? sinDocumento = null;
            if (prefijo.Length > 0 && primero is not null && ultimo is not null)
            {
                var (min, max) = (primero.Number!.Value, ultimo.Number!.Value);
                var usados = await db.InventoryDocuments.AsNoTracking()
                    .Where(d => d.Prefix == prefijo && d.Number != null && d.Number >= min && d.Number <= max)
                    .Select(d => new { d.Id, Numero = d.Number!.Value }).ToListAsync(ct);
                var propios = serie.Select(d => d.Id).ToHashSet();
                enOtros = usados.Where(u => !propios.Contains(u.Id)).Select(u => u.Numero).Distinct().Count();
                sinDocumento = Math.Max(0L, max - min + 1 - usados.Select(u => u.Numero).Distinct().LongCount());
            }
            filas.Add(new FilaExportable(
            [
                prefijo.Length > 0 ? prefijo : "Sin prefijo",
                string.Join(", ", serie.Select(d => tipos.GetValueOrDefault(d.DocumentTypeId) ?? string.Empty).Distinct().Order(StringComparer.Ordinal)),
                primero?.Numero, ultimo?.Numero,
                serie.Count(d => d.Confirmado), serie.Count(d => d.Status == DocumentStatus.Voided), enOtros, sinDocumento,
            ]));
        }
        return new TablaExportable("Numeración", string.Empty,
        [
            new("Serie"), new("Tipo de documento"), new("Primero"), new("Último"), new("Confirmados", TipoDeColumna.Entero),
            new("Anulados", TipoDeColumna.Entero), new("En otros documentos", TipoDeColumna.Entero), new("Sin documento", TipoDeColumna.Entero),
        ], filas, null,
        [
            "«En otros documentos»: números del rango que usan documentos que no entran en este informe (otro punto de venta, otra fecha u otro tipo). «Sin documento»: números del rango que ningún documento usa.",
        ]);
    }

    // -------------------------------------------------------------------------------------- categorías y tarifas --

    /// <summary>Cada línea vendida con su categoría, su tarifa de IVA y sus cifras.</summary>
    private static List<Movimiento> Movimientos(List<Linea> lineas, List<Impuesto> impuestos, Dictionary<int, Producto> productos,
        Dictionary<int, Categoria> categorias)
    {
        var porLinea = impuestos.Where(i => i.LineaId is not null && !EsRetencion(i.Kind)).ToLookup(i => i.LineaId!.Value);
        var resultado = new List<Movimiento>(lineas.Count);
        foreach (var l in lineas)
        {
            var suyos = porLinea[l.Id].ToList();
            var iva = suyos.Where(i => i.Kind == TaxKind.Iva).ToList();
            var producto = productos.GetValueOrDefault(l.ProductId);
            var (principal, sub) = CategoriaDe(producto, categorias);
            var tarifa = iva.Count > 0
                ? TarifaDeIva.Con(iva.Select(i => i.Rate).FirstOrDefault(r => r is not null) ?? 0m)
                : TarifaDeIva.Sin(producto?.Tratamiento);
            resultado.Add(new Movimiento(principal, sub, tarifa, l.Bruto, l.Descuento, l.Bruto - l.Descuento, iva.Sum(i => i.Valor),
                suyos.Where(i => i.Kind != TaxKind.Iva).Sum(i => i.Valor)));
        }
        return resultado;
    }

    /// <summary>Los impuestos que el documento guardó sin línea (no las retenciones): IVA y otros.</summary>
    private static (decimal Iva, decimal Otros) ImpuestosDelDocumento(List<Impuesto> impuestos)
    {
        var sinLinea = impuestos.Where(i => i.LineaId is null && !EsRetencion(i.Kind)).ToList();
        return (sinLinea.Where(i => i.Kind == TaxKind.Iva).Sum(i => i.Valor), sinLinea.Where(i => i.Kind != TaxKind.Iva).Sum(i => i.Valor));
    }

    private static bool EsRetencion(TaxKind kind) => kind is TaxKind.ReteFuente or TaxKind.ReteIva or TaxKind.ReteIca;

    /// <summary>La categoría principal y la subcategoría (segundo nivel) de un producto, por la ruta materializada de su categoría.</summary>
    private static (string Principal, string Sub) CategoriaDe(Producto? producto, Dictionary<int, Categoria> categorias)
    {
        if (producto is null || !categorias.TryGetValue(producto.CategoriaId, out var propia)) return ("Sin categoría", "Sin subcategoría");
        var ruta = propia.Ruta.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0).Where(id => id > 0).ToList();
        if (ruta.Count == 0) ruta = [propia.Id];
        string Nombre(int id) => categorias.TryGetValue(id, out var c) ? c.Nombre : "Sin categoría";
        return (Nombre(ruta[0]), ruta.Count > 1 ? Nombre(ruta[1]) : "Sin subcategoría");
    }

    private static TablaExportable PorCategoria(List<Movimiento> movimientos, (decimal Iva, decimal Otros) delDocumento, decimal totalVentas,
        bool porSubcategoria)
    {
        var conOtros = movimientos.Any(m => m.Otros != 0m) || delDocumento.Otros != 0m;
        var columnas = new List<ColumnaExportable> { new("Categoría") };
        if (porSubcategoria) columnas.Add(new("Subcategoría"));
        columnas.AddRange([new("Tarifa de IVA"), new("Bruto", Pesos), new("Descuento", Pesos), new("Base", Pesos), new("IVA", Pesos)]);
        if (conOtros) columnas.Add(new("Otros impuestos", Pesos));
        columnas.Add(new("Total", Pesos));

        object?[] Fila(IEnumerable<object?> claves, decimal bruto, decimal descuento, decimal @base, decimal iva, decimal otros, decimal total)
        {
            var valores = new List<object?>(claves) { bruto, descuento, @base, iva };
            if (conOtros) valores.Add(otros);
            valores.Add(total);
            return [.. valores];
        }

        var filas = movimientos
            .GroupBy(m => (m.Principal, Sub: porSubcategoria ? m.Sub : string.Empty, m.Tarifa))
            .OrderBy(g => g.Key.Principal, StringComparer.CurrentCulture).ThenBy(g => g.Key.Sub, StringComparer.CurrentCulture)
            .ThenBy(g => g.Key.Tarifa.Orden).ThenBy(g => g.Key.Tarifa.Puntos)
            .Select(g => new FilaExportable(Fila(porSubcategoria ? [g.Key.Principal, g.Key.Sub, g.Key.Tarifa.Texto] : [g.Key.Principal, g.Key.Tarifa.Texto],
                g.Sum(m => m.Bruto), g.Sum(m => m.Descuento), g.Sum(m => m.Base), g.Sum(m => m.Iva), g.Sum(m => m.Otros), g.Sum(m => m.Total))))
            .ToList();
        var vacias = porSubcategoria ? 2 : 1;
        if (delDocumento.Iva != 0m || delDocumento.Otros != 0m)
            filas.Add(new FilaExportable(Fila(Rotulo("Impuestos del documento", vacias),
                0m, 0m, 0m, delDocumento.Iva, delDocumento.Otros, delDocumento.Iva + delDocumento.Otros)));
        var diferencia = totalVentas - movimientos.Sum(m => m.Total) - delDocumento.Iva - delDocumento.Otros;
        if (diferencia != 0m)
            filas.Add(new FilaExportable(Fila(Rotulo("Diferencia con el total de los documentos", vacias),
                0m, 0m, 0m, 0m, 0m, diferencia), Resaltada: true));
        var totales = new FilaExportable(Fila(Rotulo("Total", vacias),
            movimientos.Sum(m => m.Bruto), movimientos.Sum(m => m.Descuento), movimientos.Sum(m => m.Base), movimientos.Sum(m => m.Iva) + delDocumento.Iva,
            movimientos.Sum(m => m.Otros) + delDocumento.Otros, totalVentas));
        return new TablaExportable(porSubcategoria ? "Por subcategoría" : "Por categoría", string.Empty, columnas, filas, totales,
            ["Base = bruto − descuento. Total = base + IVA + otros impuestos."]);
    }

    /// <summary>Un rótulo en la primera columna y las demás columnas de texto vacías.</summary>
    private static IEnumerable<object?> Rotulo(string texto, int vacias) => [texto, .. Enumerable.Repeat<object?>(null, vacias)];

    private static TablaExportable PorTarifa(List<Movimiento> movimientos, (decimal Iva, decimal Otros) delDocumento, decimal totalVentas)
    {
        var conOtros = movimientos.Any(m => m.Otros != 0m) || delDocumento.Otros != 0m;
        var columnas = new List<ColumnaExportable> { new("Tarifa de IVA"), new("Base", Pesos), new("IVA", Pesos) };
        if (conOtros) columnas.Add(new("Otros impuestos", Pesos));
        columnas.Add(new("Total", Pesos));

        object?[] Fila(string tarifa, decimal @base, decimal iva, decimal otros, decimal total) =>
            conOtros ? [tarifa, @base, iva, otros, total] : [tarifa, @base, iva, total];

        var filas = movimientos.GroupBy(m => m.Tarifa).OrderBy(g => g.Key.Orden).ThenBy(g => g.Key.Puntos)
            .Select(g => new FilaExportable(Fila(g.Key.Texto, g.Sum(m => m.Base), g.Sum(m => m.Iva), g.Sum(m => m.Otros), g.Sum(m => m.Total))))
            .ToList();
        if (delDocumento.Iva != 0m || delDocumento.Otros != 0m)
            filas.Add(new FilaExportable(Fila("Impuestos del documento", 0m, delDocumento.Iva, delDocumento.Otros, delDocumento.Iva + delDocumento.Otros)));
        var diferencia = totalVentas - movimientos.Sum(m => m.Total) - delDocumento.Iva - delDocumento.Otros;
        if (diferencia != 0m) filas.Add(new FilaExportable(Fila("Diferencia con el total de los documentos", 0m, 0m, 0m, diferencia), Resaltada: true));
        var totales = new FilaExportable(Fila("Total", movimientos.Sum(m => m.Base), movimientos.Sum(m => m.Iva) + delDocumento.Iva,
            movimientos.Sum(m => m.Otros) + delDocumento.Otros, totalVentas));
        return new TablaExportable("Por tarifa de IVA", string.Empty, columnas, filas, totales, []);
    }

    // ------------------------------------------------------------------------------------------ medios y puntos --

    private static TablaExportable PorMedio(List<Documento> ventas, List<Pago> pagos, decimal totalVentas, decimal retenciones)
    {
        var ids = ventas.Select(d => d.Id).ToHashSet();
        var deVentas = pagos.Where(p => ids.Contains(p.DocumentoId)).ToList();
        var filas = deVentas
            .GroupBy(p => (p.Codigo, p.Nombre, p.Clase))
            .OrderBy(g => (int)g.Key.Clase).ThenBy(g => g.Key.Codigo, StringComparer.Ordinal)
            .Select(g => new FilaExportable(
            [
                $"{g.Key.Codigo} · {g.Key.Nombre}", SalesPaymentsDetailReportQueryHandler.TextoDeClase(g.Key.Clase),
                g.Count(p => p.Direccion == PaymentDirection.Received), g.Sum(p => p.Direccion == PaymentDirection.Received ? p.Valor : -p.Valor),
            ]))
            .ToList();
        if (retenciones != 0m)
            filas.Add(new FilaExportable(["Retenciones practicadas por clientes", "Retención", ventas.Count(d => d.WithholdingTotal != 0m), retenciones]));
        var neto = deVentas.Sum(p => p.Direccion == PaymentDirection.Received ? p.Valor : -p.Valor);
        var diferencia = totalVentas - neto - retenciones;
        if (diferencia != 0m) filas.Add(new FilaExportable(["Diferencia con el valor de las transacciones", null, null, diferencia], Resaltada: true));
        var totales = new FilaExportable(["Total", null, deVentas.Count(p => p.Direccion == PaymentDirection.Received) + ventas.Count(d => d.WithholdingTotal != 0m),
            totalVentas]);
        return new TablaExportable("Por medio de pago", string.Empty,
            [new("Medio"), new("Clase"), new("Transacciones", TipoDeColumna.Entero), new("Valor", Pesos)], filas, totales,
            ["Una venta pagada con varios medios cuenta en cada uno. Lo reintegrado en la misma venta se resta del medio."]);
    }

    /// <summary>El punto y la caja del renglón de lo que no pasó por ninguna caja (la factura de oficina a crédito o de la facturación masiva).</summary>
    public const string SinPunto = "Sin punto de venta";

    public const string SinCaja = "Sin caja (oficina o crédito)";

    private static TablaExportable PorPunto(List<Documento> ventas, List<Documento> notas, Dictionary<int, LugarDeLaVenta> lugares,
        Dictionary<int, string> puntos, Dictionary<int, string> cajas)
    {
        string Punto(Documento d) => lugares[d.Id].PuntoId is int p ? puntos.GetValueOrDefault(p) ?? string.Empty : SinPunto;
        string Caja(Documento d) => lugares[d.Id].CajaId is int c ? cajas.GetValueOrDefault(c) ?? string.Empty : SinCaja;
        var filas = ventas.Concat(notas)
            .GroupBy(d => (Punto: Punto(d), Caja: Caja(d)))
            .OrderBy(g => g.Key.Caja == SinCaja).ThenBy(g => g.Key.Punto, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Caja, StringComparer.Ordinal)
            .Select(g =>
            {
                var v = g.Where(d => !d.EsNota).ToList();
                var n = g.Where(d => d.EsNota).Sum(d => d.Total);
                return new FilaExportable([g.Key.Punto, g.Key.Caja, v.Count, v.Sum(d => d.Total), n, v.Sum(d => d.Total) - n]);
            })
            .ToList();
        var totalVentas = ventas.Sum(d => d.Total);
        var totalNotas = notas.Sum(d => d.Total);
        return new TablaExportable("Por punto de venta y caja", string.Empty,
            [new("Punto de venta"), new("Caja"), new("Documentos", TipoDeColumna.Entero), new("Ventas", Pesos), new("Notas crédito", Pesos), new("Neto", Pesos)],
            filas, new FilaExportable(["Total", null, ventas.Count, totalVentas, totalNotas, totalVentas - totalNotas]), []);
    }

    // ---------------------------------------------------------------------------------------------- notas y días --

    private async Task<TablaExportable> NotasAsync(List<Documento> notas, List<Pago> pagos, CancellationToken ct)
    {
        var ids = notas.Select(n => n.Id).ToList();
        var afectados = (await (from l in db.DocumentLinks.AsNoTracking()
                                join o in db.InventoryDocuments.AsNoTracking() on l.SourceDocumentId equals o.Id
                                where ids.Contains(l.TargetDocumentId) && l.Kind == DocumentLinkKind.NoteOf && !l.IsDeleted
                                select new { l.TargetDocumentId, o.Prefix, o.Number }).ToListAsync(ct))
            .GroupBy(x => x.TargetDocumentId)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => $"{x.Prefix} {x.Number}".Trim()).Distinct()));
        var reintegros = pagos.Where(p => ids.Contains(p.DocumentoId)).ToLookup(p => p.DocumentoId);
        var filas = notas.OrderBy(n => n.Fecha).ThenBy(n => n.Prefix, StringComparer.Ordinal).ThenBy(n => n.Number)
            .Select(n => new FilaExportable(
            [
                n.Numero, n.Fecha, afectados.GetValueOrDefault(n.Id) ?? string.Empty, n.Base, n.TaxTotal, n.Total,
                string.Join(", ", reintegros[n.Id].Select(p => $"{p.Codigo} · {p.Nombre}").Distinct()),
            ]))
            .ToList();
        return new TablaExportable("Notas crédito y devoluciones", string.Empty,
            [new("Documento"), new("Fecha", TipoDeColumna.Fecha), new("Afecta a"), new("Base", Pesos), new("Impuestos", Pesos), new("Total", Pesos), new("Reintegro")],
            filas, new FilaExportable(["Total", null, null, notas.Sum(n => n.Base), notas.Sum(n => n.TaxTotal), notas.Sum(n => n.Total), null]),
            ["Las notas crédito no se descuentan de cada categoría: se restan en el neto."]);
    }

    private static TablaExportable PorDia(List<Documento> ventas, List<Documento> notas)
    {
        var filas = ventas.Concat(notas).GroupBy(d => d.Fecha).OrderBy(g => g.Key)
            .Select(g =>
            {
                var v = g.Where(d => !d.EsNota).ToList();
                var n = g.Where(d => d.EsNota).Sum(d => d.Total);
                return new FilaExportable([g.Key, v.Count, v.Sum(d => d.Base), v.Sum(d => d.TaxTotal), v.Sum(d => d.Total), n, v.Sum(d => d.Total) - n]);
            })
            .ToList();
        var totalVentas = ventas.Sum(d => d.Total);
        var totalNotas = notas.Sum(d => d.Total);
        return new TablaExportable("Por día", string.Empty,
        [
            new("Día", TipoDeColumna.Fecha), new("Documentos", TipoDeColumna.Entero), new("Base", Pesos), new("Impuestos", Pesos), new("Ventas", Pesos),
            new("Notas crédito", Pesos), new("Neto", Pesos),
        ], filas, new FilaExportable(["Total", ventas.Count, ventas.Sum(d => d.Base), ventas.Sum(d => d.TaxTotal), totalVentas, totalNotas,
            totalVentas - totalNotas]), []);
    }

    // ------------------------------------------------------------------------------------------------------ tipos --

    private sealed record Documento(int Id, int DocumentTypeId, DocumentClass Class, DocumentStatus Status, string Prefix, long? Number, DateOnly Fecha,
        int? PointOfSaleId, int? CashRegisterId, int? CashSessionId, decimal Subtotal, decimal DiscountTotal, decimal TaxTotal, decimal WithholdingTotal,
        decimal Total)
    {
        public bool EsNota => DatosDeVentasYCaja.ClasesDeDevolucion.Contains(Class);
        public bool Confirmado => Status == DocumentStatus.Confirmed;
        public decimal Base => Subtotal - DiscountTotal;
        public string Numero => $"{Prefix} {Number}".Trim();
    }

    private sealed record Linea(int Id, int DocumentoId, int ProductId, decimal Bruto, decimal Descuento);

    private sealed record Impuesto(int DocumentoId, int? LineaId, TaxKind Kind, decimal? Rate, decimal Valor);

    private sealed record Pago(int DocumentoId, string Codigo, string Nombre, PaymentMeansClass Clase, PaymentDirection Direccion, decimal Valor);

    private sealed record Producto(int Id, int CategoriaId, VatSaleTreatment Tratamiento);

    private sealed record Categoria(int Id, string Nombre, string Ruta);

    private sealed record Movimiento(string Principal, string Sub, TarifaDeIva Tarifa, decimal Bruto, decimal Descuento, decimal Base, decimal Iva, decimal Otros)
    {
        public decimal Total => Base + Iva + Otros;
    }

    /// <summary>La tarifa de IVA de una línea: la que guardó la factura o, sin IVA, el tratamiento del producto. Ordena excluido, exento, sin IVA y las tarifas de menor a mayor.</summary>
    internal sealed record TarifaDeIva(int Orden, decimal Puntos, string Texto)
    {
        public static TarifaDeIva Con(decimal tarifa)
        {
            // La tarifa se guarda como fracción (0,19); una en puntos (19) se lee igual.
            var puntos = tarifa <= 1m ? tarifa * 100m : tarifa;
            return new TarifaDeIva(10, puntos, $"IVA {puntos.ToString("0.##", Cultura)} %");
        }

        public static TarifaDeIva Sin(VatSaleTreatment? tratamiento) => tratamiento switch
        {
            VatSaleTreatment.Excluded => new TarifaDeIva(0, 0m, "Excluido"),
            VatSaleTreatment.Exempt => new TarifaDeIva(1, 0m, "Exento"),
            _ => new TarifaDeIva(2, 0m, "Sin IVA"),
        };

        public bool Equals(TarifaDeIva? otra) => otra is not null && Orden == otra.Orden && Puntos == otra.Puntos;

        public override int GetHashCode() => HashCode.Combine(Orden, Puntos);
    }
}
