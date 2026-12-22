using System.Globalization;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Compliance.HabeasData.Authorizations;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Configuration;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Entities.Lending.Origination;
using IngenIA365ERP.Domain.Enums.Compliance;
using IngenIA365ERP.Domain.Lending.Origination;
using IngenIA365ERP.Domain.Lending.Rates;

namespace IngenIA365ERP.Application.Lending.Origination;

/// <summary>
/// Los errores del simulador y de la originación de Cartera (feature 013, US2; api.md §1.2, §4.1, §4.2; data-model §2, §9, §10.1).
/// <c>Lending.Application.NotFound</c> es 404 —también sin permiso o fuera del alcance de oficina o línea, con el mismo mensaje—; los
/// demás, 422 con <c>data</c> para corregir. Los mensajes van en español claro, dicen qué hacer y nunca muestran el código (FR-013;
/// <c>TextosDeCarteraTests</c>). (nuevo)
/// </summary>
public static class ErroresDeOriginacion
{
    public const string CodigoSolicitudInexistente = "Lending.Application.NotFound";
    public const string CodigoNoAsociado = "Lending.Application.NotAssociate";
    public const string CodigoParteRepetida = CreditApplicationParty.CodigoParteRepetida;
    public const string CodigoNoEditable = CreditApplication.CodigoNoEditable;
    public const string CodigoNoCorregible = "Lending.Application.FieldNotEditable";
    public const string CodigoRadicadaNoEditable = "Lending.Application.SubmittedNotEditable";
    public const string CodigoMotivoDeEdicion = "Lending.Application.EditReasonRequired";
    public const string CodigoEdicionRadicadaPorSuRuta = "Lending.Application.UseSubmittedEditRoute";
    public const string CodigoCompraIncompleta = "Lending.Application.SubsidizedPurchaseIncomplete";
    public const string CodigoLineaSinDescuento = "Lending.Application.LineWithoutDiscount";
    public const string CodigoOpcionDesconocida = "Lending.Application.DiscountOptionUnknown";
    public const string CodigoMontoDeLaCompra = "Lending.Application.SubsidizedAmountMismatch";
    public const string CodigoEstadoInvalido = CreditApplication.CodigoEstadoInvalido;
    public const string CodigoRequisitoDesconocido = "Lending.Application.RequirementUnknown";
    public const string CodigoDocumentosFaltantes = "Lending.Application.DocumentsMissing";
    public const string CodigoNoEstaEnAnalisis = "Lending.Application.NotInAnalysis";
    public const string CodigoYaDesembolsada = "Lending.Application.AlreadyDisbursed";
    public const string CodigoFormaDePagoNoAdmitida = "Lending.Application.PaymentFormNotAllowed";
    public const string CodigoRequisitosDeLinea = "Lending.Application.RequirementsNotMet";
    public const string CodigoLibranzaNoDisponible = "Lending.PayrollAgreement.NotAvailable";
    public const string CodigoLineaCerrada = "Lending.CreditLine.Closed";
    public const string CodigoFueraDeRango = "Lending.Schedule.OutOfLineRange";
    public const string CodigoUsuraExcedida = ControlDeUsura.CodigoExcedida;
    public const string CodigoSinAutorizacion = "Lending.Authorization.Missing";
    public const string CodigoSinEvidencia = "Lending.Authorization.WithoutEvidence";
    public const string CodigoCapacidadDePago = "Lending.Capacity.PaymentInsufficient";

    /// <summary>2026-11-23: la línea (o la empresa) no valida ingresos y gastos (<c>Originacion.ValidarIngresosYGastos</c> = «No»): la capacidad de
    /// pago queda «No aplica» con este código, sin bloquear ni subir de nivel.</summary>
    public const string CodigoCapacidadNoValidada = "Lending.Capacity.NotValidated";
    public const string CodigoCapacidadDeDescuento = "Lending.Capacity.DeductionInsufficient";
    public const string CodigoCupoInsuficiente = "Lending.CreditLimit.Insufficient";
    public const string CodigoConcentracionExcedida = "Lending.Concentration.LimitExceeded";
    public const string CodigoSinPatrimonioTecnico = "Lending.Concentration.TechnicalCapitalUnavailable";
    public const string CodigoCodeudoresInsuficientes = "Lending.Collateral.CoDebtorsInsufficient";
    public const string CodigoDeudorBloqueado = DebtorBlock.CodigoBloqueado;
    public const string CodigoCoincidenciaEnListas = "Compliance.RestrictiveList.Match";
    public const string CodigoConsultaACentralesRequerida = "Lending.Bureau.QueryRequired";
    public const string CodigoSimuladoEnProduccion = "Lending.Adapter.SimulatedInProduction";
    public const string CodigoCanalNoDisponible = "Lending.Adapter.Unavailable";
    public const string CodigoSinCorreo = "Lending.DebtorMessage.DestinationMissing";
    public const string CodigoConcurrencia = "Concurrency.StaleRowVersion";

