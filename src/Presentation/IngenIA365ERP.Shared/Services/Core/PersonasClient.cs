using System.Net.Http.Headers;
using System.Net.Http.Json;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Core;

/// <summary>
/// Cliente tipado del maestro de personas (feature 008), con el mismo patrón que
/// <see cref="Nomina.NominaClient"/>: adjunta el token desde <see cref="CentralAuthClient"/> y
/// devuelve <see cref="InvitationApiResult{T}"/> con el código de error del envelope, que es
/// lo que las pantallas miran para ofrecer «Usar esa persona» o «Restaurar persona».
/// Lo usan Personas, Empleados y Asociados: una sola forma de hablar con la API de personas.
/// </summary>
public sealed class PersonasClient(HttpClient http, CentralAuthClient auth)
{
    public Task<InvitationApiResult<PersonaDto>> ObtenerAsync(Guid publicId, CancellationToken ct = default) =>
        EnviarAsync<PersonaDto>(HttpMethod.Get, $"/api/core/people/{publicId}", null, ct);

    public Task<InvitationApiResult<Guid>> CrearAsync(PersonaEntradaDto persona, CancellationToken ct = default) =>
        EnviarAsync<Guid>(HttpMethod.Post, "/api/core/people", persona, ct);

    /// <summary>
    /// La política de tratamiento de datos vigente (feature 012, T175), o nulo si la cooperativa no tiene una publicada
    /// (404). Otro fallo vuelve como resultado fallido.
    /// </summary>
    public async Task<InvitationApiResult<PoliticaDeDatosVigenteDto?>> PoliticaDeDatosVigenteAsync(CancellationToken ct = default)
    {
        var r = await EnviarAsync<PoliticaDeDatosVigenteDto>(HttpMethod.Get, "/api/compliance/habeas-data/policies/current", null, ct);
        if (r.IsSuccess) return InvitationApiResult<PoliticaDeDatosVigenteDto?>.Success(r.Value);
        return r.StatusCode == 404
            ? InvitationApiResult<PoliticaDeDatosVigenteDto?>.Success(null)
            : InvitationApiResult<PoliticaDeDatosVigenteDto?>.Failure(r.ErrorCode ?? "Generic.Failure", r.ErrorMessage ?? "No se pudo leer la política de datos.", r.StatusCode ?? 0);
    }

    public Task<InvitationApiResult<EmptyResponse>> ActualizarAsync(Guid publicId, PersonaEntradaDto persona, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Put, $"/api/core/people/{publicId}", persona, ct);

    /// <summary>
    /// Busca por documento, nombre, razón social o código heredado. <paramref name="rol"/>
    /// filtra por bandera: associate, employee, salesperson, customer, supplier, advisor,
    /// thirdparty. Nunca devuelve eliminadas.
    /// </summary>
    public Task<InvitationApiResult<IReadOnlyList<PersonaBusquedaDto>>> BuscarAsync(string termino, string? rol = null, CancellationToken ct = default)
    {
        var url = $"/api/core/people/search?q={Uri.EscapeDataString(termino)}";
        if (!string.IsNullOrWhiteSpace(rol)) url += $"&rol={Uri.EscapeDataString(rol)}";
        return EnviarAsync<IReadOnlyList<PersonaBusquedaDto>>(HttpMethod.Get, url, null, ct);
    }

    /// <summary>
    /// Feature 022 (T014): las personas recientes del equipo por su PublicId (hasta 20), en ese orden; las eliminadas o
    /// las que no tienen el <paramref name="rol"/> no vuelven. <c>GET /api/core/people/search?ids=a,b,c&amp;rol=</c>.
    /// </summary>
    public Task<InvitationApiResult<IReadOnlyList<PersonaBusquedaDto>>> RecientesAsync(IReadOnlyList<Guid> ids, string? rol = null, CancellationToken ct = default)
    {
        var url = $"/api/core/people/search?ids={string.Join(',', ids.Take(20))}";
        if (!string.IsNullOrWhiteSpace(rol)) url += $"&rol={Uri.EscapeDataString(rol)}";
        return EnviarAsync<IReadOnlyList<PersonaBusquedaDto>>(HttpMethod.Get, url, null, ct);
    }

    /// <summary>La persona dueña de un documento, eliminadas incluidas; 404 si nadie lo tiene.</summary>
    public Task<InvitationApiResult<PersonaPorDocumentoDto>> PorDocumentoAsync(string taxId, CancellationToken ct = default) =>
        PorDocumentoAsync(taxId, tipo: null, ct);

    /// <summary>
    /// La persona dueña de un tipo y un número (feature 017: CC 123456 y CE 123456 son dos personas). Con el tipo la búsqueda es exacta;
    /// sin él y con varias el servidor responde 409 <c>Person.DocumentAmbiguous</c>. El diálogo de persona siempre lo manda (2026-11-16).
    /// </summary>
    public Task<InvitationApiResult<PersonaPorDocumentoDto>> PorDocumentoAsync(string taxId, string? tipo, CancellationToken ct = default) =>
        EnviarAsync<PersonaPorDocumentoDto>(HttpMethod.Get,
            $"/api/core/people/by-document?taxId={Uri.EscapeDataString(taxId)}"
            + (string.IsNullOrWhiteSpace(tipo) ? "" : $"&type={Uri.EscapeDataString(tipo.Trim())}"), null, ct);

    /// <summary>Reactiva una persona eliminada (misma fila). Exige el permiso de eliminar personas.</summary>
    public Task<InvitationApiResult<EmptyResponse>> RestaurarAsync(Guid publicId, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Post, $"/api/core/people/{publicId}/restore", null, ct);

