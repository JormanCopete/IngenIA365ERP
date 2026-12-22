using System.Globalization;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Domain.Common.Text;
using A = IngenIA365ERP.Domain.Accounting.AuxiliarPorUsuario;

namespace IngenIA365ERP.Application.Accounting.Reports.AuxiliarPorUsuario;

/// <summary>Una línea contabilizada del rango, ya leída del libro con todo lo que el informe puede mostrar. (nuevo)</summary>
public sealed record MovimientoDelAuxiliar
{
    public required string Cuenta { get; init; }
    public required DateOnly Fecha { get; init; }
    /// <summary>El comprobante (Id interno, sólo para agrupar: no sale del armador).</summary>
    public required long Documento { get; init; }
    public required Guid ComprobantePublicId { get; init; }
    public required string Tipo { get; init; }
    public string TipoNombre { get; init; } = string.Empty;
    public long? Numero { get; init; }
    public required string Modulo { get; init; }
    /// <summary>Quien registró el comprobante, tal como quedó guardado (el cajero en lo que viene de Recaudo y Comercial).</summary>
    public required string Usuario { get; init; }
    public string? Tercero { get; init; }
    public string? DescripcionDelComprobante { get; init; }
    public string? DescripcionDeLaLinea { get; init; }
    public string? DocumentoCruce { get; init; }
    public string? CentroDeCosto { get; init; }
    public string? Oficina { get; init; }
    public DateTimeOffset? RegistradoEl { get; init; }
    /// <summary>El orden de la línea en el libro (su Id), para que el saldo corrido sea estable.</summary>
    public long Orden { get; init; }
    public decimal Debito { get; init; }
    public decimal Credito { get; init; }

    public string Comprobante => Numero is { } n ? $"{Tipo}-{n}" : $"{Tipo} (sin número)";
}

/// <summary>
/// Una cuenta del informe: su saldo inicial real (sin los filtros de usuario, módulo, tipo ni tercero, con el signo de su naturaleza) y
/// sus débitos y créditos totales del rango sin esos filtros, que son los que dan el saldo final real. (nuevo)
/// </summary>
public sealed record CuentaDelAuxiliar(string Codigo, string Nombre, bool NaturalezaDebito, decimal SaldoInicial, decimal DebitosDelRango, decimal CreditosDelRango)
{
    public decimal Efecto(decimal debito, decimal credito) => NaturalezaDebito ? debito - credito : credito - debito;
    public decimal SaldoFinal => SaldoInicial + Efecto(DebitosDelRango, CreditosDelRango);
}

/// <summary>Cómo armar el informe. <paramref name="TopeDeFilas"/>: lo más de detalle que se arma (0 = todo, para los archivos). (nuevo)</summary>
public sealed record OpcionesDelArmador(
    IReadOnlyList<string> Agrupamientos,
    string Detalle,
    IReadOnlyList<string> Columnas,
    bool ConFiltroDeMovimiento,
    bool Resumenes,
    Func<string, string> NombreDeUsuario,
    Func<string, string> NombreDeModulo,
    int TopeDeFilas = 0);

/// <summary>Lo que arma el armador; el encabezado de texto (período, filtros) lo pone la consulta. (nuevo)</summary>
public sealed record AuxiliarArmado(
    IReadOnlyList<ColumnaExportable> Columnas,
    IReadOnlyList<FilaExportable> Filas,
    FilaExportable Totales,
    IReadOnlyList<TablaExportable> Bloques,
    IReadOnlyList<DatoDeEncabezado> Cifras,
    bool Recortado);

