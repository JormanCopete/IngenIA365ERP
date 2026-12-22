using System.Text;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Reportes;

namespace IngenIA365ERP.Shared.Components.Cartera;

/// <summary>
/// Lo que se imprime desde el estado de cuenta, como HTML con el membrete de la cooperativa (feature 036, etapa 4: salió de la pantalla sin
/// cambiar nada). Sólo arma el texto; abrir la impresión es de quien lo pide.
/// </summary>
public static class ImpresosDelEstadoDeCuenta
{
    /// <summary>El estado de cuenta, con las columnas que eligió el usuario y, al final, su <paramref name="texto"/>.</summary>
    public static string EstadoDeCuenta(EstadoDeCuentaDeLaPersonaDto e, IReadOnlyList<ColumnasDelEstadoDeCuenta.Columna> visibles,
        IReadOnlyList<ProductoDelEstadoDeCuentaDto> productos, bool decimales, string? texto = null)
    {
        string V(decimal? valor) => FormatoDelEstadoDeCuenta.Valor(valor, decimales);
        var html = new StringBuilder();
        html.Append(Encabezado(e, "Estado de cuenta"));
        var t = e.Totales;
        html.Append("<div class=\"kpis\">");
        AgregarKpi(html, "Saldo de créditos", V(t.SaldoDeCreditos));
        AgregarKpi(html, "Total para cancelar", V(t.ParaCancelar) + (t.AportesPendientes > 0m ? $" (aportes {V(t.AportesPendientes)})" : ""));
        AgregarKpi(html, "Vencido", V(t.ValorVencido) + (t.VencidoEnAportes > 0m ? $" (aportes {V(t.VencidoEnAportes)})" : ""));
        AgregarKpi(html, "Mora máxima", $"{t.DiasDeMoraMaximos} días");
        AgregarKpi(html, "Aportes", V(t.SaldoEnAportes));
        AgregarKpi(html, "Ahorros", V(t.SaldoEnAhorros));
        if (t.CupoDisponible is { } cupo) AgregarKpi(html, "Cupo disponible", V(cupo));
        html.Append("</div>");
        html.Append("<table><thead><tr><th>Clase</th>");
        foreach (var c in visibles) html.Append($"<th class=\"{(c.Numerica ? "n" : "")}\">{H(c.Nombre)}</th>");
        html.Append("</tr></thead><tbody>");
        foreach (var p in productos)
        {
            html.Append($"<tr><td>{H(p.EsCredito ? "Crédito" : p.Naturaleza)}</td>");
            foreach (var c in visibles) html.Append($"<td class=\"{(c.Numerica ? "n" : "")}\">{H(c.Valor(p, decimales))}</td>");
            html.Append("</tr>");
        }
        html.Append("</tbody></table>");
        if (t.Conceptos.Count > 0)
        {
            html.Append("<h2>Resumen por concepto</h2><table class=\"resumen\"><tbody>");
            foreach (var (nombre, valor) in t.Conceptos) html.Append($"<tr><td>{H(nombre)}</td><td class=\"n\">{V(valor)}</td></tr>");
            html.Append($"</tbody><tfoot><tr><th>Total</th><th class=\"n\">{V(t.TotalDeConceptos)}</th></tr></tfoot></table>");
        }
        foreach (var aviso in e.Avisos) html.Append($"<p class=\"nota\">{H(aviso)}</p>");
        if (!string.IsNullOrWhiteSpace(texto)) html.Append($"<p class=\"texto-final\">{H(texto.Trim())}</p>");
        return Documento(html.ToString());
    }

    private static void AgregarKpi(StringBuilder html, string nombre, string valor) =>
        html.Append($"<div class=\"kpi\"><span>{H(nombre)}</span><b>{H(valor)}</b></div>");

    /// <summary>Una sección por persona (solicitudes, novedades, gestiones…), con las columnas que trae.</summary>
    public static string Seccion(EstadoDeCuentaDeLaPersonaDto e, string titulo, TablaReporteDto t)
    {
        var html = new StringBuilder(Encabezado(e, titulo));
        html.Append("<table><thead><tr>");
        var columnas = t.Columnas.Select((c, i) => (Columna: c, Indice: i)).Where(x => !x.Columna.EsOculta).ToList();
        foreach (var (c, _) in columnas) html.Append($"<th class=\"{(c.EsNumerica ? "n" : "")}\">{H(c.Nombre)}</th>");
        html.Append("</tr></thead><tbody>");
        foreach (var f in t.Filas)
        {
            html.Append(f.Resaltada ? "<tr class=\"resaltada\">" : "<tr>");
            foreach (var (c, i) in columnas)
                html.Append($"<td class=\"{(c.EsNumerica ? "n" : "")}\">{H(i < f.Valores.Count ? TablaReporteDto.Texto(f.Valores[i], c.Tipo) : "")}</td>");
            html.Append("</tr>");
        }
        html.Append("</tbody>");
        if (t.Totales is { } totales)
        {
            html.Append("<tfoot><tr>");
            foreach (var (c, i) in columnas)
                html.Append($"<th class=\"{(c.EsNumerica ? "n" : "")}\">{H(i < totales.Valores.Count ? TablaReporteDto.Texto(totales.Valores[i], c.Tipo) : "")}</th>");
            html.Append("</tr></tfoot>");
        }
        html.Append("</table>");
        return Documento(html.ToString());
    }

