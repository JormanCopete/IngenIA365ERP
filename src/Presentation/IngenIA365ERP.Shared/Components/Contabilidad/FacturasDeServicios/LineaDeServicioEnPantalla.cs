using IngenIA365ERP.Shared.Services.Contabilidad;

namespace IngenIA365ERP.Shared.Components.Contabilidad.FacturasDeServicios;

/// <summary>Un impuesto de la línea como se digita: la tarifa en porcentaje y el valor, que se recalcula si cambia la base y se puede corregir. (nuevo)</summary>
public sealed class ImpuestoEnPantalla
{
    public required string Codigo { get; init; }
    public string Nombre { get; init; } = "";
    public decimal? Porcentaje { get; set; }
    public decimal Valor { get; set; }

    /// <summary>1 = mayor valor del gasto, 2 = descontable; nulo = lo que diga la configuración.</summary>
    public int? Tratamiento { get; set; }
    public string? CuentaCodigo { get; set; }
}

/// <summary>Una línea de la factura de servicios en la pantalla (feature 039). El valor viene del XML o sale de cantidad × precio − descuento. (nuevo)</summary>
public sealed class LineaDeServicioEnPantalla
{
    public const string Iva = "01";
    public const string Consumo = "04";

    public string? Descripcion { get; set; }
    public decimal Cantidad { get; private set; } = 1m;
    public decimal Precio { get; private set; }
    public decimal Descuento { get; private set; }
    public decimal Valor { get; private set; }
    public CuentaBuscadaDto? Cuenta { get; set; }
    public Guid? CentroPublicId { get; set; }
    public Guid? ConceptoPublicId { get; set; }

    /// <summary>El día de la operación en un documento soporte semanal; vacío = la fecha de emisión.</summary>
    public DateOnly? Dia { get; set; }
    public List<ImpuestoEnPantalla> Impuestos { get; } = [];

    public decimal IvaValor => De(Iva)?.Valor ?? 0m;
    public decimal? IvaPorcentaje => De(Iva)?.Porcentaje;
    public decimal ConsumoValor => De(Consumo)?.Valor ?? 0m;
    public decimal? ConsumoPorcentaje => De(Consumo)?.Porcentaje;

    /// <summary>Los demás impuestos que trajo el XML: se suman al gasto y se dicen, no se pierden.</summary>
    public IEnumerable<ImpuestoEnPantalla> Otros => Impuestos.Where(i => i.Codigo is not (Iva or Consumo));

    public int? TratamientoDelIva
    {
        get => De(Iva)?.Tratamiento;
        set { if (De(Iva) is { } iva) (iva.Tratamiento, iva.CuentaCodigo) = (value, null); }
    }

    public void CambiarCantidad(decimal v) { Cantidad = v; Recalcular(); }
    public void CambiarPrecio(decimal v) { Precio = v; Recalcular(); }
    public void CambiarDescuento(decimal v) { Descuento = v; Recalcular(); }

    /// <summary>La tarifa nueva recalcula el valor; vacía o en cero quita el impuesto.</summary>
    public void CambiarPorcentaje(string codigo, decimal? porcentaje)
    {
        if (porcentaje is null or 0m) { Impuestos.RemoveAll(i => i.Codigo == codigo); return; }
        var i = DeOCrear(codigo);
        i.Porcentaje = porcentaje;
        i.Valor = Calculado(porcentaje.Value);
    }

    /// <summary>El valor como lo dice la factura, aunque la tarifa dé otro centavo.</summary>
    public void CambiarImpuesto(string codigo, decimal valor)
    {
        if (valor == 0m) { Impuestos.RemoveAll(i => i.Codigo == codigo); return; }
        DeOCrear(codigo).Valor = valor;
    }

    private void Recalcular()
    {
        Valor = decimal.Round((Cantidad * Precio) - Descuento, 2, MidpointRounding.AwayFromZero);
        foreach (var i in Impuestos.Where(i => i.Porcentaje is not null)) i.Valor = Calculado(i.Porcentaje!.Value);
    }

    private decimal Calculado(decimal porcentaje) => decimal.Round(Valor * porcentaje / 100m, 2, MidpointRounding.AwayFromZero);

    private ImpuestoEnPantalla? De(string codigo) => Impuestos.FirstOrDefault(i => i.Codigo == codigo);

    private ImpuestoEnPantalla DeOCrear(string codigo)
    {
        if (De(codigo) is { } ya) return ya;
        var nuevo = new ImpuestoEnPantalla { Codigo = codigo };
        Impuestos.Add(nuevo);
        return nuevo;
    }

