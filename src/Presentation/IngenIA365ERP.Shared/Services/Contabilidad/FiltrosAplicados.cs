namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>2026-12-21: los filtros de una consulta contable dichos en palabras, para verlos con el panel plegado. Las fechas van aparte.</summary>
public static class FiltrosAplicados
{
    public static IReadOnlyList<string> Textos(FiltrosDeInformeModelo f, Func<Guid, string?> sucursal, Func<Guid, string?> centro, Func<string, string?> modulo)
    {
        var textos = new List<string>();
        void Si(string? valor, Func<string, string> texto) { if (!string.IsNullOrWhiteSpace(valor)) textos.Add(texto(valor.Trim())); }

        if (f.AccountPublicId is not null) textos.Add($"Rama: {f.AccountTexto ?? "la elegida"}");
        var (desde, hasta) = (f.AccountFrom?.Trim(), f.AccountTo?.Trim());
        if (!string.IsNullOrEmpty(desde) && !string.IsNullOrEmpty(hasta)) textos.Add($"Cuentas {desde} a {hasta}");
        else if (!string.IsNullOrEmpty(desde)) textos.Add($"Cuenta {desde}");
        else if (!string.IsNullOrEmpty(hasta)) textos.Add($"Cuentas hasta {hasta}");
        Si(f.NiifItem, v => $"Rubro NIIF {v}");
        if (f.Person is not null) textos.Add($"Tercero: {f.PersonTexto ?? "el elegido"}");
        Si(f.CrossDocument, v => $"Documento cruce {v.Replace('|', ' ')}");
        if (f.Branch is { } s) textos.Add($"Sucursal: {sucursal(s) ?? "la elegida"}");
        if (f.CostCenter is { } c) textos.Add($"Centro de costo: {centro(c) ?? "el elegido"}");
        Si(f.VoucherType, v => $"Comprobante {v}");
        Si(f.Origin, v => $"Origen: {modulo(v) ?? v}");
        Si(f.User, v => $"Usuario: {v}");
        if (f.Level is { } n) textos.Add($"Nivel {n}");
        if (f.WithThirdParties) textos.Add("Con terceros");
        if (f.OnlyMovement) textos.Add("Sólo cuentas de movimiento");
        if (f.ShowEntries) textos.Add("Movimientos de cada cuenta");
        if (f.OnlyContrary) textos.Add("Sólo saldos contrarios");
        if (f.IncludeZero) textos.Add("Con cuentas en cero");
        if (f.IncludeClosing) textos.Add("Con cierre");
        return textos;
    }

    /// <summary>«Movimientos de cada cuenta» pide una cuenta, un rango, una rama o un rubro: sin eso el panel se queda abierto.</summary>
    public static bool FaltaLaCuenta(FiltrosDeInformeModelo f) => f.ShowEntries && f.AccountPublicId is null
        && string.IsNullOrWhiteSpace(f.AccountFrom) && string.IsNullOrWhiteSpace(f.AccountTo) && string.IsNullOrWhiteSpace(f.NiifItem);
}
