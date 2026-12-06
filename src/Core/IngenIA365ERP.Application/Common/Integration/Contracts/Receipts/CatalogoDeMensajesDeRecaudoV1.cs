using IngenIA365ERP.Application.Common.Integration.Contracts.Inventory;
using IngenIA365ERP.Domain.Enums.Integration;

namespace IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;

/// <summary>
/// Los hechos que Recaudo emite a Contabilidad (feature 015, T0091; contracts/contabilidad.md §3; mensajes.md §2.5), cada uno con su código corto. Todos son
/// de <c>REC</c>, v1, a un solo destino y los origina una persona (ninguno admite proceso, mensajes.md §1). Cada historia suma los suyos: US2 los cinco de la
/// caja y US3 el recibo. Los tres de Recaudo hacia Cartera siguen en <c>CatalogoDeMensajesHaciaCarteraV1</c>. (nuevo)
/// </summary>
public static class CatalogoDeMensajesDeRecaudoV1
{
    private const string A = IntegrationDestinations.Accounting;
    private const IntegrationMessageKind N = IntegrationMessageKind.Business;
    private const FormaDeClaveDeEvento C = FormaDeClaveDeEvento.Confirmacion;

    /// <summary>Los hechos <c>REC → Accounting</c> construidos hasta aquí.</summary>
    public static IReadOnlyList<TipoDeMensaje> Todos { get; } =
    [
        // US2 (fase 5): la caja.
        Hecho(typeof(MovimientoDeCajaDeRecaudoRegistradoV1), MovimientoDeCajaDeRecaudoRegistradoV1.Type, "MCR"),
        Hecho(typeof(MedioReclasificadoV1), MedioReclasificadoV1.Type, "MRC"),
        Hecho(typeof(DiferenciaDeArqueoDeRecaudoAprobadaV1), DiferenciaDeArqueoDeRecaudoAprobadaV1.Type, "DAA"),
        Hecho(typeof(AjusteDeSesionRegistradoV1), AjusteDeSesionRegistradoV1.Type, "ASR"),
        Hecho(typeof(SobranteLlevadoAIngresoV1), SobranteLlevadoAIngresoV1.Type, "SLI"),
        // US3 (fase 6): el recibo de caja, por lotes resumidos (D25).
        // Feature 020 (R12): Transporte escucha el recibo y su anulación (la ruta sin Cartera, FR-059) como destino opcional.
        Hecho(typeof(ReciboEmitidoV1), ReciboEmitidoV1.Type, "RCE") with { DestinosOpcionales = TipoDeMensaje.Un(IntegrationDestinations.Transport) },
        // US5 (fase 10): la anulación, el reverso del módulo y los saldos a favor, en línea.
        Hecho(typeof(ReciboAnuladoV1), ReciboAnuladoV1.Type, "RAN") with { DestinosOpcionales = TipoDeMensaje.Un(IntegrationDestinations.Transport) },
        Hecho(typeof(AplicacionReversadaPorModuloV1), AplicacionReversadaPorModuloV1.Type, "ARM"),
        Hecho(typeof(SaldoAFavorDePagadorResueltoV1), SaldoAFavorDePagadorResueltoV1.Type, "SFP"),
        Hecho(typeof(SaldoAFavorDeCarteraDevueltoV1), SaldoAFavorDeCarteraDevueltoV1.Type, "SFC"),
        // 2026-12-04 (feature 035): el saldo a favor o anticipo que crea o usa una nota de ajuste de cartera.
        Hecho(typeof(SaldoAFavorAjustadoV1), SaldoAFavorAjustadoV1.Type, "SFJ"),
        // US6 (fase 11): los abonos del extracto, en línea.
        Hecho(typeof(ReciboDeBancoEmitidoV1), ReciboDeBancoEmitidoV1.Type, "RBE"),
        Hecho(typeof(PartidaPorIdentificarReconocidaV1), PartidaPorIdentificarReconocidaV1.Type, "PIR"),
        Hecho(typeof(PartidaClasificadaV1), PartidaClasificadaV1.Type, "PCL"),
        Hecho(typeof(PartidaDevueltaAlConsignanteV1), PartidaDevueltaAlConsignanteV1.Type, "PDC"),
        // US7 (fase 12): la pagaduría, en línea.
        Hecho(typeof(GiroDePagaduriaRecibidoV1), GiroDePagaduriaRecibidoV1.Type, "GPR"),
        Hecho(typeof(ReciboDePagaduriaEmitidoV1), ReciboDePagaduriaEmitidoV1.Type, "RPG"),
        // US15 (fase 13): el cheque recibido devuelto, en línea.
        Hecho(typeof(ChequeRecibidoDevueltoV1), ChequeRecibidoDevueltoV1.Type, "CRD"),
        // Segunda ronda del 2026-10-27 (D-l; FR-235): el cheque recibido pagado, en línea.
        Hecho(typeof(ChequeRecibidoPagadoV1), ChequeRecibidoPagadoV1.Type, "CRP"),
        // US19 (fase 14): la remesa que sale de la bóveda.
        Hecho(typeof(RemesaDespachadaV1), RemesaDespachadaV1.Type, "RMD"),
        // US14 (fase 15): el dinero retenido en custodia por cumplimiento y su liberación.
        Hecho(typeof(DineroRetenidoEnCustodiaV1), DineroRetenidoEnCustodiaV1.Type, "DCU"),
        Hecho(typeof(CustodiaLiberadaV1), CustodiaLiberadaV1.Type, "CLB"),
        // US8 (fase 16): la devolución por orden de pago que Tesorería no giró; el dinero vuelve a su origen.
        Hecho(typeof(DevolucionNoGiradaV1), DevolucionNoGiradaV1.Type, "DNG"),
        // R1, US3 (fase 25): el recaudo pendiente de aplicar, en línea.
        Hecho(typeof(RecaudoPendienteReconocidoV1), RecaudoPendienteReconocidoV1.Type, "RPR"),
        Hecho(typeof(RecaudoPendienteAplicadoV1), RecaudoPendienteAplicadoV1.Type, "RPA"),
        // R1, US4 (fase 26): el egreso de caja, su GMF y su anulación, en línea.
        Hecho(typeof(EgresoDeCajaEntregadoV1), EgresoDeCajaEntregadoV1.Type, "EGE"),
        Hecho(typeof(GmfDeEgresoCausadoV1), GmfDeEgresoCausadoV1.Type, "GEC"),
        Hecho(typeof(EgresoDeCajaAnuladoV1), EgresoDeCajaAnuladoV1.Type, "EGA"),
        // R2, US16 (fase 38): la comisión, el IVA y las retenciones de la conciliación de un convenio, en línea.
        Hecho(typeof(ComisionDeConvenioRegistradaV1), ComisionDeConvenioRegistradaV1.Type, "CCR"),
    ];

    private static TipoDeMensaje Hecho(Type record, string type, string codigoCorto) =>
        new(record, type, 1, ModulosDeOrigen.Recaudo, TipoDeMensaje.Un(A), N, C, AdmiteProceso: false, codigoCorto);
}
