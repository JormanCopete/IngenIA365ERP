using System.Collections.Concurrent;
using IngenIA365ERP.Application.Attachments.Common;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Storage;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Application.ElectronicInvoicing.Catalogs;
using IngenIA365ERP.Domain.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Taxes;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Common.Impresos;

/// <summary>
/// Lo que el encabezado y el pie de la factura y de la tirilla llevan además del documento (2026-12-03, pedido del dueño): el logotipo
/// opcional de la cooperativa, el teléfono, el municipio, la condición tributaria en palabras y quién fabricó el software. (nuevo)
/// </summary>
public sealed record DatosDelMembrete(
    byte[]? Logotipo,
    string? TipoDelLogotipo,
    string? Telefono,
    string? Ciudad,
    string? Departamento,
    string? Correo,
    IReadOnlyList<string> CondicionTributaria,
    string? NombreDelSoftware,
    string? FabricanteDelSoftware,
    string? NitDelFabricante)
{
    public static readonly DatosDelMembrete Vacio = new(null, null, null, null, null, null, [], null, null, null);

    /// <summary>El logotipo como <c>data:{tipo};base64,…</c> para el HTML de la tirilla; nulo sin logotipo.</summary>
    public string? LogotipoDataUri => Logotipo is { Length: > 0 } bytes
        ? $"data:{(string.IsNullOrWhiteSpace(TipoDelLogotipo) ? "image/png" : TipoDelLogotipo)};base64,{Convert.ToBase64String(bytes)}"
        : null;

    /// <summary>«Software X · Fabricante Y NIT Z», o nulo si no hay ninguno de los tres.</summary>
    public string? PieDelSoftware => MembreteDeImpresos.PieDelSoftware(NombreDelSoftware, FabricanteDelSoftware, NitDelFabricante);

    /// <summary>«Municipio - Departamento», o lo que haya.</summary>
    public string? Municipio => string.Join(" - ", new[] { Ciudad, Departamento }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } m ? m : null;
}