/// <summary>
/// Feature 037: arma el «Auxiliar por usuario y módulo» a partir de los movimientos ya leídos. Puro: no toca la base, así toda regla de
/// saldos se prueba con cifras escritas a mano. Las reglas:
/// <list type="bullet">
/// <item>Cada grupo trae sus comprobantes, débitos, créditos y neto (débito − crédito).</item>
/// <item>El <b>saldo es de la cuenta</b>: sólo el grupo de Cuenta del primer nivel, y el de Día debajo de él, llevan saldo inicial y
/// final, y sólo si no hay filtro de usuario, módulo, tipo ni tercero (con filtro, el saldo de la cuenta no sale de lo filtrado).</item>
/// <item>El <b>saldo corrido</b> del detalle, con las mismas condiciones: el detalle cuelga de la cuenta o de la cuenta y el día.</item>
/// <item>Con filtro, el bloque «Referencia de las cuentas» dice el saldo inicial real, lo filtrado, lo movido por los demás y el final.</item>
/// </list>
/// (nuevo)
/// </summary>
public static class ArmadorDelAuxiliar
{
    private static readonly CultureInfo Cultura = FormatoDelProducto.Cultura;

    public const string ClaveComprobante = "_comprobante";
    public const string ClaveCuenta = "_cuenta";
    public const string ClaveId = "_id";
    public const string ClavePadre = "_padre";
    public const string SinUsuario = "(sin usuario)";

    private sealed class Disposicion
    {
        public int Concepto;
        public List<(string Codigo, int Indice)> Detalle = [];
        public int Comprobantes;
        public int? SaldoInicial;
        public int Debitos, Creditos, Neto;
        public int? Saldo;
        public int Comprobante, Cuenta, Id, Padre;
        public int Total;
    }