    /// <summary>Lo que se está mirando del producto elegido.</summary>
    public static string Detalle(EstadoDeCuentaDeLaPersonaDto e, ProductoDelEstadoDeCuentaDto p, DetalleDelProductoElegido detalle, bool decimales)
    {
        string V(decimal? valor) => FormatoDelEstadoDeCuenta.Valor(valor, decimales);
        var html = new StringBuilder(Encabezado(e, $"{detalle.Titulo} · {p.ProductoConReferencia} {p.Numero}"));
        html.Append("<table>");
        switch (detalle.Ver)
        {
            case VistaDelDetalle.Movimientos when p.EsCredito:
                html.Append("<thead><tr><th>Fecha valor</th><th>Movimiento</th><th>Rubro</th><th class=\"n\">Cuota</th><th class=\"n\">Débito</th><th class=\"n\">Crédito</th><th class=\"n\">Saldo</th><th>Comprobante</th></tr></thead><tbody>");
                foreach (var m in detalle.MovimientosDeCredito)
                    html.Append($"<tr><td>{TextosDeCreditos.Fecha(m.Fila.ValueDate)}</td><td>{H(TextosDeCreditos.ClaseDeMovimiento(m.Fila.Kind) + (m.Fila.Description is { } dm ? $" · {dm}" : ""))}</td><td>{H(TextosDeCreditos.Concepto(m.Fila.Concept))}</td><td class=\"n\">{m.Fila.Installment}</td><td class=\"n\">{(m.Debito > 0 ? V(m.Debito) : "")}</td><td class=\"n\">{(m.Credito > 0 ? V(m.Credito) : "")}</td><td class=\"n\">{V(m.Saldo)}</td><td>{H(detalle.Comprobantes.De(m.Fila.MessagePublicId).Texto)}</td></tr>");
                break;
            case VistaDelDetalle.Movimientos:
                html.Append("<thead><tr><th>Fecha valor</th><th>Movimiento</th><th class=\"n\">Débito</th><th class=\"n\">Crédito</th><th class=\"n\">Saldo</th><th>Comprobante</th></tr></thead><tbody>");
                if (detalle.SaldoInicialDeCuenta is { } inicial)
                    html.Append($"<tr><td>{TextosDeCreditos.Fecha(inicial.Desde)}</td><td><b>Saldo inicial</b></td><td></td><td></td><td class=\"n\">{V(inicial.Saldo)}</td><td></td></tr>");
                foreach (var l in detalle.MovimientosDeCuenta)
                    html.Append($"<tr><td>{TextosDeCreditos.Fecha(l.ValueDate)}</td><td>{H(DetalleDelProductoElegido.ClaseDeMovimientoDeCuenta(l.Kind) + (l.Description is { } dc ? $" · {dc}" : ""))}</td><td class=\"n\">{(l.Amount < 0 ? V(-l.Amount) : "")}</td><td class=\"n\">{(l.Amount > 0 ? V(l.Amount) : "")}</td><td class=\"n\">{V(l.Balance)}</td><td>{H(detalle.Comprobantes.De(l.Messages).Texto)}</td></tr>");
                break;
            case VistaDelDetalle.Plan or VistaDelDetalle.Extras:
                html.Append("<thead><tr><th class=\"n\">Cuota</th><th>Vence</th><th class=\"n\">Capital</th><th class=\"n\">Interés</th><th class=\"n\">Seguro</th><th class=\"n\">Otros</th><th class=\"n\">Total</th><th class=\"n\">Saldo final</th></tr></thead><tbody>");
                foreach (var q in (detalle.Plan?.Installments ?? []).Where(q => detalle.Ver == VistaDelDetalle.Plan || q.IsExtraordinary))
                    html.Append($"<tr><td class=\"n\">{q.Number}</td><td>{TextosDeCreditos.Fecha(q.DueDate)}</td><td class=\"n\">{V(q.Principal)}</td><td class=\"n\">{V(q.Interest + q.GraceInterest)}</td><td class=\"n\">{V(q.Insurance)}</td><td class=\"n\">{V(q.OtherCharges)}</td><td class=\"n\">{V(q.Total)}</td><td class=\"n\">{V(q.ClosingPrincipal)}</td></tr>");
                break;
            case VistaDelDetalle.Pendientes or VistaDelDetalle.Anticipadas when !p.EsCredito:
                html.Append("<thead><tr><th>Período</th><th>Vence</th><th>Estado</th><th class=\"n\">Valor cuota</th><th class=\"n\">Pagado</th><th class=\"n\">Debe</th></tr></thead><tbody>");
                foreach (var q in detalle.CuotasDeCuentaVisibles)
                    html.Append($"<tr><td>{H(q.Period)}</td><td>{TextosDeCreditos.Fecha(q.DueDate)}</td><td>{H(DetalleDelProductoElegido.EstadoDeCuotaDeCuenta(q.Status))}</td><td class=\"n\">{V(q.Amount)}</td><td class=\"n\">{V(q.Paid)}</td><td class=\"n\">{V(q.Pending)}</td></tr>");
                break;
            default:
                html.Append("<thead><tr><th class=\"n\">Cuota</th><th>Vence</th><th>Estado</th><th class=\"n\">Capital</th><th class=\"n\">Interés corriente</th><th class=\"n\">Interés de mora</th><th class=\"n\">Seguro</th><th class=\"n\">Otros</th><th class=\"n\">Valor cuota</th><th class=\"n\">Debe</th></tr></thead><tbody>");
                var estados = detalle.Ver == VistaDelDetalle.Anticipadas ? new[] { "Covered" } : ["Upcoming", "PastDue"];
                foreach (var q in (detalle.CuotasDelCredito?.Installments ?? []).Where(q => estados.Contains(q.Status)))
                {
                    var r = RubrosDeCuota.De(q, detalle.Ver == VistaDelDetalle.Pendientes);
                    html.Append($"<tr><td class=\"n\">{q.Number}</td><td>{TextosDeCreditos.Fecha(q.DueDate)}</td><td>{H(TextosDeCreditos.EstadoDeCuota(q.Status))}</td><td class=\"n\">{V(r.Capital)}</td><td class=\"n\">{V(r.Corriente)}</td><td class=\"n\">{V(r.Mora)}</td><td class=\"n\">{V(r.Seguro)}</td><td class=\"n\">{V(r.Administracion + r.Otros)}</td><td class=\"n\">{V(q.Total)}</td><td class=\"n\">{V(RubrosDeCuota.Debe(q))}</td></tr>");
                }
                break;
        }
        html.Append("</tbody></table>");
        return Documento(html.ToString());
    }

