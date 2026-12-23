namespace IngenIA365ERP.Application.Common.Integration.Payroll;

/// <summary>El salario mínimo y el auxilio de transporte que Nómina tiene registrados, para quien proyecta fuera de ella (feature 042). La UVT no: ésa es de <c>IValorUvt</c>.</summary>
public interface IParametrosLegalesPorAnio
{
    /// <summary>Lo que rige al terminar el año anterior y lo que empieza en <paramref name="anio"/>. Una vigencia vieja que sigue rigiendo no se da por la del año.</summary>
    Task<ParametrosLegalesDelAnio> LeerAsync(int anio, CancellationToken ct = default);
}

public sealed record ValorLegalDelAnio(decimal? Anterior, decimal? Nuevo, string? Fuente);
public sealed record ParametrosLegalesDelAnio(ValorLegalDelAnio SalarioMinimo, ValorLegalDelAnio AuxilioDeTransporte);