    public static AuxiliarArmado Armar(IReadOnlyList<MovimientoDelAuxiliar> movimientos, IReadOnlyList<CuentaDelAuxiliar> cuentas, OpcionesDelArmador o)
    {
        var porCodigo = cuentas.ToDictionary(c => c.Codigo, StringComparer.Ordinal);
        var niveles = o.Agrupamientos.Where(A.EsAgrupamiento).Distinct(StringComparer.Ordinal).Take(A.MaximoDeAgrupamientos).ToList();
        var conDetalle = o.Detalle != A.Resumen;
        var unaSolaCuenta = cuentas.Count == 1;
        // ¿Puede haber saldos? Sin filtro de movimiento, con la cuenta arriba (o una sola cuenta y sin agrupar).
        var conSaldos = !o.ConFiltroDeMovimiento && ((niveles.Count > 0 && niveles[0] == A.PorCuenta) || (niveles.Count == 0 && unaSolaCuenta));

        var (columnas, d) = Columnas(conDetalle, o.Columnas, conSaldos);
        var filas = new List<FilaExportable>();
        var detalleArmado = 0;
        var recortado = false;

        var ordenados = movimientos.OrderBy(m => m.Fecha).ThenBy(m => m.Tipo, StringComparer.Ordinal).ThenBy(m => m.Numero ?? long.MaxValue).ThenBy(m => m.Orden).ToList();
        Grupos(ordenados, 0, "", null, null);

        // Totales del informe.
        var debitos = movimientos.Sum(m => m.Debito);
        var creditos = movimientos.Sum(m => m.Credito);
        var totales = Vacia(d);
        totales[d.Concepto] = "Total";
        totales[d.Comprobantes] = movimientos.Select(m => m.Documento).Distinct().Count();
        totales[d.Debitos] = debitos;
        totales[d.Creditos] = creditos;
        totales[d.Neto] = debitos - creditos;
        decimal? saldoInicialTotal = null, saldoFinalTotal = null;
        var listadas = CuentasListadas();
        if (conSaldos && listadas.Count > 0 && listadas.Select(c => c.NaturalezaDebito).Distinct().Count() == 1)
        {
            saldoInicialTotal = listadas.Sum(c => c.SaldoInicial);
            saldoFinalTotal = listadas.Sum(c => c.SaldoFinal);
            totales[d.SaldoInicial!.Value] = saldoInicialTotal;
            totales[d.Saldo!.Value] = saldoFinalTotal;
        }

        var cifras = new List<DatoDeEncabezado>();
        if (saldoInicialTotal is { } si) cifras.Add(new("Saldo inicial", si, TipoDeColumna.MontoContable));
        cifras.Add(new("Débitos", debitos, TipoDeColumna.MontoContable));
        cifras.Add(new("Créditos", creditos, TipoDeColumna.MontoContable));
        cifras.Add(new("Neto (débito − crédito)", debitos - creditos, TipoDeColumna.MontoContable, Destacado: saldoFinalTotal is null));
        if (saldoFinalTotal is { } sf) cifras.Add(new("Saldo final", sf, TipoDeColumna.MontoContable, Destacado: true));

        var bloques = new List<TablaExportable>();
        if (o.ConFiltroDeMovimiento) bloques.Add(Referencia());
        if (o.Resumenes)
        {
            bloques.Add(Resumen("Resumen por módulo", "Módulo", movimientos.GroupBy(m => m.Modulo).Select(g => (o.NombreDeModulo(g.Key), g.ToList()))));
            bloques.Add(Resumen("Resumen por usuario", "Usuario", movimientos.GroupBy(m => m.Usuario).Select(g => (Usuario(g.Key), g.ToList()))));
        }

        return new AuxiliarArmado(columnas, filas, new FilaExportable(totales), bloques, cifras, recortado);

        // ------------------------------------------------------------------------------------------------------------------------

        List<CuentaDelAuxiliar> CuentasListadas()
        {
            var conMovimiento = movimientos.Select(m => m.Cuenta).ToHashSet(StringComparer.Ordinal);
            return cuentas.Where(c => conMovimiento.Contains(c.Codigo) || (!o.ConFiltroDeMovimiento && c.SaldoInicial != 0m)).ToList();
        }

        string Usuario(string guardado) => string.IsNullOrWhiteSpace(guardado) ? SinUsuario : o.NombreDeUsuario(guardado);

        void Grupos(List<MovimientoDelAuxiliar> lista, int nivel, string padre, CuentaDelAuxiliar? cuentaDelGrupo, decimal? saldoDeEntrada)
        {
            if (nivel == niveles.Count)
            {
                if (!conDetalle) return;
                // Saldo corrido: el detalle cuelga de la cuenta (o de cuenta y día), sin filtro de movimiento.
                var corrido = conSaldos && (niveles.Count == 0 || niveles.All(n => n is A.PorCuenta or A.PorDia)) ? saldoDeEntrada : null;
                var cuenta = cuentaDelGrupo ?? (unaSolaCuenta ? cuentas[0] : null);
                if (niveles.Count == 0 && corrido is null && conSaldos && cuenta is not null) corrido = cuenta.SaldoInicial;
                if (corrido is not null && niveles.Count == 0)
                {
                    var inicial = Vacia(d);
                    inicial[d.Concepto] = "Saldo inicial";
                    inicial[d.Saldo!.Value] = corrido;
                    inicial[d.Id] = $"{padre}/si";
                    inicial[d.Padre] = padre;
                    filas.Add(new FilaExportable(inicial, Resaltada: true) { Nivel = nivel, Clase = ClaseDeFila.Subtotal });
                }
                Detalle(lista, nivel, padre, cuenta, corrido);
                return;
            }

            var agrupamiento = niveles[nivel];
            var grupos = lista.GroupBy(m => Llave(agrupamiento, m), StringComparer.Ordinal).Select(g => (Llave: g.Key, Movs: g.ToList()));
            // Con la cuenta arriba y sin filtro, las cuentas con saldo y sin movimiento también salen (saldo inicial = final).
            if (agrupamiento == A.PorCuenta && nivel == 0 && conSaldos)
            {
                var presentes = lista.Select(m => m.Cuenta).ToHashSet(StringComparer.Ordinal);
                grupos = grupos.Concat(cuentas.Where(c => c.SaldoInicial != 0m && !presentes.Contains(c.Codigo)).Select(c => (c.Codigo, new List<MovimientoDelAuxiliar>())));
            }

            var indice = 0;
            decimal? saldoDelDia = saldoDeEntrada;
            foreach (var (llave, movs) in Ordenar(agrupamiento, grupos))
            {
                var id = $"{padre}/{indice++}";
                var fila = Vacia(d);
                fila[d.Concepto] = Etiqueta(agrupamiento, llave, movs);
                var deb = movs.Sum(m => m.Debito);
                var cre = movs.Sum(m => m.Credito);
                fila[d.Comprobantes] = movs.Select(m => m.Documento).Distinct().Count();
                fila[d.Debitos] = deb;
                fila[d.Creditos] = cre;
                fila[d.Neto] = deb - cre;
                fila[d.Id] = id;
                fila[d.Padre] = padre;

                CuentaDelAuxiliar? cuenta = cuentaDelGrupo;
                decimal? saldoInicialDelGrupo = null;
                if (agrupamiento == A.PorCuenta && porCodigo.TryGetValue(llave, out var c))
                {
                    cuenta = c;
                    fila[d.Cuenta] = c.Codigo;
                    if (conSaldos && nivel == 0) saldoInicialDelGrupo = c.SaldoInicial;
                }
                else if (agrupamiento == A.PorDia && conSaldos && nivel == 1 && niveles[0] == A.PorCuenta && cuenta is not null)
                {
                    saldoInicialDelGrupo = saldoDelDia;
                }
                if (saldoInicialDelGrupo is { } inicial && cuenta is not null)
                {
                    var final = inicial + cuenta.Efecto(deb, cre);
                    fila[d.SaldoInicial!.Value] = inicial;
                    fila[d.Saldo!.Value] = final;
                    if (agrupamiento == A.PorDia) saldoDelDia = final;
                }
                filas.Add(new FilaExportable(fila) { Nivel = nivel, Clase = ClaseDeFila.Grupo });
                Grupos(movs, nivel + 1, id, cuenta, saldoInicialDelGrupo);
            }
        }

        void Detalle(List<MovimientoDelAuxiliar> lista, int nivel, string padre, CuentaDelAuxiliar? cuenta, decimal? saldo)
        {
            IEnumerable<IReadOnlyList<MovimientoDelAuxiliar>> renglones = o.Detalle == A.PorLinea
                ? lista.Select(m => (IReadOnlyList<MovimientoDelAuxiliar>)[m])
                : lista.GroupBy(m => m.Documento).Select(g => (IReadOnlyList<MovimientoDelAuxiliar>)g.ToList());
            var i = 0;
            foreach (var r in renglones)
            {
                if (o.TopeDeFilas > 0 && detalleArmado >= o.TopeDeFilas) { recortado = true; return; }
                detalleArmado++;
                var m = r[0];
                var deb = r.Sum(x => x.Debito);
                var cre = r.Sum(x => x.Credito);
                var fila = Vacia(d);
                fila[d.Concepto] = m.Comprobante;
                foreach (var (codigo, indice) in d.Detalle) fila[indice] = ValorDeDetalle(codigo, r);
                fila[d.Debitos] = deb;
                fila[d.Creditos] = cre;
                fila[d.Neto] = deb - cre;
                if (saldo is not null && cuenta is not null)
                {
                    saldo += cuenta.Efecto(deb, cre);
                    fila[d.Saldo!.Value] = saldo;
                }
                fila[d.Comprobante] = m.ComprobantePublicId.ToString();
                fila[d.Cuenta] = m.Cuenta;
                fila[d.Id] = $"{padre}/d{i++}";
                fila[d.Padre] = padre;
                filas.Add(new FilaExportable(fila) { Nivel = nivel, Clase = ClaseDeFila.Detalle });
            }
        }

        object? ValorDeDetalle(string codigo, IReadOnlyList<MovimientoDelAuxiliar> r)
        {
            var m = r[0];
            return codigo switch
            {
                "fecha" => m.Fecha,
                "modulo" => o.NombreDeModulo(m.Modulo),
                "usuario" => Usuario(m.Usuario),
                A.ColTercero => Uno(r.Select(x => x.Tercero)),
                A.ColDescripcion => o.Detalle == A.PorLinea ? m.DescripcionDeLaLinea ?? m.DescripcionDelComprobante : m.DescripcionDelComprobante,
                A.ColDocumentoCruce => Uno(r.Select(x => x.DocumentoCruce)),
                A.ColCentroDeCosto => Uno(r.Select(x => x.CentroDeCosto)),
                A.ColOficina => Uno(r.Select(x => x.Oficina)),
                A.ColHoraDeRegistro => m.RegistradoEl?.ToString("dd/MM/yyyy HH:mm", Cultura),
                _ => null,
            };
        }

        string Llave(string agrupamiento, MovimientoDelAuxiliar m) => agrupamiento switch
        {
            A.PorCuenta => m.Cuenta,
            A.PorDia => m.Fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            A.PorUsuario => m.Usuario ?? string.Empty,
            A.PorModulo => m.Modulo,
            A.PorTipo => m.Tipo,
            A.PorOficina => m.Oficina ?? string.Empty,
            A.PorTercero => m.Tercero ?? string.Empty,
            _ => string.Empty,
        };

        string Etiqueta(string agrupamiento, string llave, List<MovimientoDelAuxiliar> movs) => agrupamiento switch
        {
            A.PorCuenta => porCodigo.TryGetValue(llave, out var c) ? $"{c.Codigo} · {c.Nombre}" : llave,
            A.PorDia => DateOnly.ParseExact(llave, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dddd dd/MM/yyyy", Cultura) is var t
                ? char.ToUpper(t[0], Cultura) + t[1..] : llave,
            A.PorUsuario => Usuario(llave),
            A.PorModulo => o.NombreDeModulo(llave),
            A.PorTipo => movs.Count > 0 && !string.IsNullOrWhiteSpace(movs[0].TipoNombre) ? $"{llave} · {movs[0].TipoNombre}" : llave,
            A.PorOficina => string.IsNullOrEmpty(llave) ? "(sin oficina)" : llave,
            A.PorTercero => string.IsNullOrEmpty(llave) ? "(sin tercero)" : llave,
            _ => llave,
        };

        IEnumerable<(string, List<MovimientoDelAuxiliar>)> Ordenar(string agrupamiento, IEnumerable<(string Llave, List<MovimientoDelAuxiliar> Movs)> grupos) =>
            agrupamiento switch
            {
                A.PorCuenta or A.PorDia or A.PorTipo => grupos.OrderBy(g => g.Llave, StringComparer.Ordinal),
                _ => grupos.OrderBy(g => Etiqueta(agrupamiento, g.Llave, g.Movs), StringComparer.Create(Cultura, ignoreCase: true)),
            };

        TablaExportable Referencia()
        {
            var cols = new List<ColumnaExportable>
            {
                new("Cuenta"), new("Saldo inicial", TipoDeColumna.MontoContable), new("Lo filtrado (neto)", TipoDeColumna.MontoContable),
                new("Movido por los demás (neto)", TipoDeColumna.MontoContable), new("Saldo final", TipoDeColumna.MontoContable),
            };
            var refFilas = new List<FilaExportable>();
            foreach (var c in CuentasListadas().OrderBy(c => c.Codigo, StringComparer.Ordinal))
            {
                var propios = movimientos.Where(m => m.Cuenta == c.Codigo).ToList();
                var filtrado = c.Efecto(propios.Sum(m => m.Debito), propios.Sum(m => m.Credito));
                var total = c.Efecto(c.DebitosDelRango, c.CreditosDelRango);
                refFilas.Add(new FilaExportable([$"{c.Codigo} · {c.Nombre}", c.SaldoInicial, filtrado, total - filtrado, c.SaldoFinal],
                    Resaltada: total != filtrado));
            }
            return new TablaExportable("Referencia de las cuentas (todos los usuarios y módulos)", string.Empty, cols, refFilas, null,
                ["Con filtro de usuario, módulo, tipo o tercero el saldo no sale de lo filtrado: aquí está el saldo real de cada cuenta. En ámbar, las cuentas que otros también movieron."]);
        }

        TablaExportable Resumen(string titulo, string nombre, IEnumerable<(string Etiqueta, List<MovimientoDelAuxiliar> Movs)> grupos)
        {
            var cols = new List<ColumnaExportable>
            {
                new(nombre), new("Comprobantes", TipoDeColumna.Entero), new("Débitos", TipoDeColumna.MontoContable),
                new("Créditos", TipoDeColumna.MontoContable), new("Neto", TipoDeColumna.MontoContable),
            };
            var resFilas = grupos.OrderBy(g => g.Etiqueta, StringComparer.Create(Cultura, ignoreCase: true))
                .Select(g => new FilaExportable([g.Etiqueta, g.Movs.Select(m => m.Documento).Distinct().Count(), g.Movs.Sum(m => m.Debito),
                    g.Movs.Sum(m => m.Credito), g.Movs.Sum(m => m.Debito) - g.Movs.Sum(m => m.Credito)]))
                .ToList();
            var tot = new FilaExportable(["Total", movimientos.Select(m => m.Documento).Distinct().Count(), debitos, creditos, debitos - creditos]);
            return new TablaExportable(titulo, string.Empty, cols, resFilas, tot, []);
        }
    }

    private static object?[] Vacia(Disposicion d) => new object?[d.Total];

    /// <summary>Un valor si todas las líneas dicen lo mismo, «(varios)» si dicen cosas distintas y nada si ninguna dice nada.</summary>
    private static string? Uno(IEnumerable<string?> valores)
    {
        var distintos = valores.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.Ordinal).Take(2).ToList();
        return distintos.Count switch { 0 => null, 1 => distintos[0], _ => "(varios)" };
    }

