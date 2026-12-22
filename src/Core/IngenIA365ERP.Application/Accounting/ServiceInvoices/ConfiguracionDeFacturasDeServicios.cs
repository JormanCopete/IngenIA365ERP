using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using Microsoft.EntityFrameworkCore;
using P = IngenIA365ERP.Domain.Accounting.ServiceInvoices.ParametrosDeFacturasDeServicios;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>La configuración vigente a una fecha, con las cuentas ya resueltas (nula = sin configurar o ya no sirve). (nuevo)</summary>
public sealed record ConfiguracionVigente(
    ChartOfAccount? PorPagar, ChartOfAccount? Redondeo, ChartOfAccount? IvaDescontable, ChartOfAccount? Anticipos, ChartOfAccount? Descuentos, ChartOfAccount? Cargos,
    ServiceTaxTreatment TratamientoDelIva, decimal Tolerancia, bool CausarAlConfirmar, string TipoDeComprobante, string TipoDeCruce, string? ConceptoDeRetencion)
{
    /// <summary>El prefijo de la resolución del documento soporte; nulo = la única vigente.</summary>
    public string? PrefijoDeSoporte { get; init; }

    public string PrefijoDeNota { get; init; } = string.Empty;
}

/// <summary>El único lector de los parámetros de las facturas de servicios. (nuevo)</summary>
public sealed class ConfiguracionDeFacturasDeServicios(IApplicationDbContext db, ILectorDeParametros parametros)
{
    public async Task<Result<ConfiguracionVigente>> LeerAsync(DateOnly fecha, CancellationToken ct)
    {
        var codigos = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var clave in P.Cuentas)
        {
            var leida = await TextoAsync(clave, fecha, ct);
            if (leida.IsFailure) return Result.Failure<ConfiguracionVigente>(leida.Error);
            if (leida.Value is { } codigo) codigos[clave] = codigo;
        }
        var tratamiento = await TextoAsync(P.TratamientoDelIva, fecha, ct);
        var tolerancia = await parametros.LeerComoAsync<decimal>(P.Modulo, P.ToleranciaDeRedondeo, fecha, ct: ct);
        var causar = await parametros.LeerComoAsync<bool>(P.Modulo, P.CausarAlConfirmar, fecha, ct: ct);
        var comprobante = await TextoAsync(P.TipoDeComprobante, fecha, ct);
        var cruce = await TextoAsync(P.TipoDeDocumentoCruce, fecha, ct);
        var concepto = await TextoAsync(P.ConceptoDeRetencion, fecha, ct);
        var soporte = await TextoAsync(P.PrefijoDelDocumentoSoporte, fecha, ct);
        var nota = await TextoAsync(P.PrefijoDeLaNotaDeAjuste, fecha, ct);
        foreach (var leido in new Result[] { tratamiento, tolerancia, causar, comprobante, cruce, concepto, soporte, nota })
            if (leido.IsFailure) return Result.Failure<ConfiguracionVigente>(leido.Error);

        var buscados = codigos.Values.Distinct().ToList();
        var cuentas = buscados.Count == 0 ? [] : await db.ChartOfAccounts.AsNoTracking()
            .Where(c => buscados.Contains(c.Code) && c.IsMovement && c.IsActive).ToDictionaryAsync(c => c.Code, StringComparer.Ordinal, ct);
        ChartOfAccount? Cuenta(string clave) => codigos.TryGetValue(clave, out var codigo) ? cuentas.GetValueOrDefault(codigo) : null;