    /// <summary>La entrega desde la que existe la libranza de pagaduría externa (FR-109).</summary>
    public const string EntregaDeLibranza = "K2";

    private static readonly CultureInfo EsCo = FormatoDelProducto.Cultura;

    public static Error SolicitudInexistente() => new(CodigoSolicitudInexistente, "La solicitud de crédito no existe.");

    public static Error NoAsociado(Guid persona, string nombre) => new ErrorConDatos(CodigoNoAsociado,
        $"{nombre} no es asociado activo y la línea (o el perfil regulatorio de la cooperativa) no admite créditos a no asociados. " +
        "Afílielo primero o elija una línea que admita no asociados.",
        new { personPublicId = persona });

    public static Error ParteRepetida(Guid persona) => new ErrorConDatos(CodigoParteRepetida,
        "Una persona aparece dos veces en la solicitud (como solicitante y codeudor, o como codeudor repetido). Quítela de una de las dos.",
        new { personPublicId = persona });

    public static Error NoEditable(string estado) => new ErrorConDatos(CodigoNoEditable,
        "La solicitud ya no se puede modificar: sólo se edita en borrador o cuando se devolvió para corregir.", new { status = estado });

    /// <summary>2026-11-23: la solicitud devuelta cambia algo que el parámetro <c>Originacion.GruposEditablesAlDevolver</c> deja fijo.</summary>
    public static Error NoCorregible(IReadOnlyList<GrupoEditableAlDevolver> grupos, bool radicada = false)
    {
        var nombres = string.Join(", ", grupos.Select(GruposEditablesAlDevolver.Texto));
        return new ErrorConDatos(CodigoNoCorregible,
            $"En una solicitud {(radicada ? "radicada" : "devuelta para corregir")} no se puede cambiar: {nombres}. "
            + "Déjelo como estaba o, si hay que cambiarlo, anule la solicitud y radique otra.",
            new { groups = grupos.Select(g => g.ToString()).ToList() });
    }

    /// <summary>
    /// 2026-11-25: la solicitud está radicada y el parámetro <c>Originacion.EditarRadicadaSinDevolver</c> de su línea no deja editarla sin
    /// devolverla.
    /// </summary>
    public static Error RadicadaNoEditable(string estado) => new ErrorConDatos(CodigoRadicadaNoEditable,
        "La solicitud ya está radicada y esta cooperativa (o su línea) no deja editarla sin devolverla: quien decide la devuelve para corregir.",
        new { status = estado });

    /// <summary>2026-11-25: editar una solicitud radicada pide el motivo del cambio (queda en su historial de ediciones).</summary>
    public static Error MotivoDeEdicionRequerido() => new ErrorConDatos(CodigoMotivoDeEdicion,
        "Diga por qué cambia la solicitud radicada: el motivo queda en su historial y lo ve quien decide.", new { field = "editReason" });

    /// <summary>
    /// 2026-11-25: una solicitud radicada no se edita por el PUT del borrador (permiso <c>Lending.Applications.Create</c>) sino por
    /// <c>PUT /{id}/submitted</c>, que exige <c>Lending.Applications.EditSubmitted</c>.
    /// </summary>
    public static Error EdicionRadicadaPorSuRuta(string estado) => new ErrorConDatos(CodigoEdicionRadicadaPorSuRuta,
        "La solicitud ya está radicada: se edita con «Editar radicada», que pide el permiso para editar solicitudes radicadas y un motivo.",
        new { status = estado });

    /// <summary>2026-11-23 (descuento condicionado): la línea financia un bien con descuento y falta el valor, el proveedor o la opción.</summary>
    public static Error CompraIncompleta() => new ErrorConDatos(CodigoCompraIncompleta,
        "Esta línea financia un bien con descuento: indique el valor del bien, el proveedor y la opción de descuento.", new { });

    public static Error LineaSinDescuento() => new ErrorConDatos(CodigoLineaSinDescuento,
        "La línea no tiene opciones de descuento: quite el valor del bien, el proveedor y la opción.", new { });