    /// <summary>
    /// Las ciudades del desplegable del formulario. Va por el <c>HttpClient</c> «api» (que ya lleva el
    /// bearer) porque el listado viene paginado y <see cref="HttpClientListExtensions.GetListAsync{T}"/>
    /// sabe leer esa forma. Lanza si la API falla: el que llama avisa (Principio IX).
    /// </summary>
    public async Task<IReadOnlyList<OpcionDeCiudad>> ListarCiudadesAsync(CancellationToken ct = default)
    {
        var crudas = await http.GetListAsync<CiudadCruda>("/api/core/cities?PageNumber=1&PageSize=2000", ct);
        return crudas.Select(c => new OpcionDeCiudad(c.PublicId, c.Name, c.DepartmentName)).ToList();
    }

    private sealed record CiudadCruda(Guid PublicId, string Name, string? DepartmentName);

    /// <summary>Persona nueva y empleado en una sola operación: los dos quedan o ninguno.</summary>
    public Task<InvitationApiResult<AltaEmpleadoConPersonaResultado>> RegistrarEmpleadoConPersonaAsync(AltaEmpleadoConPersonaRequest request, CancellationToken ct = default) =>
        EnviarAsync<AltaEmpleadoConPersonaResultado>(HttpMethod.Post, "/api/payroll/employees/with-person", request, ct);

    /// <summary>Persona nueva y asociado en una sola operación: los dos quedan o ninguno.</summary>
    public Task<InvitationApiResult<AltaAsociadoConPersonaResultado>> RegistrarAsociadoConPersonaAsync(AltaAsociadoConPersonaRequest request, CancellationToken ct = default) =>
        EnviarAsync<AltaAsociadoConPersonaResultado>(HttpMethod.Post, "/api/core/associates/with-person", request, ct);

    /// <summary>Feature 029: la ficha de Asociados guarda la afiliación y, si vino, la corrección de la persona en un paso.</summary>
    public Task<InvitationApiResult<EmptyResponse>> ActualizarAsociadoConPersonaAsync(Guid asociado, EdicionAsociadoConPersonaRequest request, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Put, $"/api/core/associates/{asociado}/with-person", request, ct);

    /// <summary>
    /// 2026-12-09: el reingreso de un asociado retirado (<c>POST /api/core/associates/{id}/rejoin</c>, <c>Core.Associates.Rejoin</c>), con la
    /// <c>Idempotency-Key</c> de la operación que abrió el diálogo.
    /// </summary>
    public Task<InvitationApiResult<ReingresoDeAsociadoResultado>> ReingresarAsociadoAsync(Guid asociado, ReingresoDeAsociadoRequest request,
        ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnviarAsync<ReingresoDeAsociadoResultado>(HttpMethod.Post, $"/api/core/associates/{asociado}/rejoin", request, ct, clave);

    /// <summary>Feature 029: afiliar a una persona existente corrigiendo sus datos en el mismo paso.</summary>
    public Task<InvitationApiResult<Guid>> AfiliarPersonaExistenteAsync(AfiliacionConCorreccionRequest request, CancellationToken ct = default) =>
        EnviarAsync<Guid>(HttpMethod.Post, "/api/core/associates/for-person", request, ct);

    /// <summary>Feature 029: la ficha de Empleados guarda los datos laborales y, si vino, la corrección de la persona en un paso.</summary>
    public Task<InvitationApiResult<EmptyResponse>> ActualizarEmpleadoConPersonaAsync(Guid empleado, EdicionEmpleadoConPersonaRequest request, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Put, $"/api/payroll/employees/{empleado}/with-person", request, ct);

    /// <summary>Feature 029: registrar como empleado a una persona existente corrigiendo sus datos en el mismo paso.</summary>
    public Task<InvitationApiResult<Guid>> EmplearPersonaExistenteAsync(EmpleoConCorreccionRequest request, CancellationToken ct = default) =>
        EnviarAsync<Guid>(HttpMethod.Post, "/api/payroll/employees/for-person", request, ct);

    private async Task<InvitationApiResult<T>> EnviarAsync<T>(HttpMethod metodo, string url, object? cuerpo, CancellationToken ct,
        ClaveDeOperacion? clave = null)
    {
        var token = auth.CurrentAccessToken;
        if (token is null)
            return InvitationApiResult<T>.Failure("Identity.NoAccessToken", "Falta el token. Vuelve a iniciar sesión.", 401);

        try
        {
            using var req = new HttpRequestMessage(metodo, url);
            if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
            clave?.Aplicar(req, cuerpo);
            var resp = await http.SendAsync(req, ct);
            return await CentralAuthApi.ParseAsync<T>(resp, ct);
        }
        catch (HttpRequestException ex)
        {
            return InvitationApiResult<T>.NetworkError(ex.Message);
        }
        catch (System.Text.Json.JsonException ex)
        {
            return InvitationApiResult<T>.Failure("Generic.RespuestaInesperada",
                $"El servidor respondió con un formato inesperado: {ex.Message}", 0);
        }
    }
}

/// <summary>El cuerpo del reingreso de un asociado: la fecha, el motivo y la versión de la ficha que se leyó (2026-12-09).</summary>
public sealed record ReingresoDeAsociadoRequest(DateOnly RejoinDate, string Reason, string? Version);

/// <summary>
/// Lo que quedó del reingreso: la fecha, el retiro de Cartera desistido (si había), los bloqueos por retiro levantados y si el asociado tiene una
/// cuenta de aportes viva (2026-12-09).
/// </summary>
public sealed record ReingresoDeAsociadoResultado(
    DateOnly RejoinDate,
    DateOnly? WithdrawalDate,
    string? DesistedWithdrawalNumber,
    int LiftedBlocks,
    bool HasActiveContributionAccount,
    string Version);