/// <summary>
/// Lee <see cref="DatosDelMembrete"/> en un solo sitio para la representación gráfica (carta y tirilla en PDF) y la tirilla HTML del POS. Sólo
/// lee: un dato que falta, o un logotipo que no se puede leer, no impide imprimir. El logotipo es el último adjunto disponible de
/// <see cref="AdjuntosDeModulo.LogotipoDeImpresos"/>; sus bytes se guardan en memoria por su <c>PublicId</c> (único entre cooperativas), así la
/// tirilla de cada venta no vuelve a bajarlo del almacén. (nuevo)
/// </summary>
public sealed class MembreteDeImpresos(IApplicationDbContext db, ILectorDeParametros? parametros = null, IBlobStore? store = null,
    IAttachmentCipher? cifrado = null)
{
    /// <summary>Más que esto no se guarda en memoria (cada cooperativa tiene un logotipo vigente).</summary>
    private const int LogotiposEnMemoria = 256;

    private static readonly ConcurrentDictionary<Guid, (string Tipo, byte[] Bytes)> Logotipos = new();

    /// <summary>Todo el membrete a la fecha del documento. <paramref name="condicionDelCanonico"/>: la del emisor ya sellada en el documento.</summary>
    public async Task<DatosDelMembrete> LeerAsync(DateOnly fecha, CancellationToken ct, IReadOnlyList<string>? condicionDelCanonico = null)
    {
        var empresa = await db.Companies.AsNoTracking().Where(c => !c.IsDeleted).OrderBy(c => c.Id)
            .Select(c => new { c.Phone, c.City, c.Department }).FirstOrDefaultAsync(ct);
        var configuracion = await db.ElectronicEmissionSettings.AsNoTracking()
            .Where(s => s.IsEnabled && s.ValidFrom <= fecha && (s.ValidTo == null || s.ValidTo >= fecha))
            .OrderByDescending(s => s.ValidFrom).Select(s => new { s.IssuerMunicipalityDaneCode, s.IssuerEmail }).FirstOrDefaultAsync(ct);

        string? ciudad = empresa?.City, departamento = empresa?.Department;
        if (configuracion?.IssuerMunicipalityDaneCode is { Length: > 0 } dane)
        {
            var municipio = await db.Cities.AsNoTracking().Where(c => c.DaneCode == dane.Trim()).OrderBy(c => c.Name)
                .Select(c => new { c.Name, Departamento = c.Department.Name }).FirstOrDefaultAsync(ct);
            if (municipio is not null) (ciudad, departamento) = (municipio.Name, municipio.Departamento);
        }

        var logotipo = await LogotipoAsync(ct);
        var condicion = condicionDelCanonico ?? await CondicionTributariaAsync(fecha, ct);
        return new DatosDelMembrete(logotipo?.Bytes, logotipo?.Tipo, Limpio(empresa?.Phone), Limpio(ciudad), Limpio(departamento),
            Limpio(configuracion?.IssuerEmail), condicion,
            await TextoAsync(ParametrosDeFacturacionElectronica.NombreDelSoftware, fecha, ct),
            await TextoAsync(ParametrosDeFacturacionElectronica.FabricanteDelSoftware, fecha, ct),
            await TextoAsync(ParametrosDeFacturacionElectronica.NitDelFabricante, fecha, ct));
    }

    /// <summary>El logotipo vigente de los impresos, o nulo.</summary>
    public async Task<(string Tipo, byte[] Bytes)?> LogotipoAsync(CancellationToken ct)
    {
        var vigente = await db.Attachments.AsNoTracking()
            .Where(a => a.OwnerEntityType == AdjuntosDeModulo.LogotipoDeImpresos && a.Status == EstadoDeAdjunto.Available && !a.IsDeleted)
            .OrderByDescending(a => a.Id).Select(a => (Guid?)a.PublicId).FirstOrDefaultAsync(ct);
        if (vigente is not { } id) return null;
        if (Logotipos.TryGetValue(id, out var guardado)) return guardado;
        if (store is null) return null;
        try
        {
            var leido = await ContenidoDeAdjunto.LeerAsync(db, store, cifrado, id, ct);
            if (leido is null) return null;
            var imagen = (leido.ContentType, leido.Bytes);
            if (Logotipos.Count >= LogotiposEnMemoria) Logotipos.Clear();
            Logotipos[id] = imagen;
            return imagen;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return null; // Un logotipo que no se lee no impide imprimir.
        }
    }

    /// <summary>La condición tributaria del emisor a la fecha, de los parámetros <c>TAX</c>.</summary>
    public async Task<IReadOnlyList<string>> CondicionTributariaAsync(DateOnly fecha, CancellationToken ct)
    {
        if (parametros is null) return [];
        return CondicionTributaria(
            await SiNoAsync(ParametrosTributarios.ResponsableIva, fecha, ct),
            await SiNoAsync(ParametrosTributarios.GranContribuyente, fecha, ct),
            await SiNoAsync(ParametrosTributarios.Autorretenedor, fecha, ct),
            await SiNoAsync(ParametrosTributarios.AgenteRetencionIva, fecha, ct));
    }

    /// <summary>La condición tributaria en palabras, como la piden los compradores: IVA, gran contribuyente, autorretenedor y agente de retención.</summary>
    public static IReadOnlyList<string> CondicionTributaria(bool responsableDeIva, bool granContribuyente, bool autorretenedor, bool agenteDeRetencionIva)
    {
        var lineas = new List<string>
        {
            responsableDeIva ? "Responsable de IVA" : "No responsable de IVA",
            (granContribuyente ? "Somos grandes contribuyentes" : "No somos grandes contribuyentes")
            + " - " + (autorretenedor ? "Somos autorretenedores" : "No somos autorretenedores"),
        };
        if (agenteDeRetencionIva) lineas.Add("Agente de retención de IVA");
        return lineas;
    }

    /// <summary>La condición tributaria tal como quedó sellada en el emisor del documento electrónico (sus responsabilidades y su esquema).</summary>
    public static IReadOnlyList<string> CondicionTributaria(ParteCanonica emisor, DateOnly fecha, CatalogoDian? catalogo = null)
    {
        ArgumentNullException.ThrowIfNull(emisor);
        catalogo ??= CatalogoDian.Embebido;
        bool Tiene(bool gran, bool autor, bool agente) =>
            catalogo.ResponsabilidadesDe(new MarcasTributarias(gran, autor, agente, false), fecha) is [var codigo] && emisor.Responsibilities.Contains(codigo);
        var responsable = !string.IsNullOrWhiteSpace(emisor.TaxSchemeCode) && emisor.TaxSchemeCode == catalogo.EsquemaTributarioDe(true, fecha);
        return CondicionTributaria(responsable, Tiene(true, false, false), Tiene(false, true, false), Tiene(false, false, true));
    }

    /// <summary>«Software X · Fabricante Y NIT Z», o nulo si no hay ninguno de los tres.</summary>
    public static string? PieDelSoftware(string? software, string? fabricante, string? nit)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(software)) partes.Add($"Software {software.Trim()}");
        if (!string.IsNullOrWhiteSpace(fabricante))
            partes.Add($"Fabricante y proveedor tecnológico: {fabricante.Trim()}{(string.IsNullOrWhiteSpace(nit) ? string.Empty : $" NIT {nit.Trim()}")}");
        else if (!string.IsNullOrWhiteSpace(nit)) partes.Add($"Fabricante NIT {nit.Trim()}");
        return partes.Count == 0 ? null : string.Join(" · ", partes);
    }

    private async Task<bool> SiNoAsync(string clave, DateOnly fecha, CancellationToken ct)
    {
        var r = await parametros!.LeerComoAsync<bool>(ParametrosTributarios.Modulo, clave, fecha, ct: ct);
        return r.IsSuccess && r.Value;
    }

    private async Task<string?> TextoAsync(string clave, DateOnly fecha, CancellationToken ct)
    {
        if (parametros is null) return null;
        var r = await parametros.LeerComoAsync<string>(ParametrosDeFacturacionElectronica.Modulo, clave, fecha, ct: ct);
        return r.IsSuccess ? Limpio(r.Value) : null;
    }

    private static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