    /// <summary>Cuánto paga para cancelar en la fecha simulada.</summary>
    public static string Simulacion(EstadoDeCuentaDeLaPersonaDto e, SimulacionDeCancelacionDto s, bool decimales)
    {
        string V(decimal? valor) => FormatoDelEstadoDeCuenta.Valor(valor, decimales);
        var html = new StringBuilder(Encabezado(e, $"Simulación de cancelación al {TextosDeCreditos.Fecha(s.Fecha)}"));
        // 2026-11-16 (feature 024, fase 2): la administración, aparte, si algún crédito la debe.
        var conAdministracion = s.Creditos.Any(c => c.Administracion != 0m);
        html.Append("<table><thead><tr><th>Crédito</th><th>Producto</th><th class=\"n\">Capital</th><th class=\"n\">Interés corriente</th><th class=\"n\">Interés de mora</th><th class=\"n\">Seguro</th>");
        if (conAdministracion) html.Append("<th class=\"n\">Administración</th>");
        html.Append("<th class=\"n\">Otros</th><th class=\"n\">Anticipo</th><th class=\"n\">Total</th></tr></thead><tbody>");
        foreach (var c in s.Creditos)
            html.Append($"<tr><td>{H(c.Numero)}</td><td>{H(c.Linea)}</td><td class=\"n\">{V(c.Capital)}</td><td class=\"n\">{V(c.InteresCorriente)}</td><td class=\"n\">{V(c.InteresDeMora)}</td><td class=\"n\">{V(c.Seguro)}</td>{(conAdministracion ? $"<td class=\"n\">{V(c.Administracion)}</td>" : "")}<td class=\"n\">{V(c.Otros)}</td><td class=\"n\">{V(c.Anticipo)}</td><td class=\"n\"><b>{V(c.Total)}</b></td></tr>");
        html.Append($"</tbody><tfoot><tr><th colspan=\"{(conAdministracion ? 9 : 8)}\">Total para cancelar</th><th class=\"n\">{V(s.Total)}</th></tr></tfoot></table>");
        html.Append($"<p class=\"nota\">{H(s.CobraCuotaCompleta ? "Incluye el interés completo de la cuota en curso." : "Incluye el interés causado hasta la fecha de pago.")} Valor proyectado: puede cambiar con los pagos, la mora o la tasa que se registren antes de esa fecha.</p>");
        return Documento(html.ToString());
    }

    private static string H(string? texto) => System.Net.WebUtility.HtmlEncode(texto ?? "");

    /// <summary>El encabezado impreso: el membrete de la cooperativa (logotipo, nombre y NIT) y los datos de la persona.</summary>
    private static string Encabezado(EstadoDeCuentaDeLaPersonaDto e, string titulo)
    {
        var html = new StringBuilder("<header class=\"membrete\">");
        if (e.Membrete?.LogoDataUri is { Length: > 0 } logo) html.Append($"<img src=\"{H(logo)}\" alt=\"\" />");
        html.Append("<div class=\"entidad\">");
        if (e.Membrete is { } m)
        {
            html.Append($"<strong>{H(m.Cooperativa)}</strong>");
            if (!string.IsNullOrWhiteSpace(m.Nit)) html.Append($"<span>NIT {H(m.Nit)}</span>");
        }
        html.Append($"</div><div class=\"titulo\"><h1>{H(titulo)}</h1><span>Corte al {TextosDeCreditos.Fecha(e.Fecha)} · generado el {DateTime.Now:dd/MM/yyyy HH:mm}</span></div></header>");
        var p = e.Persona;
        html.Append($"<section class=\"persona\"><b>{H(p.Nombre)}</b><span>Documento {H(p.Documento)}</span><span>{(p.EsAsociado ? "Asociado" : "No asociado")}</span>");
        if (!string.IsNullOrWhiteSpace(p.Celular)) html.Append($"<span>Celular {H(p.Celular)}</span>");
        if (!string.IsNullOrWhiteSpace(p.Correo)) html.Append($"<span>{H(p.Correo)}</span>");
        html.Append("</section>");
        return html.ToString();
    }

    private static string Documento(string cuerpo) =>
        "<!doctype html><html><head><meta charset=\"utf-8\"><title>Estado de cuenta</title><style>"
        + "@page{size:letter;margin:12mm}body{font-family:'Segoe UI',Arial,sans-serif;font-size:10px;color:#1f1a24;margin:0}"
        + ".membrete{display:flex;align-items:center;gap:12px;border-bottom:2px solid #4a1c63;padding-bottom:6px;margin-bottom:8px}"
        + ".membrete img{max-height:48px;max-width:110px}.membrete .entidad{display:flex;flex-direction:column;flex:1}.membrete .entidad strong{font-size:13px}"
        + ".membrete .titulo{text-align:right}.membrete h1{font-size:15px;margin:0;color:#4a1c63;text-transform:uppercase;letter-spacing:.5px}"
        + ".persona{display:flex;flex-wrap:wrap;gap:4px 14px;background:#f5f0f8;border-radius:6px;padding:6px 8px;margin-bottom:8px}.persona b{font-size:12px}"
        + ".kpis{display:grid;grid-template-columns:repeat(4,1fr);gap:6px;margin-bottom:8px}.kpi{border:1px solid #d9cce3;border-radius:6px;padding:4px 6px;display:flex;flex-direction:column}"
        + ".kpi span{font-size:9px;color:#6b5a78}.kpi b{font-size:12px}"
        + "h2{font-size:12px;color:#4a1c63;margin:10px 0 4px}table{border-collapse:collapse;width:100%;margin-top:4px}"
        + "th,td{border-bottom:1px solid #e3d9ea;padding:3px 5px;text-align:left}th{background:#ede4f3;color:#3a1450;font-weight:600}"
        + "tfoot th{background:#f5f0f8}.n{text-align:right;white-space:nowrap}table.resumen{width:50%}.nota{color:#6b5a78;font-size:9px}"
        + ".texto-final{white-space:pre-wrap;overflow-wrap:anywhere;border-left:3px solid #4a1c63;background:#f5f0f8;padding:6px 10px;margin-top:12px;font-size:11px}"
        + "</style></head><body>" + cuerpo + "</body></html>";
}
