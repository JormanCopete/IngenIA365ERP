namespace IngenIA365ERP.Shared.Models.Personas;

/// <summary>
/// Lo que ya se sabe de una persona nueva al abrir su diálogo (feature 039: el emisor del XML de una factura). Sólo escribe lo que trae y cabe en el
/// campo; el documento va aparte. La persona que registra lo revisa y lo corrige antes de guardar. (nuevo)
/// </summary>
public sealed record DatosInicialesDePersona
{
    public string? DigitoDeVerificacion { get; init; }
    public string? Nombre { get; init; }
    public bool EsJuridica { get; init; }
    public string? Direccion { get; init; }
    public Guid? CiudadPublicId { get; init; }
    public string? Telefono { get; init; }
    public string? Correo { get; init; }
    public bool ResponsableDeIva { get; init; }
    public bool Autorretenedor { get; init; }
    public bool GranContribuyente { get; init; }
    public bool AgenteRetenedorDeIva { get; init; }
    public bool RegimenSimple { get; init; }

    /// <summary>Emitió una factura electrónica: está obligado a facturar.</summary>
    public bool ObligadoAFacturar { get; init; }

    public void AplicarA(PersonaFormularioModelo modelo)
    {
        if (EsJuridica)
        {
            modelo.IdType = "NI";
            modelo.PersonType = PersonaFormularioModelo.TipoJuridica;
            modelo.BusinessName = Recortar(Nombre, 150);
        }
        else
        {
            // Sin saber dónde termina el nombre, queda completo en los nombres: quien registra lo separa.
            modelo.FirstName = Recortar(Nombre, 150) ?? "";
        }
        modelo.TaxIdCheckDigit = Recortar(DigitoDeVerificacion, 1);
        modelo.Address = Recortar(Direccion, 120);
        modelo.CityPublicId = CiudadPublicId;
        modelo.Phone1 = Recortar(Telefono, 40);
        modelo.Email = Recortar(Correo, 120);
        modelo.IsVatResponsible = ResponsableDeIva;
        modelo.IsSelfWithholder = Autorretenedor;
        modelo.IsLargeContributor = GranContribuyente;
        modelo.IsVatWithholdingAgent = AgenteRetenedorDeIva;
        modelo.IsSimpleTaxRegime = RegimenSimple;
        modelo.IsObligatedToInvoice = ObligadoAFacturar;
    }

    private static string? Recortar(string? texto, int largo) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim() is { } t && t.Length > largo ? t[..largo] : texto.Trim();
}
