using IngenIA365ERP.Shared.Services.Contabilidad;

namespace IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto;

/// <summary>Una fila del presupuesto en la pantalla: la cuenta (y su sucursal y centro si los lleva), sus doce meses y lo que decía al leerla.</summary>
public sealed class LineaDelPresupuesto
{
    public const int Meses = 12;

    public required Guid AccountPublicId { get; init; }
    public required string AccountCode { get; init; }
    public required string AccountName { get; init; }
    public string? ParentCode { get; init; }
    public Guid? BranchPublicId { get; init; }
    public string? BranchName { get; init; }
    public Guid? CostCenterPublicId { get; init; }
    public string? CostCenterName { get; init; }
    public string? Origin { get; init; }

    public decimal[] Amounts { get; private init; } = new decimal[Meses];

    /// <summary>Lo guardado en el servidor cuando se leyó; en ceros si la fila es nueva.</summary>
    public decimal[] Leidos { get; private set; } = new decimal[Meses];

    /// <summary>Otra persona cambió esta misma fila mientras se editaba: lo que esa persona guardó está en <see cref="Leidos"/>.</summary>
    public bool Choca { get; set; }

    public decimal Total => Amounts.Sum();
    public bool Cambiada => !Amounts.AsSpan().SequenceEqual(Leidos);
    public (Guid, Guid?, Guid?) Clave => (AccountPublicId, BranchPublicId, CostCenterPublicId);
    public string Alcance => (BranchName ?? "Toda la empresa") + (CostCenterName is { } c ? $" · {c}" : "");

    /// <summary>De dónde salió, en palabras; si se cambió aquí, manda lo digitado.</summary>
    public string OrigenTexto => Cambiada ? "Sin guardar" : Origin switch
    {
        "Typed" => "Digitado",
        "File" => "Archivo",
        "Copy" => "Copia",
        "Projection" => "Proyección",
        _ => "",
    };

    public LineaPresupuestoInput Input() => new(AccountPublicId, BranchPublicId, CostCenterPublicId, [.. Amounts]);

    public static LineaDelPresupuesto De(LineaPresupuestoDto l)
    {
        var linea = new LineaDelPresupuesto
        {
            AccountPublicId = l.AccountPublicId, AccountCode = l.AccountCode, AccountName = l.AccountName, ParentCode = l.ParentCode, Origin = l.Origin,
            BranchPublicId = l.BranchPublicId, BranchName = l.BranchName, CostCenterPublicId = l.CostCenterPublicId, CostCenterName = l.CostCenterName,
        };
        for (var m = 0; m < Meses && m < l.Amounts.Count; m++) linea.Amounts[m] = linea.Leidos[m] = l.Amounts[m];
        return linea;
    }

    /// <summary>La misma fila con otro punto de partida: lo que hay ahora en el servidor (o nada, si la retiraron).</summary>
    public void PartirDe(LineaDelPresupuesto? delServidor) => Leidos = delServidor is null ? new decimal[Meses] : [.. delServidor.Leidos];

    /// <summary>
    /// Reparte <paramref name="total"/> entre los meses <paramref name="desde"/>..<paramref name="hasta"/> (0 a 11) en la proporción que ya tienen, o por
    /// igual si están en cero. Va a pesos y la diferencia al último mes con valor. Es lo que hace la vista trimestral y la anual al digitar.
    /// </summary>
    public void Repartir(int desde, int hasta, decimal total)
    {
        total = APesos(total);
        var suma = 0m;
        for (var m = desde; m <= hasta; m++) suma += Amounts[m];
        var nuevos = new decimal[hasta - desde + 1];
        for (var i = 0; i < nuevos.Length; i++) nuevos[i] = APesos(suma == 0m ? total / nuevos.Length : total * Amounts[desde + i] / suma);
        CuadrarAlUltimo(nuevos, total);
        nuevos.CopyTo(Amounts, desde);
    }

    /// <summary>Pone los meses según porcentajes que suman 100.</summary>
    public void PorPorcentajes(decimal total, IReadOnlyList<decimal> porcentajes)
    {
        total = APesos(total);
        var nuevos = porcentajes.Select(p => APesos(total * p / 100m)).ToArray();
        CuadrarAlUltimo(nuevos, total);
        nuevos.CopyTo(Amounts, 0);
    }

    private static void CuadrarAlUltimo(decimal[] valores, decimal total)
    {
        var diferencia = total - valores.Sum();
        for (var i = valores.Length - 1; diferencia != 0m && i >= 0; i--)
        {
            if ((valores[i] == 0m && total != diferencia) || valores[i] + diferencia < 0m) continue;
            valores[i] += diferencia;
            diferencia = 0m;
        }
    }

    public static decimal APesos(decimal valor) => Math.Max(0m, Math.Round(valor, 0, MidpointRounding.AwayFromZero));
}