        return Result.Success(new ConfiguracionVigente(Cuenta(P.CuentaPorPagar), Cuenta(P.CuentaDeRedondeo), Cuenta(P.CuentaDeIvaDescontable), Cuenta(P.CuentaDeAnticipos),
            Cuenta(P.CuentaDeDescuentos), Cuenta(P.CuentaDeCargos),
            tratamiento.Value == P.Descontable ? ServiceTaxTreatment.Deductible : ServiceTaxTreatment.AddedToExpense,
            tolerancia.Value, causar.Value, comprobante.Value!.ToUpperInvariant(), cruce.Value!.ToUpperInvariant(), concepto.Value)
        {
            PrefijoDeSoporte = soporte.Value?.ToUpperInvariant(),
            PrefijoDeNota = nota.Value!.ToUpperInvariant(),
        });
    }

    private async Task<Result<string?>> TextoAsync(string clave, DateOnly fecha, CancellationToken ct)
    {
        var r = await parametros.LeerComoAsync<string>(P.Modulo, clave, fecha, ct: ct);
        return r.IsFailure ? r : Result.Success(string.IsNullOrWhiteSpace(r.Value) ? null : r.Value.Trim());
    }
}

/// <summary>
/// El alta de una vigencia de estas claves (feature 039): una cuenta tiene que existir, recibir movimiento y estar activa; el tipo de comprobante,
/// ser de uso manual y activo; el tipo de cruce y el concepto, existir. Sin esto el error aparecería al confirmar una factura. (nuevo)
/// </summary>
public sealed class ReglasDeParametrosDeFacturasDeServicios(IApplicationDbContext db, ElectronicInvoicing.Numeracion.PrefijosDeLosModulos? prefijos = null) : IReglasDeParametrosDeModulo
{
    public string Modulo => P.Modulo;

    public async Task<Result<DecisionDeReglasDeParametro>> EvaluarAsync(AltaDeParametro alta, CancellationToken ct)
    {
        var valor = alta.Valor.Trim();
        if (valor.Length == 0) return Result.Success(DecisionDeReglasDeParametro.Adelante);
        var clave = alta.Definicion.Clave;
        Error? falla = null;
        if (P.Cuentas.Contains(clave))
        {
            if (!await db.ChartOfAccounts.AsNoTracking().AnyAsync(c => c.Code == valor && c.IsMovement && c.IsActive, ct))
                falla = ErroresDeFacturaDeServicios.ParameterAccountInvalid(valor);
        }
        else if (clave == P.TipoDeComprobante)
        {
            if (!await db.VoucherTypes.AsNoTracking().AnyAsync(v => v.Code == valor && v.IsActive && v.Usage == VoucherUsage.Manual, ct))
                falla = ErroresDeFacturaDeServicios.ParameterCodeUnknown("un tipo de comprobante de uso manual y activo con código", valor);
        }
        else if (clave == P.TipoDeDocumentoCruce)
        {
            if (!await db.CrossDocumentTypes.AsNoTracking().AnyAsync(t => t.Code == valor, ct))
                falla = ErroresDeFacturaDeServicios.ParameterCodeUnknown("el tipo de documento cruce", valor);
        }
        else if (clave == P.ConceptoDeRetencion && !await db.WithholdingConcepts.AsNoTracking().AnyAsync(c => c.Code == valor && c.IsActive, ct))
        {
            falla = ErroresDeFacturaDeServicios.ParameterCodeUnknown("el concepto de retención", valor);
        }
        else if (clave == P.PrefijoDelDocumentoSoporte)
        {
            var prefijo = valor.ToUpperInvariant();
            if (!await db.DianNumberingResolutions.AsNoTracking().AnyAsync(r => r.Prefix == prefijo && r.Kind == ResolutionKind.SupportDocument && r.IsActive, ct))
                falla = ErroresDeFacturaDeServicios.ParameterCodeUnknown("una resolución activa de documento soporte con prefijo", prefijo);
        }
        else if (clave == P.PrefijoDeLaNotaDeAjuste && prefijos is not null)
        {
            falla = await prefijos.OcupadoPorOtroAsync(valor.ToUpperInvariant(), P.Modulo, ct);
        }
        return falla is null ? Result.Success(DecisionDeReglasDeParametro.Adelante) : Result.Failure<DecisionDeReglasDeParametro>(falla);
    }
}