    private static (IReadOnlyList<ColumnaExportable>, Disposicion) Columnas(bool conDetalle, IReadOnlyList<string> opcionales, bool conSaldos)
    {
        var cols = new List<ColumnaExportable>();
        var d = new Disposicion();
        int Agregar(ColumnaExportable c) { cols.Add(c); return cols.Count - 1; }

        d.Concepto = Agregar(new ColumnaExportable("Concepto") { Ancho = 5 });
        if (conDetalle)
        {
            d.Detalle.Add(("fecha", Agregar(new ColumnaExportable("Fecha", TipoDeColumna.Fecha))));
            d.Detalle.Add(("modulo", Agregar(new ColumnaExportable("Módulo"))));
            d.Detalle.Add(("usuario", Agregar(new ColumnaExportable("Usuario"))));
            foreach (var c in A.Columnas.Where(c => opcionales.Contains(c.Codigo)))
                d.Detalle.Add((c.Codigo, Agregar(new ColumnaExportable(c.Nombre) { Ancho = c.Codigo == A.ColDescripcion ? 4 : null })));
        }
        d.Comprobantes = Agregar(new ColumnaExportable("Comprobantes", TipoDeColumna.Entero) { Ancho = 1.6f });
        if (conSaldos) d.SaldoInicial = Agregar(new ColumnaExportable("Saldo inicial", TipoDeColumna.MontoContable));
        d.Debitos = Agregar(new ColumnaExportable("Débitos", TipoDeColumna.MontoContable));
        d.Creditos = Agregar(new ColumnaExportable("Créditos", TipoDeColumna.MontoContable));
        d.Neto = Agregar(new ColumnaExportable("Neto", TipoDeColumna.MontoContable));
        if (conSaldos) d.Saldo = Agregar(new ColumnaExportable("Saldo", TipoDeColumna.MontoContable));
        d.Comprobante = Agregar(new ColumnaExportable("Comprobante", Clave: ClaveComprobante));
        d.Cuenta = Agregar(new ColumnaExportable("Cuenta", Clave: ClaveCuenta));
        d.Id = Agregar(new ColumnaExportable("Id", Clave: ClaveId));
        d.Padre = Agregar(new ColumnaExportable("Padre", Clave: ClavePadre));
        d.Total = cols.Count;
        return (cols, d);
    }
}