    public LineaDeServicioRequest Pedido() => new()
    {
        Description = Descripcion?.Trim() ?? "", Quantity = Cantidad, UnitPrice = Precio, Discount = Descuento, NetAmount = Valor, AccountCode = Cuenta?.Code,
        CostCenterPublicId = CentroPublicId, WithholdingConceptPublicId = ConceptoPublicId, ServiceDate = Dia,
        Taxes = [.. Impuestos.Select(i => new ImpuestoDeServicioRequest(i.Codigo, i.Porcentaje / 100m, i.Valor, i.Tratamiento, i.CuentaCodigo))],
    };

    /// <summary>La línea que propone el XML.</summary>
    public static LineaDeServicioEnPantalla Desde(LineaDeServicioRequest l, IReadOnlyList<CuentaDeFacturaDto> cuentas)
    {
        var linea = new LineaDeServicioEnPantalla
        {
            Descripcion = l.Description, Cantidad = l.Quantity, Precio = l.UnitPrice, Descuento = l.Discount,
            Valor = l.NetAmount ?? decimal.Round((l.Quantity * l.UnitPrice) - l.Discount, 2, MidpointRounding.AwayFromZero),
            Cuenta = cuentas.FirstOrDefault(c => c.Code == l.AccountCode)?.ParaElBuscador(), CentroPublicId = l.CostCenterPublicId, ConceptoPublicId = l.WithholdingConceptPublicId,
        };
        linea.Impuestos.AddRange(l.Taxes.Select(t => new ImpuestoEnPantalla { Codigo = t.DianTaxCode, Porcentaje = t.Rate * 100m, Valor = t.Amount ?? 0m, Tratamiento = t.Treatment, CuentaCodigo = t.AccountCode }));
        return linea;
    }

    /// <summary>La línea guardada.</summary>
    public static LineaDeServicioEnPantalla Desde(LineaDeFacturaDeServiciosDto l)
    {
        var linea = new LineaDeServicioEnPantalla
        {
            Descripcion = l.Description, Cantidad = l.Quantity, Precio = l.UnitPrice, Descuento = l.Discount, Valor = l.NetAmount, Cuenta = l.Account?.ParaElBuscador(),
            CentroPublicId = l.CostCenterPublicId, ConceptoPublicId = l.WithholdingConceptPublicId, Dia = l.ServiceDate,
        };
        linea.Impuestos.AddRange(l.Taxes.Select(t => new ImpuestoEnPantalla
        {
            Codigo = t.DianTaxCode, Nombre = t.Name, Porcentaje = t.Rate * 100m, Valor = t.Amount, Tratamiento = t.Treatment == "Deductible" ? 2 : 1, CuentaCodigo = t.Account?.Code,
        }));
        return linea;
    }

    /// <summary>Lo que se ve de la línea en las columnas de contenido propio (la huella del kit).</summary>
    public object LoQueSeVe => (Descripcion, Cuenta?.Code, CentroPublicId, ConceptoPublicId, Dia, TratamientoDelIva, IvaValor, string.Join('|', Otros.Select(o => $"{o.Codigo}{o.Valor}")));
}

/// <summary>Una retención en la pantalla: propuesta por el servidor o agregada a mano. (nuevo)</summary>
public sealed class RetencionEnPantalla
{
    public string Clase { get; set; } = "ReteFuente";
    public string? CodigoDeTarifa { get; set; }
    public string? Nombre { get; set; }
    public decimal Base { get; set; }
    public decimal? Porcentaje { get; set; }
    public decimal Valor { get; set; }
    public CuentaBuscadaDto? Cuenta { get; set; }

    public static string Texto(string? clase) => clase switch { "ReteIva" => "ReteIVA", "ReteIca" => "ReteICA", _ => "Retención en la fuente" };

    /// <summary>La base o la tarifa nuevas recalculan el valor al peso; se puede corregir después.</summary>
    public void Recalcular() { if (Porcentaje is { } p) Valor = decimal.Round(Base * p / 100m, 0, MidpointRounding.AwayFromZero); }

    public RetencionDeServicioRequest Pedido() => new(Clase, CodigoDeTarifa, string.IsNullOrWhiteSpace(Nombre) ? Texto(Clase) : Nombre.Trim(), Base, Porcentaje / 100m, Valor, Cuenta?.Code);

    public static RetencionEnPantalla Desde(RetencionDeFacturaDto r) => new()
    {
        Clase = r.Kind, CodigoDeTarifa = r.TaxRateCode, Nombre = r.Name, Base = r.Base, Porcentaje = r.Rate * 100m, Valor = r.Amount, Cuenta = r.Account?.ParaElBuscador(),
    };
}
