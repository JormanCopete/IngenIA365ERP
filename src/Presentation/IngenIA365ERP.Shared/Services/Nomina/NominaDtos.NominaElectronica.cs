namespace IngenIA365ERP.Shared.Services.Nomina;

// Feature 010 (US6): la nómina electrónica por IngenIA Conecta (contracts/api.md §8.0). Los enums viajan como número.

/// <summary>Qué puede hacerse con el empleado en el mes (<c>ElectronicPayrollRowState</c>); lo decide la API.</summary>
public enum EstadoDeNominaElectronica
{
    Bloqueado = 0, PorGenerar = 1, Generado = 2, Desactualizado = 3, EnProceso = 4, Aceptado = 5, Rechazado = 6, PorAjustar = 7, Detenido = 8,
}

public sealed record AvisoDeNominaElectronicaDto(string Severity, string Code, string Message)
{
    public bool Bloquea => Severity == "Blocking";
}

public sealed record CorridaDeNominaElectronicaDto(Guid RunPublicId, string Kind, int Version, string Label, DateOnly PaidOn, decimal Earnings, decimal Deductions, decimal NetPay);

public sealed record FilaDeNominaElectronicaDto(
    Guid EmployeePublicId, string EmployeeName, string Document, EstadoDeNominaElectronica State,
    decimal TotalAccrued, decimal TotalDeductions, decimal TotalNet, decimal RoundingDifference,
    IReadOnlyList<CorridaDeNominaElectronicaDto> Sources, IReadOnlyList<AvisoDeNominaElectronicaDto> Issues,
    Guid? DocumentPublicId, short? DocumentType, int? NoteType, string? Number, string? Cune)
{
    public string Estado => State switch
    {
        EstadoDeNominaElectronica.Bloqueado => "Con datos por corregir",
        EstadoDeNominaElectronica.PorGenerar => "Por generar",
        EstadoDeNominaElectronica.Generado => "Generado, sin transmitir",
        EstadoDeNominaElectronica.Desactualizado => "La nómina cambió: genere de nuevo",
        EstadoDeNominaElectronica.EnProceso => "En proceso",
        EstadoDeNominaElectronica.Aceptado => "Aceptado por la DIAN",
        EstadoDeNominaElectronica.Rechazado => "Rechazado",
        EstadoDeNominaElectronica.PorAjustar => "Aceptado; necesita nota de ajuste",
        EstadoDeNominaElectronica.Detenido => "Detenido: hay que reintentar",
        _ => State.ToString(),
    };

    public string Documento => NoteType switch { 1 => "Nota que reemplaza", 2 => "Nota que elimina", _ => DocumentPublicId is null ? "" : "Nómina" };

    public string Observacion => string.Join(" ", Issues.Select(i => i.Message));
}

public sealed record SinPagoDeNominaElectronicaDto(Guid EmployeePublicId, string EmployeeName, string Label);

public sealed record MesDeNominaElectronicaDto(
    short Year, byte Month, string Environment, bool Enabled, IReadOnlyList<string> MissingSettings, DateOnly? Deadline, bool MonthFinished,
    IReadOnlyList<FilaDeNominaElectronicaDto> Rows, IReadOnlyList<SinPagoDeNominaElectronicaDto> Unpaid)
{
    public bool EsProduccion => Environment == "Production";
}

public sealed record GeneradoDeNominaElectronicaDto(int Created, int Refreshed, int Unchanged, int InProcess, int NeedAdjustment, int Discarded, IReadOnlyList<BloqueadoDeNominaElectronicaDto> Blocked)
{
    public string Resumen
    {
        get
        {
            var partes = new List<string>();
            void Mas(int n, string texto) { if (n > 0) partes.Add($"{n} {texto}"); }
            Mas(Created, "nuevos"); Mas(Refreshed, "rehechos"); Mas(Unchanged, "sin cambios"); Mas(InProcess, "en proceso");
            Mas(NeedAdjustment, "por ajustar con nota"); Mas(Discarded, "retirados"); Mas(Blocked.Count, "con datos por corregir");
            return partes.Count == 0 ? "No había nada que generar." : $"Documentos: {string.Join(", ", partes)}.";
        }
    }
}

public sealed record BloqueadoDeNominaElectronicaDto(Guid EmployeePublicId, string EmployeeName, IReadOnlyList<AvisoDeNominaElectronicaDto> Issues);

public sealed record EnColaDeNominaElectronicaDto(int Queued, IReadOnlyList<FueraDeColaDeNominaElectronicaDto> NotQueued);

public sealed record FueraDeColaDeNominaElectronicaDto(Guid DocumentPublicId, string Reason);

public sealed record NotaDeNominaElectronicaDto(Guid DocumentPublicId, int NoteType);

public sealed record RenglonDeNominaElectronicaDto(bool Earning, string Name, decimal Amount)
{
    public decimal? Devengo => Earning ? Amount : null;
    public decimal? Deduccion => Earning ? null : Amount;
}

public sealed record IntentoDeNominaElectronicaDto(int Attempt, int Operation, DateTime RequestedAt, string RequestedBy, int Outcome, int? HttpStatus, string? Message)
{
    public DateTime Fecha => DateTime.SpecifyKind(RequestedAt, DateTimeKind.Utc).ToLocalTime();
    public string Accion => Operation == 1 ? "Entrega" : "Consulta";
    public string Resultado => Outcome switch { 1 => "Aceptado", 2 => "Rechazado", 3 => "En proceso", 4 => "Sin respuesta", _ => "No recibido" };
}

public sealed record DocumentoDeNominaElectronicaDto(
    Guid PublicId, string Environment, short DocumentType, int? NoteType, string? AdjustsNumber, int Version, string? Number, string? Cune, string? QrUrl,
    DateOnly IssueDate, DateTime? AcceptedAt, string? DianStatusCode, string? DianStatusDescription, int AttemptCount, DateTime? NextAttemptAt,
    IReadOnlyList<RenglonDeNominaElectronicaDto> Lines, bool HasXml, bool HasResponse, bool HasPdf, IReadOnlyList<IntentoDeNominaElectronicaDto> Transmissions);

/// <summary>1 producción, 2 pruebas (<c>DianEnvironment</c>).</summary>
public sealed record HabilitacionDeNominaElectronicaDto(
    int Environment, Guid? ConectaTenantId, string? ServiceEndpointKey, string? PayrollPrefix, string? AdjustmentPrefix, string? WorkDisabilityTypeCode,
    string? WorkplaceMunicipalityCode, string? WorkplaceAddress, bool IsEnabled, DateTime? EnabledAt, string? EnabledBy, IReadOnlyList<string> Missing, IReadOnlyList<string> TestingEndpoints, IReadOnlyList<string> ProductionEndpoints);

public sealed record GuardarHabilitacionRequest(
    int Environment, Guid? ConectaTenantId, string? ServiceEndpointKey, string? PayrollPrefix, string? AdjustmentPrefix, string? WorkDisabilityTypeCode,
    string? WorkplaceMunicipalityCode, string? WorkplaceAddress);

public sealed record RevisionDelServicioDto(bool Ok, string Summary, IReadOnlyList<string> Problems);

/// <summary>El archivo de un documento, como lo nombra la ruta de descarga.</summary>
public enum ArchivoDeNominaElectronica
{
    SignedXml = 1, DianResponse = 2, Pdf = 3,
}