    public static Error OpcionDeDescuentoDesconocida(string codigo, IReadOnlyList<string> admitidas) => new ErrorConDatos(CodigoOpcionDesconocida,
        "La opción de descuento no es de esta línea: elija una de las que ofrece.", new { option = codigo, admitted = admitidas });

    public static Error MontoDeLaCompra(decimal valor, string opcion, decimal monto)
    {
        var bien = valor.ToString("N0", FormatoDelProducto.Cultura);
        var credito = monto.ToString("N0", FormatoDelProducto.Cultura);
        return new ErrorConDatos(CodigoMontoDeLaCompra, $"Con la opción «{opcion}», el crédito por un bien de {bien} es de {credito}: simule con ese monto.",
            new { assetValue = valor, expectedAmount = monto });
    }

    public static Error EstadoInvalido(string estado, string pedido) => new ErrorConDatos(CodigoEstadoInvalido,
        $"La solicitud está en «{estado}» y no admite esa acción.", new { status = estado, requested = pedido });

    public static Error RequisitoDesconocido(string codigo) => new ErrorConDatos(CodigoRequisitoDesconocido,
        $"«{codigo}» no es un documento que pida la línea de esta solicitud. Elija uno de la lista de documentos de la línea.",
        new { requirementCode = codigo });

    public static Error DocumentosFaltantes(IReadOnlyList<DocumentoFaltante> faltan) => new ErrorConDatos(CodigoDocumentosFaltantes,
        $"Faltan documentos obligatorios para enviar la solicitud a análisis: {string.Join(", ", faltan.Select(f => f.Name))}. Adjúntelos y vuelva a enviarla.",
        new { missing = faltan.Select(f => new { code = f.Code, name = f.Name, personPublicId = f.PersonPublicId }).ToList() });

    public static Error NoEstaEnAnalisis(string estado) => new ErrorConDatos(CodigoNoEstaEnAnalisis,
        "El análisis se registra mientras la solicitud espera decisión.", new { status = estado });

    public static Error YaDesembolsada() => new(CodigoYaDesembolsada,
        "La solicitud ya generó un crédito o un cupo: no se anula. Si hace falta, anule el crédito pendiente de giro.");

    public static Error FormaDePagoNoAdmitida(string forma, string motivo) => new ErrorConDatos(CodigoFormaDePagoNoAdmitida,
        motivo == "NotEmployee"
            ? "La forma de pago por nómina propia exige que el solicitante sea empleado de la cooperativa en el maestro de personas."
            : "La línea no admite esa forma de pago. Elija una de las que ofrece la línea.",
        new { paymentForm = forma, reason = motivo });

    public static Error LibranzaNoDisponible() => new ErrorConDatos(CodigoLibranzaNoDisponible,
        "La libranza con pagadurías externas todavía no está disponible: llega con una entrega posterior de Cartera. Use la nómina propia o la caja.",
        new { availableFrom = EntregaDeLibranza });

    public static Error LineaCerrada(string codigo, string motivo) => new ErrorConDatos(CodigoLineaCerrada,
        $"La línea {codigo} está cerrada a créditos nuevos ({motivo}).", new { creditLineCode = codigo, reason = motivo });

    /// <summary>
    /// 2026-11-25 (prueba a mano del dueño): al editar o corregir una solicitud cuya línea se cerró después de crearla, el mismo error dice qué hacer
    /// —editar vuelve a simular, y una línea cerrada no simula—: elegir otra línea en el simulador. Los demás errores pasan como vienen.
    /// </summary>
    public static Error ConElPasoParaCorregir(Error error) => error is ErrorConDatos { Code: CodigoLineaCerrada } cerrada
        ? cerrada with { Message = $"{cerrada.Message} Para seguir con esta solicitud, elija otra línea en el simulador, simule y pulse «Usar en la solicitud»." }
        : error;

    public static Error LineaBloqueadaPorUsura(string codigo, DateOnly desde) => new ErrorConDatos(CodigoUsuraExcedida,
        $"La línea {codigo} está cerrada a créditos nuevos desde el {Fecha(desde)}: su tasa supera la usura certificada. Registre una versión bajo la usura.",
        new { creditLineCode = codigo, usuryBlockedSince = Fecha(desde) });

