using IngenIA365ERP.Application.Channel.Service;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Entities.Channel;
using IngenIA365ERP.Domain.Enums.Channel;
using IngenIA365ERP.Domain.Platform;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Channel.Options;

// Feature 039 (M1; US2; FR-013 a FR-021): qué opciones de Cuenta365 ve el asociado de una empresa. Tres capas: disponible (la plataforma)
// → encendida (la empresa) → cumple sus requisitos (el sistema). El resultado se arma aquí y en ningún otro sitio: el canal recibe la
// lista ya resuelta y sólo la hace cumplir.

/// <summary>Una opción con todo lo que decide si se ve.</summary>
/// <param name="Falta">Lo que le falta para funcionar, en palabras de quien la administra; nulo si está completa.</param>
public sealed record OpcionResuelta(
    string Codigo,
    Guid? PublicId,
    ChannelOptionKind Tipo,
    string Nombre,
    string? NombrePropio,
    string Icono,
    string? Descripcion,
    string? Url,
    string? Contenido,
    bool Encendida,
    bool AccesoRapido,
    bool Disponible,
    string? Falta)
{
    /// <summary>¿La ve el asociado?</summary>
    public bool SeVe => Encendida && Disponible && Falta is null;
}

/// <summary>Los errores de las opciones.</summary>
public static class ErroresDeOpciones
{
    public const string Desconocida = "Channel.Option.Unknown";
    public const string NoDisponible = "Channel.Option.NotAvailable";
    public const string Repetida = "Channel.Option.Duplicate";
    public const string NoExiste = "Channel.Option.NotFound";
    public const string DemasiadasPropias = "Channel.Option.TooManyCustom";
}

public static class OpcionesDelCanal
{
    /// <summary>
    /// Lo que le falta a cada opción del catálogo (FR-016); la que no está en el diccionario, está completa. Son las mismas condiciones con
    /// que cada pantalla de la app decide si tiene algo que mostrar.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, string>> FaltantesAsync(IApplicationDbContext db, CancellationToken ct)
    {
        var conceptos = await (from c in db.ChannelPublishedConcepts.AsNoTracking()
                               join d in db.ChannelPaymentDestinations.AsNoTracking() on c.DestinationId equals (int?)d.Id into ds
                               from d in ds.DefaultIfEmpty()
                               select new
                               {
                                   c.Kind,
                                   SePaga = d != null && d.IsActive,
                                   ConDocumentos = c.PublishStatement || c.PublishCertificate || c.PublishTaxCertificate,
                               }).ToListAsync(ct);
        var productos = conceptos.Where(c => c.Kind != ConceptKind.VehicleService).ToList();

        var faltantes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (productos.Count == 0)
            faltantes[CatalogoDeOpciones.Productos] = "Publique al menos un concepto en Canal digital › Conceptos.";
        if (!productos.Any(c => c.SePaga))
            faltantes[CatalogoDeOpciones.Pagar] = "Ningún concepto publicado tiene un destino de pago activo.";
        if (!productos.Any(c => c.ConDocumentos))
            faltantes[CatalogoDeOpciones.Documentos] = "Ningún concepto publica extractos ni certificados.";
        if (!conceptos.Any(c => c.Kind == ConceptKind.VehicleService && c.SePaga))
            faltantes[CatalogoDeOpciones.ServiciosDelVehiculo] = "Publique el concepto «Servicios del vehículo» con un destino de pago activo.";
        if ((await LineasDelCanal.PublicadasAsync(db, ct)).Count == 0)
            faltantes[CatalogoDeOpciones.Credito] = "Publique al menos una línea de crédito activa en Canal digital › Conceptos.";
        return faltantes;
    }

    /// <summary>
    /// Une el catálogo, lo que guardó la empresa y lo que decidió la plataforma, en el orden del menú. Lo que la empresa nunca tocó va al
    /// final, en el orden del catálogo.
    /// </summary>
    public static List<OpcionResuelta> Resolver(IReadOnlyCollection<ChannelOption> guardadas, IReadOnlyCollection<ChannelOptionAvailability> disponibilidad,
        IReadOnlyDictionary<string, string> faltantes)
    {
        var porCodigo = guardadas.Where(g => g.Code is not null).ToDictionary(g => g.Code!, StringComparer.Ordinal);
        var decididas = disponibilidad.ToDictionary(d => d.OptionCode, d => d.IsAvailable, StringComparer.Ordinal);

        var delCatalogo = CatalogoDeOpciones.Todas.Select((o, i) =>
        {
            var g = porCodigo.GetValueOrDefault(o.Codigo);
            return (Orden: g?.SortOrder ?? int.MaxValue, Lugar: i, Opcion: new OpcionResuelta(o.Codigo, g?.PublicId, ChannelOptionKind.System,
                g?.Name ?? o.Nombre, g?.Name, g?.Icon ?? o.Icono, o.Descripcion, null, null, g?.IsEnabled ?? o.NaceEncendida,
                g?.QuickAccess ?? o.NaceEnAccesoRapido, decididas.GetValueOrDefault(o.Codigo, o.NaceDisponible), faltantes.GetValueOrDefault(o.Codigo)));
        });
        var propias = guardadas.Where(g => g.Code is null).Select(g => (Orden: g.SortOrder, Lugar: g.Id, Opcion: new OpcionResuelta(
            OpcionPropia.Codigo(g.PublicId), g.PublicId, g.Kind, g.Name ?? string.Empty, g.Name, g.Icon ?? "link", null, g.Url, g.Content,
            g.IsEnabled, g.QuickAccess, true, null)));

        return delCatalogo.Concat(propias).OrderBy(x => x.Orden).ThenBy(x => x.Lugar).Select(x => x.Opcion).ToList();
    }

    /// <summary>Lo que se le manda al canal: sólo lo que se ve, y a lo sumo cuatro en la barra de abajo.</summary>
    public static IReadOnlyList<ChannelTenantOptionDto> Visibles(IEnumerable<OpcionResuelta> opciones)
    {
        var rapidas = 0;
        return opciones.Where(o => o.SeVe).Select(o => new ChannelTenantOptionDto(o.Codigo, o.Tipo.ToString(), o.Nombre, o.Icono,
            o.AccesoRapido && ++rapidas <= CatalogoDeOpciones.MaximoDeAccesosRapidos, o.Url, o.Contenido)).ToList();
    }
}
