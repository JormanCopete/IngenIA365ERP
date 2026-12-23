using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Mensajeria;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.ElectronicInvoicing;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Application.ElectronicInvoicing.Numeracion;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>Lo decidido antes de numerar: la configuración de emisión vigente y el prefijo. (nuevo)</summary>
public sealed record EmisionPreparada(ElectronicEmissionSetting Configuracion, string Prefijo);

/// <summary>
/// La parte electrónica del documento soporte y su nota de ajuste (feature 039, D2), con lo que ya tiene la plataforma: la guardia dice si se puede
/// emitir, <see cref="NumeradorFiscal"/> numera —con la misma resolución y el mismo cerrojo que Compras—, el constructor arma el documento desde lo
/// guardado y el registro lo deja listo para el canal. Aquí no hay otro emisor, otro consecutivo ni otros reintentos. La fuente se pide al usarla
/// porque ella confirma por este mismo camino. (nuevo)
/// </summary>
public sealed class EmisionDeServicios(IApplicationDbContext db, GuardiaDeEmisionFiscal guardia, NumeradorFiscal numerador, PrefijosDeLosModulos prefijos,
    RegistroDeDocumentoElectronico registro, ConstructorDelCanonico constructor, IServiceProvider servicios)
{
    public static ElectronicDocumentKind? TipoElectronicoDe(ServiceInvoiceKind clase) => clase switch
    {
        ServiceInvoiceKind.SupportDocument => ElectronicDocumentKind.SupportDocument,
        ServiceInvoiceKind.SupportAdjustmentNote => ElectronicDocumentKind.SupportDocumentAdjustmentNote,
        _ => null,
    };

    /// <summary>¿Se puede emitir hoy? Todos los motivos juntos, cada uno con dónde se arregla.</summary>
    public async Task<Result<EmisionPreparada>> PrepararAsync(ServiceInvoiceKind clase, DateOnly fecha, ConfiguracionVigente config, CancellationToken ct)
    {
        var tipo = TipoElectronicoDe(clase) ?? throw new InvalidOperationException($"La clase {clase} no emite documento electrónico.");
        var emision = await db.ElectronicEmissionSettings.AsNoTracking().Where(s => s.ValidFrom <= fecha && (s.ValidTo == null || s.ValidTo >= fecha))
            .OrderByDescending(s => s.ValidFrom).FirstOrDefaultAsync(ct);
        var prefijo = config.PrefijoDeNota;
        if (tipo == ElectronicDocumentKind.SupportDocument)
        {
            var elegido = await PrefijoDeSoporteAsync(emision, fecha, config, ct);
            if (elegido.IsFailure) return Result.Failure<EmisionPreparada>(elegido.Error);
            prefijo = elegido.Value;
        }
        else if (await prefijos.OcupadoPorOtroAsync(prefijo, ParametrosDeFacturasDeServicios.Modulo, ct) is { } ocupado)
        {
            return Result.Failure<EmisionPreparada>(ocupado);
        }

        var evaluacion = await guardia.EvaluarSoporteAsync(fecha, tipo, prefijo, ct);
        if (evaluacion.Veredicto != VeredictoFiscal.Electronic || emision is null) return Result.Failure<EmisionPreparada>(ErroresDeFacturacionElectronica.NotReady(evaluacion));

        // Con la contingencia del facturador abierta los documentos llevan la numeración de contingencia, que Contabilidad no usa: se confirma al cerrarla.
        var canal = ReglasDeResolucion.Canal(emision.ChannelCode);
        if (tipo == ElectronicDocumentKind.SupportDocument && await db.DianContingencyEvents.AsNoTracking()
                .AnyAsync(e => e.Type == ContingencyType.Issuer03 && e.Status == ContingencyEventStatus.Open && e.ChannelCode == canal, ct))
            return Result.Failure<EmisionPreparada>(ErroresDeFacturaDeServicios.ContingencyOpen(canal));
        return Result.Success(new EmisionPreparada(emision, prefijo));
    }

    /// <summary>Numera el documento, dentro de la transacción de la confirmación; la nota no lleva resolución.</summary>
    public async Task<Result<NumeroFiscal?>> NumerarAsync(ServiceInvoice f, EmisionPreparada emision, CancellationToken ct)
    {
        if (f.Kind == ServiceInvoiceKind.SupportAdjustmentNote)
        {
            await numerador.NumerarNotaDeAjusteAsync(f, emision.Configuracion.Environment, emision.Prefijo, ct);
            return Result.Success<NumeroFiscal?>(null);
        }
        var numero = await numerador.NumerarDocumentoAsync(f, new SolicitudDeNumeroFiscal(ElectronicDocumentKind.SupportDocument, emision.Prefijo, emision.Configuracion.Environment,
            emision.Configuracion.ChannelCode, emision.Configuracion.SoftwareId, f.IssueDate), ct);
        return numero.IsFailure ? Result.Failure<NumeroFiscal?>(numero.Error) : Result.Success<NumeroFiscal?>(numero.Value);
    }

    /// <summary>
    /// Registra el documento electrónico desde lo que se acaba de guardar y avisa a la cola después del commit. La nota corrige el del documento
    /// soporte y, si éste no está validado todavía, espera a que lo esté.
    /// </summary>
    public async Task<Result> RegistrarAsync(ServiceInvoice f, EmisionPreparada emision, NumeroFiscal? numero, CancellationToken ct)
    {
        var fuente = servicios.GetServices<IFuenteDeDocumentoElectronico>().First(x => x.SourceModule == ParametrosDeFacturasDeServicios.Modulo);
        var entrada = await fuente.LeerAsync(f.PublicId, ct);
        if (entrada.IsFailure) return Result.Failure(entrada.Error);

        var resolucion = numero is null ? null : await db.DianNumberingResolutions.AsNoTracking().FirstAsync(r => r.Id == numero.ResolutionId, ct);
        ElectronicDocument? corrige = null, esperaA = null;
        if (f.CorrectsInvoiceId is { } original)
        {
            var origen = await db.ServiceInvoices.AsNoTracking().Where(x => x.Id == original).Select(x => x.PublicId).FirstAsync(ct);
            corrige = await DeAsync(db, origen, ct);
            if (corrige is not null && corrige.Status is not (ElectronicDocumentStatus.Validated or ElectronicDocumentStatus.ValidatedWithNotices)) esperaA = corrige;
        }

        var consecutivo = long.Parse(f.Number!, System.Globalization.CultureInfo.InvariantCulture);
        var construido = await constructor.ConstruirAsync(entrada.Value,
            ReconstruccionDelCanonico.NumeracionDe(emision.Configuracion, resolucion, f.Prefix, consecutivo, false, corrige), ct);
        if (construido.IsFailure) return Result.Failure(construido.Error);
        var registrado = await registro.RegistrarAsync(new PedidoDeRegistroElectronico(ParametrosDeFacturasDeServicios.Modulo, f.PublicId, entrada.Value.DocumentTypeCode,
            emision.Configuracion, construido.Value, resolucion?.Id, resolucion?.Kind, corrige, esperaA), ct);
        if (registrado.IsFailure) return Result.Failure(registrado.Error);
        servicios.GetService<PublicacionDeAvisos>()?.AvisarTrasElCommit(TiposDeAviso.FeEmitir, registrado.Value.PublicId, "confirmacion");
        return Result.Success();
    }

    /// <summary>El documento electrónico de una factura de servicios, si lo tiene.</summary>
    public static Task<ElectronicDocument?> DeAsync(IApplicationDbContext db, Guid factura, CancellationToken ct) =>
        db.ElectronicDocuments.FirstOrDefaultAsync(e => e.SourceModule == ParametrosDeFacturasDeServicios.Modulo && e.SourceDocumentPublicId == factura
            && (e.Kind == ElectronicDocumentKind.SupportDocument || e.Kind == ElectronicDocumentKind.SupportDocumentAdjustmentNote), ct);

    /// <summary>El prefijo configurado o el de la única resolución de documento soporte vigente; con varias, hay que elegir.</summary>
    private async Task<Result<string>> PrefijoDeSoporteAsync(ElectronicEmissionSetting? emision, DateOnly fecha, ConfiguracionVigente config, CancellationToken ct)
    {
        if (config.PrefijoDeSoporte is { } configurado) return Result.Success(configurado);
        if (emision is null) return Result.Success(string.Empty);
        var ambiente = emision.Environment;
        var vigentes = await db.DianNumberingResolutions.AsNoTracking()
            .Where(r => r.IsActive && r.Kind == ResolutionKind.SupportDocument && r.Environment == ambiente && r.ValidFrom <= fecha && r.ValidTo >= fecha)
            .Select(r => r.Prefix).Distinct().OrderBy(p => p).ToListAsync(ct);
        return vigentes.Count > 1 ? Result.Failure<string>(ErroresDeFacturaDeServicios.SupportPrefixAmbiguous(string.Join(", ", vigentes)))
            : Result.Success(vigentes.FirstOrDefault() ?? string.Empty);
    }
}