    /// <summary>Monto, plazo, periodicidad, sistema, gracia o extraordinarias fuera de lo que admite la línea (api.md §4.1).</summary>
    public static Error FueraDeRango(string campo, object? minimo, object? maximo, string mensaje) => new ErrorConDatos(CodigoFueraDeRango, mensaje,
        new { field = campo, min = minimo, max = maximo, errors = new[] { new ErrorDeCampo(campo, CodigoFueraDeRango, mensaje) } });

    /// <summary>
    /// Falta la autorización del titular para la finalidad (422). Feature 039: sólo pide el soporte firmado cuando la finalidad lo exige siempre
    /// (<see cref="AutorizacionGeneral.ExigeEvidenciaSiempre"/>); antes lo pedía para todas, también para las que se registran sin él.
    /// </summary>
    public static Error SinAutorizacion(Guid persona, string nombre, DataAuthorizationPurpose finalidad) => new ErrorConDatos(CodigoSinAutorizacion,
        $"Falta la autorización de {nombre} para {Finalidad(finalidad)}. "
        + (AutorizacionGeneral.ExigeEvidenciaSiempre(finalidad) ? "Regístrela con el soporte firmado." : "Regístrela y vuelva a intentarlo."),
        new
        {
            personPublicId = persona,
            purpose = finalidad.ToString(),
            requiresEvidence = AutorizacionGeneral.ExigeEvidenciaSiempre(finalidad),
            howToFix = AutorizacionGeneral.ExigeEvidenciaSiempre(finalidad)
                ? "Registre la autorización con su soporte firmado en Cartera › Autorizaciones del titular."
                : "Registre la autorización ahí mismo o en Cartera › Autorizaciones del titular.",
        });

    public static Error SinCorreo(Guid persona, string nombre) => new ErrorConDatos(CodigoSinCorreo,
        $"{nombre} no tiene correo registrado en el maestro de personas. Regístrelo para enviarle la simulación.", new { personPublicId = persona });

    /// <summary>
    /// La concentración excedida (FR-041, SC-022): por deudor o por grupo conectado, con el límite, lo actual, lo pedido, el exceso, la base
    /// (el patrimonio técnico y su corte) y, en el grupo, los miembros que suman.
    /// </summary>
    public static Error ConcentracionExcedida(MedicionDeConcentracion m) => new ErrorConDatos(CodigoConcentracionExcedida,
        m.Alcance == AlcanceDeConcentracion.Group
            ? $"La operación llevaría el endeudamiento del grupo conectado a {Pesos(m.Actual + m.Pedido)}, por encima del límite de {Pesos(m.Limite)} " +
              $"({Pesos(m.Exceso)} de exceso)."
            : $"La operación llevaría el endeudamiento de la persona a {Pesos(m.Actual + m.Pedido)}, por encima del límite de {Pesos(m.Limite)} " +
              $"({Pesos(m.Exceso)} de exceso).",
        new
        {
            scope = m.Alcance.ToString(),
            groupPublicId = m.GrupoPublicId,
            limit = m.Limite,
            current = m.Actual,
            requested = m.Pedido,
            excess = m.Exceso,
            @base = m.Base,
            fraction = m.Fraccion,
            cutoffDate = m.Corte is { } c ? Fecha(c) : null,
            withAdmissibleCollateral = m.ConGarantiaAdmisible,
            members = m.Miembros.Select(x => new { personPublicId = x.PersonPublicId, exposure = x.Exposicion }).ToList(),
        });

    public static Error SinPatrimonioTecnico(DateOnly fecha) => new ErrorConDatos(CodigoSinPatrimonioTecnico,
        "No hay patrimonio técnico vigente registrado en Contabilidad: no se puede validar el límite de concentración. Pida al contador registrarlo.",
        new { date = Fecha(fecha) });

    public static Error ConcurrenciaVieja() => Error.StaleRowVersion;

    public static string Finalidad(DataAuthorizationPurpose finalidad) => finalidad switch
    {
        DataAuthorizationPurpose.GeneralTreatment => "el tratamiento de sus datos",
        DataAuthorizationPurpose.CreditProcessing => "el estudio de su crédito",
        DataAuthorizationPurpose.CreditBureauQuery => "la consulta a centrales de riesgo",
        _ => finalidad.ToString(),
    };

    public static string Fecha(DateOnly fecha) => fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Pesos(decimal valor) => "$ " + valor.ToString("#,0.##", EsCo);
}

/// <summary>Un documento obligatorio que falta (api.md §4.2, <c>data.missing[]</c>). (nuevo)</summary>
public sealed record DocumentoFaltante(string Code, string Name, Guid? PersonPublicId = null);
