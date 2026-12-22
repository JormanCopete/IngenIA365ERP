using FluentAssertions;
using IngenIA365ERP.Domain.Common.Parametros;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Parameters;

namespace IngenIA365ERP.Application.Tests.Lending.Common;

/// <summary>
/// Feature 013, T0139 (T43, R17, CH36; data-model parte 3 §12.1): el catálogo <see cref="ParametrosDeCartera"/> es del módulo
/// <c>LND</c>, sus claves no llevan el prefijo «Cartera.», cada una tiene el defecto, los ámbitos y la entrega de §12.1, y con
/// <see cref="CatalogoDeCartera.EntregaVigente"/> en K1 no se ofrece ninguna clave de K2 en adelante.
/// </summary>
public class ParametrosDeCarteraTests
{
    private const ParameterScopeKind N = ParameterScopeKind.None;
    private const ParameterScopeKind L = ParameterScopeKind.CreditLine;
    private const ParameterScopeKind F = ParameterScopeKind.LendingFactType;

    /// <summary>Clave → (defecto, ámbitos, entrega), de data-model §12.1.</summary>
    public static TheoryData<string, string, ParameterScopeKind[], EntregaDeCartera> Claves => new()
    {
        { "Pagos.DiasMaximosFechaValor", "5", [N], EntregaDeCartera.K1 },
        { "Pagos.FirmezaDiasPorClaseDeMedio", "{\"*\": 10, \"InternalOffset\": 0}", [N], EntregaDeCartera.K1 },
        // 2026-11-16 (pedido del dueño): el interés de la cuota en curso al pagar antes de su vencimiento, por empresa y por línea.
        { "Pagos.InteresesAlPagarAntesDelVencimiento", "Corrido", [N, L], EntregaDeCartera.K1 },
        // 2026-11-26 (pedido del dueño): el descuento de intereses por pago anticipado en caja, por empresa y por línea (0 = sin descuento).
        { "Pagos.DescuentoPorPagoAnticipado", "0", [N, L], EntregaDeCartera.K1 },
        // 2026-12-01 (pedido del dueño): sólo la modalidad «Anticipo» deja anticipo, por empresa y por línea (No = lo de siempre).
        { "Pagos.AnticipoSoloConModalidadAnticipo", "false", [N, L], EntregaDeCartera.K1 },
        // 2026-11-27 (feature 028): la recogida de créditos y productos en el desembolso; cada defecto es lo de siempre.
        { "Pagos.CuotaEnviadaAlCancelar", "Incluir", [N, L], EntregaDeCartera.K1 },
        { "Recogida.CuotaCausada", "Incluir", [N, L], EntregaDeCartera.K1 },
        { "Recogida.InteresesProporcionales", "ComoAlCancelar", [N, L], EntregaDeCartera.K1 },
        { "Recogida.ProductosAdmitidos", "Creditos:Total,Parcial", [N, L], EntregaDeCartera.K1 },
        { "Recogida.AlDesembolsar", "Recalcular", [N, L], EntregaDeCartera.K1 },
        { "Recogida.ToleranciaDeDiferencia", "", [N], EntregaDeCartera.K1 },
        { "Recogida.GiroPosteriorDeCreditoRecogido", "SaldoDeLaPagaduria", [N], EntregaDeCartera.K1 },
        // 2026-11-16 (pedido del dueño): el orden de los rubros en que un pago cubre lo que debe un crédito, por empresa.
        { "Pagos.PrelacionDeRubros", "Seguro,Administracion,Interes,CuotasExtras,Capital", [N], EntregaDeCartera.K1 },
        { "Mora.ToleranciaDeSaldoVencido", "0", [N, L], EntregaDeCartera.K1 },
        { "Mora.SobreIntereses", "false", [N], EntregaDeCartera.K1 },
        // 2026-11-16 (pedido del dueño; feature 024): la tasa general de mora (vacía = la de la línea) y la contabilización manual por concepto.
        { "Mora.TasaGeneral", "", [N], EntregaDeCartera.K1 },
        { "Causacion.ContinuaTrasFallecimiento", "true", [N, L], EntregaDeCartera.K1 },
        { "Causacion.ModoInteresCorriente", "Automatica", [N], EntregaDeCartera.K1 },
        { "Causacion.ModoInteresDeMora", "Automatica", [N], EntregaDeCartera.K1 },
        { "Causacion.ModoSeguro", "Automatica", [N], EntregaDeCartera.K1 },
        // 2026-11-16 (pedido del dueño; feature 024, fase 2): la administración, separada del seguro.
        { "Causacion.ModoAdministracion", "Automatica", [N], EntregaDeCartera.K1 },
        // 2026-11-16 (pedido del dueño; feature 024, fase 4): el reconocimiento al inicio del ciclo (por empresa y por línea) y contra qué (sólo general).
        { "Causacion.Momento", "Diaria", [N, L], EntregaDeCartera.K1 },
        { "Causacion.InicioDelCiclo.Reconocimiento", "IngresoDiferido", [N], EntregaDeCartera.K1 },
        { "Causacion.InicioDelCiclo.ReconocerHasta", "VencimientoDeLaCuota", [N, L], EntregaDeCartera.K1 },
        // 2026-11-24 (feature 025, fase 5): el período de la cuota (ciclo de la cuota o período calendario), por empresa y por línea.
        { "Causacion.Periodo", "CicloDeLaCuota", [N, L], EntregaDeCartera.K1 },
        { "Causacion.ModoOtrosRubros", "Automatica", [N], EntregaDeCartera.K1 },
        { "Riesgo.ReglaMesesFaltantes", "MayorObservada", [N], EntregaDeCartera.K1 },
        // K6a (T1027): los días fijos de la regla «Fija», sin valor.
        { "Riesgo.MesesFaltantesDiasFijos", "", [N], EntregaDeCartera.K6a },
        { "Riesgo.DiaLimiteCierre", "10", [N], EntregaDeCartera.K1 },
        { "Riesgo.CierreProgramado", "false", [N], EntregaDeCartera.K1 },
        { "Riesgo.RedondeoDeterioro", "Centavo", [N], EntregaDeCartera.K1 },
        { "Riesgo.CalificacionDiariaConArrastre", "true", [N], EntregaDeCartera.K1 },
        { "Riesgo.ExcepcionAportesArrastre", "false", [N], EntregaDeCartera.K1 },
        { "Concentracion.LimiteIndividual", "", [N], EntregaDeCartera.K1 },
        { "Concentracion.LimiteIndividualConGarantia", "", [N], EntregaDeCartera.K1 },
        { "Contabilidad.ModoDePaso", "EnLinea", [N, F], EntregaDeCartera.K1 },
        { "Contabilidad.Granularidad", "PorDia", [N, F], EntregaDeCartera.K1 },
        { "Contabilidad.DisparadorDeLote", "FinDeCausacion", [N, F], EntregaDeCartera.K1 },
        { "Contabilidad.HoraDeLote", "", [N, F], EntregaDeCartera.K1 },
        { "Contabilidad.PoliticaSinRespuesta", "ConfirmarConPendiente", [N], EntregaDeCartera.K1 },
        { "Contabilidad.FaltaDeRegla", "Bloquear", [N, F], EntregaDeCartera.K1 },
        { "Contabilidad.ValidacionPreviaSegundos", "3", [N], EntregaDeCartera.K1 },
        { "Contabilidad.DisminucionDeDeterioro", "MismoEjercicioPrimero", [N], EntregaDeCartera.K1 },
        { "Contabilidad.IndicadoresVigenciaMeses", "6", [N], EntregaDeCartera.K1 },
        { "Contabilidad.DiferirComisiones", "false", [N], EntregaDeCartera.K1 },
        // 2026-11-16 (pedido del dueño; feature 024): la causación en un comprobante por concepto; de fábrica, como siempre.
        { "Contabilidad.CausacionSeparadaPorConcepto", "false", [N], EntregaDeCartera.K1 },
        { "Originacion.DiasVigenciaDeAprobacion", "30", [N, L], EntregaDeCartera.K1 },
        // 2026-11-23 (pedido del dueño): no validar ingresos y gastos en las solicitudes; de fábrica, se validan.
        { "Originacion.ValidarIngresosYGastos", "true", [N, L], EntregaDeCartera.K1 },
        // 2026-12-09 (decisión del dueño, reingreso de asociados): la antigüedad del reingresado; de fábrica, reinicia.
        { "Originacion.AntiguedadAlReingresar", "Reinicia", [N], EntregaDeCartera.K1 },
        { "Reservas.DiasDeVigencia", "5", [N], EntregaDeCartera.K1 },
        { "Giros.DiasSinResultado", "3", [N], EntregaDeCartera.K1 },
        { "Cupo.MoraMaximaParaVender", "0", [N, L], EntregaDeCartera.K1 },
        // Decisión del dueño del 2026-11-12: la política de la mora para vender, por empresa y por línea.
        { "Cupo.PoliticaDeMoraParaVender", "Bloquear", [N, L], EntregaDeCartera.K1 },
        // 2026-11-30 (pedido del dueño, COOFLOPAL): el cupo por defecto de los clientes sin cupo otorgado.
        { "Cupo.ClientesConCupoPorDefecto", "false", [N], EntregaDeCartera.K1 },
        { "Cupo.MontoPorDefectoDeClientes", "0", [N], EntregaDeCartera.K1 },
        { "Bloqueos.DiasDeMoraParaBloquear", "30", [N], EntregaDeCartera.K1 },
        { "Segregacion.Incompatibilidades", "[{\"a\": \"Decidir\", \"b\": \"Desembolsar\", \"activo\": true}, {\"a\": \"Analizar\", \"b\": \"Decidir\", \"activo\": false}, {\"a\": \"Desembolsar\", \"b\": \"AnularOrdenDeGiro\", \"activo\": false}, {\"a\": \"ArmarLoteDeCastigo\", \"b\": \"AplicarCastigo\", \"activo\": false}, {\"a\": \"CargarMigracion\", \"b\": \"AceptarDiferencias\", \"activo\": false}]", [N], EntregaDeCartera.K1 },
        // 2026-11-17 (pedido del dueño, COOFLOPAL): quien radica una solicitud de crédito también la decide; de fábrica, no.
        { "Segregacion.QuienRadicaDecide", "false", [N], EntregaDeCartera.K1 },
        { "Segregacion.UnaPersonaHaceTodo", "false", [N], EntregaDeCartera.K1 },
        // 2026-11-23 (pedido del dueño): qué se corrige en una solicitud devuelta; de fábrica, todo (desde el 2026-11-24).
        { "Autorizaciones.ExigenEvidencia", "false", [N], EntregaDeCartera.K1 },
        { "Autorizaciones.CuentaSinAutorizacion", "Bloquear", [N], EntregaDeCartera.K1 },
        { "Originacion.GruposEditablesAlDevolver", "Condiciones,Linea,Oficina,Destino,FormaDePago,Seguros,Capacidad,Codeudores,Recogidas,ExcepcionDePolitica,PreferenciaDeAbono,Documentos,Garantias", [N, L], EntregaDeCartera.K1 },
        // 2026-11-25 (pedido del dueño): la solicitud radicada se edita sin devolverla, con motivo; de fábrica, sí.
        { "Originacion.EditarRadicadaSinDevolver", "true", [N, L], EntregaDeCartera.K1 },
        // 2026-11-24 (pedido del dueño): el cambio de plazo de un crédito sin pagos ni causación; de fábrica, sí, y lo hace también quien lo registró.
        { "Creditos.CambioDePlazo", "true", [N, L], EntregaDeCartera.K1 },
        { "Segregacion.CambioDePlazoPorOtraPersona", "false", [N], EntregaDeCartera.K1 },
        // 2026-11-25 (feature 026): quien prepara la corrida de cargos masivos no la confirma; de fábrica, no.
        { "Segregacion.CargoMasivoPorOtraPersona", "false", [N], EntregaDeCartera.K1 },
        // 2026-11-30 (pedido del dueño): el prefijo del número de las obligaciones por vehículo del parque; vacío, el consecutivo.
        { "CargoMasivo.PrefijoDelNumero", "", [N, L], EntregaDeCartera.K1 },
        // 2026-12-04 (feature 035, pedido del dueño): las notas de ajuste de cartera.
        { "Ajustes.UnaPersonaHaceTodo", "false", [N], EntregaDeCartera.K1 },
        { "Ajustes.AumentarSaldos", "", [N, L], EntregaDeCartera.K1 },
        { "Ajustes.BajarCuentas", "", [N, L], EntregaDeCartera.K1 },
        { "Ajustes.CrucesEntrePersonas", "false", [N], EntregaDeCartera.K1 },
        // 2026-12-20 (pedido del dueño): la nota de ajuste acepta cualquier cuenta auxiliar del plan, inactiva o no habilitada; de fábrica, no.
        { "Ajustes.CualquierCuentaDelPlan", "false", [N], EntregaDeCartera.K1 },
        { "Ajustes.SoporteDesdeMonto", "0", [N], EntregaDeCartera.K1 },
        { "Ajustes.ExigeSoporte", "true", [N], EntregaDeCartera.K1 },
        { "Ajustes.UnSoloComprobante", "false", [N], EntregaDeCartera.K1 },
        { "Ajustes.MaximoDeLineas", "1000", [N], EntregaDeCartera.K1 },
        { "Ajustes.TipoDeComprobante", "", [N], EntregaDeCartera.K1 },
        { "Libranza.CapacidadDeDescuento", "", [N], EntregaDeCartera.K2 },
        { "Libranza.VentanaDeGiroDias", "3", [N], EntregaDeCartera.K2 },
        { "Libranza.UmbralDeMoraDePagaduria", "", [N], EntregaDeCartera.K2 },
        { "Castigo.ExigeDeterioroTotal", "true", [N], EntregaDeCartera.K3 },
        { "Castigo.DiasMinimosDeMora", "", [N], EntregaDeCartera.K3 },
        { "Castigo.GestionesMinimas", "0", [N], EntregaDeCartera.K3 },
        { "Cobranza.ToleranciaDePromesa", "0", [N], EntregaDeCartera.K4 },
        // K4, bloque D (decisión del dueño del 2026-10-16): el tope del gasto de cobranza, sin valor sembrado (vacío = sin tope).
        { "Cobranza.TopeGasto.Porcentaje", "", [N], EntregaDeCartera.K4 },
        { "Cobranza.TopeGasto.ValorMaximo", "", [N], EntregaDeCartera.K4 },
        { "Cobranza.HorarioLunesAViernes", "07:00-19:00", [N], EntregaDeCartera.K1 },
        { "Cobranza.HorarioSabado", "08:00-15:00", [N], EntregaDeCartera.K1 },
        { "Cobranza.ContactosPorDia", "1", [N], EntregaDeCartera.K1 },
        { "AvisoPrevio.DiasMinimos", "20", [N], EntregaDeCartera.K4 },
        { "AvisoPrevio.UmbralDosComunicaciones", "", [N], EntregaDeCartera.K4 },
        { "Mensajes.Reintentos", "3", [N], EntregaDeCartera.K1 },
        { "Canales.UmbralDeFallas", "5", [N], EntregaDeCartera.K1 },
        { "Centrales.DiasDeVigenciaDeConsulta", "30", [N, L], EntregaDeCartera.K1 },
        { "Listas.UmbralDeCoincidenciaDeNombre", "0.90", [N], EntregaDeCartera.K1 },
        { "Documentos.Firmante.Nombre", "", [N], EntregaDeCartera.K1 },
        { "Documentos.Firmante.Cargo", "", [N], EntregaDeCartera.K1 },
        { "Documentos.PazYSalvoIncluyeCodeudas", "false", [N], EntregaDeCartera.K1 },
        { "Informes.RangosDeEdad", "30,60,90,180,360", [N], EntregaDeCartera.K1 },
        { "Informes.PuntosAlertaUsura", "2.0", [N], EntregaDeCartera.K1 },
        { "Informes.DiasCarteraVencida", "30", [N], EntregaDeCartera.K5 },
        { "Documentos.CertificadoTributario.SaldoIncluye", "Capital,InteresCorriente,InteresDeMora,OtrosCargos,MenosAnticipo", [N], EntregaDeCartera.K5 },
        { "Centrales.CodigosDeSuscriptor", "", [N], EntregaDeCartera.K5 },
        // Decisión del dueño del 2026-10-16: los rangos de mora de las centrales y el aviso previo a los codeudores.
        { "Centrales.RangosDeMora", "*=30,60,90,120,150,180|1", [N], EntregaDeCartera.K5 },
        // Decisión del dueño del 2026-10-18: la periodicidad del SICSES, informativa y propia de la cooperativa (vacía = la del documento).
        { "Sicses.MesesDeCorte", "", [N], EntregaDeCartera.K5 },
        { "Sicses.DiasDePlazo", "", [N], EntregaDeCartera.K5 },
        { "AvisoPrevio.IncluirCodeudores", "false", [N], EntregaDeCartera.K5 },
        // Feature 014 (T017; data-model §9.1, research C02, C26 y E15): captaciones y aportes, cada una desde su entrega.
        { "Retencion.TarifaAhorro", "0.07", [N, L], EntregaDeCartera.K8 },
        { "Retencion.TarifaCdat", "0.04", [N, L], EntregaDeCartera.K9 },
        { "Retencion.TarifaContractual", "", [N, L], EntregaDeCartera.K9 },
        { "Retencion.TarifaPermanente", "", [N, L], EntregaDeCartera.K8 },
        { "Retencion.UmbralDiarioUvt", "0.055", [N], EntregaDeCartera.K8 },
        { "Retencion.AlcanceDelUmbral", "ExceptTermDeposit", [N], EntregaDeCartera.K8 },
        { "Retencion.ComponenteInflacionarioAplica", "true", [N], EntregaDeCartera.K8 },
        // Fase 8 de la 014 (US5, research E94): el redondeo de la retención es parámetro.
        { "Retencion.Redondeo", "Peso", [N], EntregaDeCartera.K8 },
        { "Gmf.Tarifa", "0.004", [N], EntregaDeCartera.K8 },
        { "Gmf.TopeExencionUvt", "350", [N], EntregaDeCartera.K8 },
        { "Gmf.PoliticaDeExencion", "SingleMarkedAccount", [N], EntregaDeCartera.K8 },
        { "Gmf.HechosGeneradores", "{\"gravados\": [\"Withdrawal\", \"TransferToOtherHolder\", \"TransferBetweenDemandAndTermDeposit\", \"TermDepositRedemptionToAccount\", \"Cancellation\", \"DirectDebit\", \"DeceasedDelivery\", \"UnclaimedPayment\"], \"exentos\": [\"TransferBetweenSameHolderSavings\"]}", [N], EntregaDeCartera.K8 },
        // Decisión del dueño del 2026-10-18 (D54): el redondeo del GMF es parámetro.
        { "Gmf.Redondeo", "Peso", [N], EntregaDeCartera.K8 },
        // Decisiones del dueño del 2026-10-18 (D41, D44, D46): el retiro del asociado.
        { "Captaciones.OrdenDeFondosAlRetiro", "AportesPrimero", [N], EntregaDeCartera.K7 },
        { "Captaciones.MotivosDeRetiroDeAsociados", "{}", [N], EntregaDeCartera.K7 },
        { "Captaciones.DestinatariosReversoTardio", "", [N], EntregaDeCartera.K7 },
        // 2026-12-03 (pedido del dueño): el retiro del asociado se decide sin acta si la cooperativa lo dice.
        { "Captaciones.RetiroExigeActa", "true", [N], EntregaDeCartera.K7 },
        // Fase 13 de la 014 (US7, T182): la gracia de una cuota del contractual, por cooperativa o por línea.
        { "Captaciones.DiasDeGraciaDeCuotaContractual", "5", [N, L], EntregaDeCartera.K9 },
        // US15 (T216; research §24, E206): la tabla del fondo nace con los defectos del Decreto 976 de 2026, y el margen, la periodicidad y el riesgo de
        // liquidez (IRL y brecha).
        { "FondoDeLiquidez.PorcentajesPorCategoria", ParametrosDeCartera.DefectoDelFondoDeLiquidez, [N], EntregaDeCartera.K11 },
        { "FondoDeLiquidez.MargenDeAlerta", "0.05", [N], EntregaDeCartera.K11 },
        { "FondoDeLiquidez.Periodicidad", "Semanal", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.BandasIrl", "[15, 30, 60, 90]", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.BandasDeBrecha", "[30, 60, 90, 180, 270, 360, null]", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.UmbralIrl", "1", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.UmbralDePlanDeAjuste", "1.10", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.FraccionDeRetiroALaVista", "0.10", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.FraccionMensualDeRetiroDeAportes", "0.01", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.IndiceDeMora", "", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.DescuentosPorInstrumento", "{\"BankDeposit\": 0, \"TermInvestment\": 0.20, \"TrustFund\": 0.20, \"GovernmentBond\": 0.20, \"Other\": 0.20}", [N], EntregaDeCartera.K11 },
        { "Aportes.TopeCuotaFondoEmpleados", "0.10", [N], EntregaDeCartera.K7 },
        { "Aportes.FraccionMinima", "", [N], EntregaDeCartera.K7 },
        { "Aportes.LimiteParticipacionPersonaNatural", "", [N], EntregaDeCartera.K7 },
        { "Aportes.LimiteParticipacionPersonaJuridica", "", [N], EntregaDeCartera.K7 },
        { "Aportes.MinimoIrreducibleEntidad", "", [N], EntregaDeCartera.K7 },
        { "Aportes.VariasCuentasPorAsociado", "true", [N], EntregaDeCartera.K7 },
        { "Aportes.OrigenDeLaCuota", "DeLaLinea", [N], EntregaDeCartera.K7 },
        { "Riesgo.DescuentoAportesDeterioro", "false", [N], EntregaDeCartera.K7 },
        { "Captaciones.MayoriaDeEdadAnios", "18", [N], EntregaDeCartera.K7 },
        { "Captaciones.DiasMaximosFechaValor", "5", [N], EntregaDeCartera.K7 },
        { "Captaciones.DiasDeCanjePorClaseDeMedio", "{\"Check\": 3, \"*\": 0}", [N], EntregaDeCartera.K8 },
        { "Efectivo.UmbralDeclaracion", "", [N], EntregaDeCartera.K7 },
        { "Embargos.OrdenDeCuentas", "", [N], EntregaDeCartera.K8 },
        // US11 (T188, T189; research E156): el límite inembargable y la respuesta al juzgado.
        { "Embargos.ClasesProtegidas", "[\"Demand\", \"Contractual\", \"Permanent\"]", [N], EntregaDeCartera.K8 },
        { "Embargos.ClasesInembargables", "[]", [N], EntregaDeCartera.K8 },
        { "Embargos.AplicacionDelLimite", "{\"Court\": \"AllProtectedAccounts\", \"TaxAuthority\": \"OldestAccount\", \"OtherPublicEntity\": \"OldestAccount\"}", [N], EntregaDeCartera.K8 },
        { "Embargos.LimiteSoloPersonasNaturales", "true", [N], EntregaDeCartera.K8 },
        { "Embargos.DiasHabilesParaResponder", "3", [N], EntregaDeCartera.K8 },
        { "Embargos.PlantillasDeRespuesta", "{}", [N], EntregaDeCartera.K8 },
        // US13 (T196; research E175): los documentos al titular de captaciones.
        { "Documentos.CertificadoTributarioIncluyeAportes", "false", [N], EntregaDeCartera.K8 },
        { "Documentos.LeyendaCertificadoRetencion", "Certificado expedido por computador, sin firma autógrafa, según el artículo 1.6.1.12.12 del Decreto 1625 de 2016 (DUR tributario). Se expide conforme al artículo 381 del Estatuto Tributario.", [N], EntregaDeCartera.K8 },
        { "Documentos.TextosDeCaptaciones", "{}", [N], EntregaDeCartera.K8 },
        { "Documentos.PeriodicidadDeExtractos", "Mensual", [N], EntregaDeCartera.K8 },
        { "Documentos.LotesProgramados", "[]", [N], EntregaDeCartera.K8 },
        { "SeguroDeDepositos.RepartoDeCotitulares", "PartesIguales", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.RetirosALaVistaMetodo", "Automatico", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.DiasDeHistoriaDelRetiro", "365", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.ConfianzaDelRetiro", "0.95", [N], EntregaDeCartera.K11 },
        { "RiesgoDeLiquidez.ActivosLiquidosContables", "[]", [N], EntregaDeCartera.K11 },
        { "Captaciones.AnticipacionAvisoCambioDeTasaDias", "", [N], EntregaDeCartera.K8 },
        { "Captaciones.DiasPlazoDevolucionAportes", "", [N], EntregaDeCartera.K7 },
        // US12 (T203; research E190): la asamblea.
        { "Asamblea.BaseDeRevalorizacion", "AverageBalance", [N], EntregaDeCartera.K10 },
        { "Asamblea.Redondeo", "Peso", [N], EntregaDeCartera.K10 },
        { "Asamblea.SerieDelIpc", "ANUAL", [N], EntregaDeCartera.K10 },
        { "Asamblea.DestinoDeExcedentes", "Contributions", [N], EntregaDeCartera.K10 },
        { "Asamblea.ClaseDeAporteDeExcedentes", "Ordinary", [N], EntregaDeCartera.K10 },
        { "Asamblea.AmortizacionExcluyeDeudores", "true", [N], EntregaDeCartera.K10 },
        // Respuesta 89 B del dueño (E260): la retención en la fuente sobre lo que reparte la asamblea; arranca vacía (sin concepto no se retiene).
        { "Asamblea.Retencion.Concepto", "", [N], EntregaDeCartera.K10 },
        { "Asamblea.Retencion.TarifaRevalorizacion", "", [N], EntregaDeCartera.K10 },
        { "Asamblea.Retencion.TarifaExcedentes", "", [N], EntregaDeCartera.K10 },
        { "Asamblea.Retencion.BaseMinimaUvt", "", [N], EntregaDeCartera.K10 },
        { "Captaciones.DiasParaNoReclamados", "", [N], EntregaDeCartera.K10 },
        { "Fallecimiento.SoportesDeEntregaSinSucesion", "", [N], EntregaDeCartera.K10 },
        { "CuentasAbandonadas.TrasladoHabilitado", "false", [N], EntregaDeCartera.K10 },
        // US14 (T208, T209; research §23): el aviso previo de la inactividad y el plazo de las cuentas abandonadas.
        { "Captaciones.DiasDeAvisoPrevioDeInactividad", "30", [N], EntregaDeCartera.K10 },
        { "CuentasAbandonadas.DiasSinMovimiento", "1095", [N], EntregaDeCartera.K10 },
    };

    [Fact]
    public void El_modulo_es_LND_y_las_claves_no_llevan_el_prefijo_Cartera()
    {
        ParametrosDeCartera.Modulo.Should().Be("LND");
        ParametrosDeCartera.Definiciones.Should().OnlyContain(d => d.Modulo == "LND");
        ParametrosDeCartera.Definiciones.Should().NotContain(d => d.Clave.StartsWith("Cartera.", StringComparison.Ordinal), "CH36");
        ParametrosDeCartera.Definiciones.Select(d => d.Clave).Should().OnlyHaveUniqueItems()
            .And.BeEquivalentTo(Claves.Select(c => (string)c[0]));
    }

    [Theory]
    [MemberData(nameof(Claves))]
    public void Cada_clave_lleva_su_defecto_sus_ambitos_y_su_entrega(string clave, string defecto, ParameterScopeKind[] ambitos, EntregaDeCartera entrega)
    {
        var d = ParametrosDeCartera.Definiciones.Single(x => x.Clave == clave);

        d.DefectoSeguro.Should().Be(defecto);
        d.AmbitosAdmitidos.Should().BeEquivalentTo(ambitos);
        d.DisponibleDesde.Should().Be((EntregaDeModulo)entrega);
    }

    [Fact]
    public void Con_K11_vigente_se_ofrecen_todas_las_claves_hasta_K11()
    {
        // T0849: K2 habilita las claves Libranza.*; T0889 sube a K3 y T0910 le suma las Castigo.*; T0955 sube a K4 y T0969 a K5 (fase 19: el
        // extracto y el certificado tributario no traen claves nuevas); T1024 (fase 22) sube a K6a, con Riesgo.MesesFaltantesDiasFijos (T1027); T1058
        // (fase 23) sube a K6b, la última entrega, sin claves nuevas (los límites de vivienda son valores nacionales LIMITE, T1051).
        // La 014 (T225) sube de una vez a K11: las claves de captaciones se ofrecen todas.
        CatalogoDeCartera.EntregaVigente.Should().Be(EntregaDeCartera.K11);
        var posteriores = ParametrosDeCartera.Definiciones.Where(d => d.DisponibleDesde > (EntregaDeModulo)EntregaDeCartera.K6b).ToList();

        // Feature 014 (T017): las claves de captaciones y aportes existen desde ya con su entrega (K7 a K11) y no se ofrecen hasta que salga.
        // Fase 8 de la 014 (US5, research E94): 33 con Retencion.Redondeo; fase 13 (US7, T182): 34 con la gracia de la cuota del contractual;
        // fase 14 (US11, T188, T189): 40 con las seis de embargos; fase 15 (US13, T196): 44 con las cuatro de documentos; fase 16 (US12, T203): 50 con las seis de la asamblea;
        // fase 17 (US14, T208, T209): 52 con el aviso previo de la inactividad y el plazo de las cuentas abandonadas; fase 18 (US15, T216): 62 con el
        // margen y la periodicidad del fondo de liquidez y las ocho del riesgo de liquidez.
        // Respuesta 89 B (E260): 72 con las cuatro de la retención de la asamblea; 2026-11-24: 73 con Aportes.VariasCuentasPorAsociado y 74 con
        // Aportes.OrigenDeLaCuota; 2026-12-03: 75 con Captaciones.RetiroExigeActa.
        posteriores.Should().HaveCount(75).And.OnlyContain(d => d.DisponibleDesde >= (EntregaDeModulo)EntregaDeCartera.K7
            && d.DisponibleDesde <= (EntregaDeModulo)EntregaDeCartera.K11).And.OnlyContain(d => d.DisponibleEnLaEntrega());
        ParametrosDeCartera.Definiciones.Where(d => d.DisponibleDesde == (EntregaDeModulo)EntregaDeCartera.K6b).Should().BeEmpty("la vivienda no trae claves");
        ParametrosDeCartera.Definiciones.Where(d => d.DisponibleDesde == (EntregaDeModulo)EntregaDeCartera.K6a).Select(d => d.Clave).Should()
            .Equal(ParametrosDeCartera.RiesgoMesesFaltantesDiasFijos);
        ParametrosDeCartera.Definiciones.Single(d => d.Clave == ParametrosDeCartera.RiesgoMesesFaltantesDiasFijos).Should()
            .Match<IngenIA365ERP.Domain.Common.Parametros.DefinicionDeParametro>(d => d.DisponibleEnLaEntrega() && d.AdmiteVacio && d.PendienteDeValidar != null);
        // T0980 (fase 20): Informes.DiasCarteraVencida, pendiente de validar por la contadora; 2026-10-16: el saldo del certificado tributario y
        // (T1003, fase 21) los códigos de suscriptor de las centrales.
        ParametrosDeCartera.Definiciones.Where(d => d.DisponibleDesde == (EntregaDeModulo)EntregaDeCartera.K5).Select(d => d.Clave).Should()
            .Equal(ParametrosDeCartera.InformesDiasCarteraVencida, ParametrosDeCartera.DocumentosCertificadoTributarioSaldoIncluye,
                ParametrosDeCartera.CentralesCodigosDeSuscriptor, ParametrosDeCartera.CentralesRangosDeMora, ParametrosDeCartera.SicsesMesesDeCorte,
                ParametrosDeCartera.SicsesDiasDePlazo, ParametrosDeCartera.AvisoPrevioIncluirCodeudores);
        ParametrosDeCartera.Definiciones.Single(d => d.Clave == ParametrosDeCartera.CentralesRangosDeMora).PendienteDeValidar.Should().NotBeNull();
        ParametrosDeCartera.Definiciones.Single(d => d.Clave == ParametrosDeCartera.InformesDiasCarteraVencida).Should()
            .Match<IngenIA365ERP.Domain.Common.Parametros.DefinicionDeParametro>(d => d.DisponibleEnLaEntrega() && d.PendienteDeValidar != null);
        ParametrosDeCartera.Definiciones.Where(d => d.Clave.StartsWith("Libranza.", StringComparison.Ordinal)).Should().OnlyContain(d => d.DisponibleEnLaEntrega());
        ParametrosDeCartera.Definiciones.Where(d => d.Clave.StartsWith("Castigo.", StringComparison.Ordinal)).Should().HaveCount(3)
            .And.OnlyContain(d => d.DisponibleEnLaEntrega() && d.DisponibleDesde == (EntregaDeModulo)EntregaDeCartera.K3 && d.PendienteDeValidar != null);
        ParametrosDeCartera.Definiciones.Should().OnlyContain(d => d.DisponibleEnLaEntrega(), "K11 es la última entrega: no queda clave por ofrecer");
    }

    [Fact]
    public void El_prefijo_del_numero_del_cargo_masivo_es_vacio_de_fabrica_por_linea_y_cabe_en_el_numero()
    {
        // 2026-11-30 (pedido del dueño): vacío, el consecutivo de siempre; con «43-», el número del sistema anterior por vehículo.
        var d = ParametrosDeCartera.Definiciones.Single(x => x.Clave == ParametrosDeCartera.CargoMasivoPrefijoDelNumero);

        d.DefectoSeguro.Should().BeEmpty();
        d.AmbitosAdmitidos.Should().BeEquivalentTo([N, L]);
        d.DisponibleEnLaEntrega().Should().BeTrue();
        d.Interpretar("").Admitido.Should().BeTrue();
        d.Interpretar("43-").Admitido.Should().BeTrue();
        d.Interpretar("ABCDEFGH").Admitido.Should().BeTrue();
        d.Interpretar("ABCDEFGHI").Admitido.Should().BeFalse("con nueve caracteres el número ya no cabe en veinte");
        d.Interpretar("43 /").Admitido.Should().BeFalse();
    }

    [Fact]
    public void Abrir_una_cuenta_sin_autorizacion_bloquea_de_fabrica_y_solo_por_cooperativa()
    {
        // Feature 039: de fábrica, lo de siempre.
        var d = ParametrosDeCartera.Definiciones.Single(x => x.Clave == ParametrosDeCartera.AutorizacionesCuentaSinAutorizacion);

        d.DefectoSeguro.Should().Be(ParametrosDeCartera.CuentaSinAutorizacionBloquear);
        d.ValoresAdmitidos.Should().BeEquivalentTo([ParametrosDeCartera.CuentaSinAutorizacionBloquear, ParametrosDeCartera.CuentaSinAutorizacionAdvertir]);
        d.AmbitosAdmitidos.Should().BeEquivalentTo([N]);
        d.DisponibleEnLaEntrega().Should().BeTrue();
    }

    [Fact]
    public void El_catalogo_de_parametros_de_la_plataforma_incluye_el_de_Cartera()
    {
        CatalogoDeParametros.Todas.Where(d => d.Modulo == "LND").Should().HaveCount(ParametrosDeCartera.Definiciones.Count);
    }
}
