using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 013 (DT §7.6): ningún texto visible de Cartera muestra códigos técnicos ni el nombre del sistema
/// anterior. Molde: <c>TextosDeInventarioTests</c>.
///
/// <para>La lista nace vacía en el Setup (feature 013, T0007) y la llena cada historia con sus archivos de textos y pantallas (<c>Services/Cartera/TextosDeCartera.cs</c>, <c>Pages/Cartera</c>); con la lista vacía la prueba pasa porque no hay nada que violar.</para>
/// </summary>
public class TextosDeCarteraTests
{
    /// <summary>Archivos de textos y pantallas de Cartera (relativos a <c>src/</c>).</summary>
    private static readonly string[] Archivos =
    [
        // US2 (T0410–T0413): los textos de la originación.
        "Presentation/IngenIA365ERP.Shared/Services/Cartera/TextosDeOriginacion.cs",
        // US4 (T0508–T0510): los textos de los créditos, la liquidación, el libro y las corridas.
        "Presentation/IngenIA365ERP.Shared/Services/Cartera/TextosDeCreditos.cs",
        // US6 (T0602, T0603): lo que llega a Cartera y las reservas de número (la pantalla nombra permisos en sus PermissionGate, como las demás).
        "Presentation/IngenIA365ERP.Shared/Services/Cartera/TextosDeIntegracion.cs",
        // US10 (T0852): los textos de la libranza.
        "Presentation/IngenIA365ERP.Shared/Services/Cartera/TextosDeLibranza.cs",
        // Feature 014, US1 (T070): los textos de las captaciones y los aportes.
        "Presentation/IngenIA365ERP.Shared/Services/Cartera/TextosDeCaptaciones.cs",
        // Feature 024, fase 3 (2026-11-16): los textos del proceso de causación.
        "Presentation/IngenIA365ERP.Shared/Services/Cartera/TextosDeCausacion.cs",
    ];

    private static readonly (Regex Patron, string Que)[] Prohibidos =
    [
        (new Regex("SOLIDO", RegexOptions.Compiled | RegexOptions.IgnoreCase), "nombra el sistema anterior"),
        (new Regex("\"Lending\\.[A-Z]\\w*\\.[A-Z]\\w*\"", RegexOptions.Compiled), "muestra un código de error como texto"),
    ];

    /// <summary>
    /// US17 (T0265): los archivos de errores de esta fase. Ahí los códigos son el contrato (<c>Lending.Session.QuorumNotMet</c>), así que la
    /// regla mira los demás textos —los mensajes que lee la persona—: ninguno lleva un código ni el nombre del sistema anterior.
    /// </summary>
    private static readonly string[] ArchivosDeErrores =
    [
        "Core/IngenIA365ERP.Application/Lending/Common/ErroresDeGobierno.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/ErroresDeMensajesAlDeudor.cs",
        // US1 (T0341): líneas, usura, puntaje y equivalencias; y lo que alerta la réplica.
        "Core/IngenIA365ERP.Application/Lending/Configuration/ErroresDeLineasDeCredito.cs",
        "Core/IngenIA365ERP.Application/Lending/Configuration/EfectoDeReplicacionUsuraEnLineas.cs",
        "Core/IngenIA365ERP.Domain/Lending/Scoring/ModeloDePuntaje.cs",
        // US2 (bloque 6A): la originación, la concentración, el simulador y los grupos conectados; y la explicación del puntaje.
        "Core/IngenIA365ERP.Application/Lending/Origination/ErroresDeOriginacion.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/ValidacionDeConcentracion.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/SimulationQueries.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/ConnectedGroups/ConnectedGroupCommands.cs",
        "Core/IngenIA365ERP.Domain/Lending/Scoring/MotorDePuntaje.cs",
        // US2 (bloque 6B): decisiones, cupos, bloqueos, saldos de aportes, listas, re-escaneo y centrales.
        "Core/IngenIA365ERP.Application/Lending/Origination/ErroresDeDecisionesYCupos.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/DecisionSobreSolicitud.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/AsuntoDeActaDeSolicitud.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/AsuntoDeActaDeCupo.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/ConsultaDeListasDeCartera.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/ScreeningResultCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/ReEscaneoDeListas.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/CreditLimits/CreditLimitCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/CreditLimits/DecisionSobreCupo.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/CreditLimits/RevalidacionDeCupos.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/CreditLimits/DebtorBlockCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Origination/CreditLimits/ContributionBalanceCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Adapters/BureauQueryCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Attributions/RecordCreditDecisionCommand.cs",
        // US8 (bloque 13A, T0745): la carga de la migración, sus plantillas, cuadres, conciliación y aceptación.
        "Core/IngenIA365ERP.Application/Lending/Migration/MigrationErrors.cs",
        "Core/IngenIA365ERP.Application/Lending/Activation/ErroresDeActivacion.cs",
        "Core/IngenIA365ERP.Application/Lending/Migration/ImportMigrationPartCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/Migration/ApplyMigrationLoadCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/Migration/AcceptMigrationDifferencesCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/Migration/ConciliacionDeVentasDeMigracion.cs",
        "Core/IngenIA365ERP.Application/Lending/Migration/CargaVigenteDeCartera.cs",
        "Core/IngenIA365ERP.Application/Lending/Imports/DefinicionesDeMigracion.cs",
        // US8 (bloque 13B, T0747–T0752): los requisitos, los cobros provisionales, el nacimiento de lo del deudor y la activación.
        "Core/IngenIA365ERP.Application/Lending/Activation/RequisitosDeActivacion.cs",
        "Core/IngenIA365ERP.Application/Lending/Activation/ValidacionDeCobrosProvisionales.cs",
        "Core/IngenIA365ERP.Application/Lending/Activation/ReviewProvisionalCollectionsCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/Activation/NacimientoDeLoDelDeudorMigrado.cs",
        "Core/IngenIA365ERP.Application/Lending/Activation/ActivateLendingCommand.cs",
        // US13 (bloque 14A, T0788): los documentos al deudor, sus leyendas y lo que dice la entrega por correo.
        "Core/IngenIA365ERP.Application/Lending/Documents/DocumentErrors.cs",
        "Core/IngenIA365ERP.Application/Lending/Documents/IDocumentoDeCarteraRenderer.cs",
        "Core/IngenIA365ERP.Application/Lending/Documents/ConstructorDeDocumentosDeCartera.cs",
        "Core/IngenIA365ERP.Application/Lending/Documents/SendLendingDocumentCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/Documents/AnulacionDeDocumentosPorReverso.cs",
        // K2 (US10, bloque B; T0848): los errores de la libranza y los textos que lee la persona (avisos, alertas, plantilla, informes).
        "Core/IngenIA365ERP.Application/Lending/Payroll/ErroresDeLibranza.cs",
        "Core/IngenIA365ERP.Application/Lending/Payroll/Results/SeguimientoDeNoAplicados.cs",
        "Core/IngenIA365ERP.Application/Lending/Payroll/Results/ConsumoDeLibranza.cs",
        "Core/IngenIA365ERP.Application/Lending/Payroll/Tasks/TareasDeLibranza.cs",
        "Core/IngenIA365ERP.Application/Lending/Payroll/Transfers/TransferLoanPayrollCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/Imports/PayrollAgreementsTemplate.cs",
        "Core/IngenIA365ERP.Application/Lending/Reports/Vistas/PayrollReportQueries.cs",
        // K3 (US11, bloque B; T0888): los errores de novedades, condonaciones y eventos del deudor y los textos que lee la persona (motivos,
        // efectos, asuntos de acta, el informe de reestructurados).
        "Core/IngenIA365ERP.Application/Lending/Novelties/ErroresDeNovedades.cs",
        "Core/IngenIA365ERP.Application/Lending/Novelties/RequestLoanNoveltyCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/Novelties/ApplyLoanNoveltyCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/Novelties/DecisionSobreNovedad.cs",
        "Core/IngenIA365ERP.Application/Lending/Waivers/CondonacionesDeCartera.cs",
        "Core/IngenIA365ERP.Application/Lending/Waivers/RequestWaiverCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/Waivers/DecisionSobreCondonacion.cs",
        "Core/IngenIA365ERP.Application/Lending/Waivers/WaiverQueries.cs",
        "Core/IngenIA365ERP.Application/Lending/DebtorEvents/ErroresDeEventosDelDeudor.cs",
        "Core/IngenIA365ERP.Application/Lending/DebtorEvents/DebtorEventCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/DebtorEvents/InsuranceClaimAndInsolvencyCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Reports/Vistas/RestructuredReportQuery.cs",
        "Core/IngenIA365ERP.Domain/Entities/Lending/Operations/LoanNovelty.cs",
        "Core/IngenIA365ERP.Domain/Entities/Lending/Operations/Waiver.cs",
        "Core/IngenIA365ERP.Domain/Lending/Replay/NovedadEnLaReconstruccion.cs",
        // K3 (US14, bloque B; T0914): los errores y los textos del castigo, de la evaluación de cartera y de la vista de la cartera castigada.
        "Core/IngenIA365ERP.Application/Lending/WriteOffs/ErroresDeCastigo.cs",
        "Core/IngenIA365ERP.Application/Lending/WriteOffs/CastigosDeCartera.cs",
        "Core/IngenIA365ERP.Application/Lending/WriteOffs/WriteOffBatchCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/WriteOffs/AsuntoDeLoteDeCastigo.cs",
        "Core/IngenIA365ERP.Application/Lending/WriteOffs/ApplyWriteOffBatchCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/WriteOffs/RegisterWriteOffSupervisorReportCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/Risk/Evaluations/EvaluacionesDeCartera.cs",
        "Core/IngenIA365ERP.Application/Lending/Risk/Evaluations/PortfolioEvaluationCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Risk/Evaluations/AsuntoDeEvaluacionDeCartera.cs",
        "Core/IngenIA365ERP.Application/Lending/Reports/Vistas/ChargeOffsReportQuery.cs",
        "Core/IngenIA365ERP.Domain/Entities/Lending/Operations/WriteOffBatch.cs",
        "Core/IngenIA365ERP.Domain/Entities/Lending/Risk/PortfolioEvaluation.cs",
        "Core/IngenIA365ERP.Domain/Lending/Risk/RequisitosDeCastigo.cs",
        // K4 (US12, bloque B; T0954): los errores de la cobranza y los textos que lee la persona (alertas del ciclo, variables de los mensajes,
        // asuntos de las vistas, motivos de las entradas de etapa).
        "Core/IngenIA365ERP.Application/Lending/Collections/ErroresDeCobranza.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/CobranzaDelCicloDiario.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/Stages/CollectionStageCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/Stages/RegisterMigratedCollectionStagesCommand.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/Assignments/CollectorAssignmentCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/Actions/CollectionActionCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/Agreements/PaymentAgreementCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/Legal/LegalProcessCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/Fees/CollectionFeeCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/Campaigns/MessageCampaignCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/PriorNotices/PriorNoticeCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Collections/Claims/CreditReportClaimCommands.cs",
        "Core/IngenIA365ERP.Application/Lending/Reports/Vistas/CollectionReportQueries.cs",
        "Core/IngenIA365ERP.Domain/Lending/Collections/GastoDeCobranza.cs",
        "Core/IngenIA365ERP.Domain/Entities/Lending/Collections/PaymentAgreement.cs",
        "Core/IngenIA365ERP.Domain/Entities/Lending/Collections/LegalProcess.cs",
        "Core/IngenIA365ERP.Domain/Entities/Lending/Collections/MessageCampaign.cs",
        // Feature 024, fase 3 (2026-11-16): los errores y los textos del proceso de causación (motivos de exclusión, bloqueos, la fuente de la
        // aprobación) y del rango por periodicidad.
        "Core/IngenIA365ERP.Application/Lending/AccrualProcesses/ErroresDeProcesosDeCausacion.cs",
        "Core/IngenIA365ERP.Application/Lending/AccrualProcesses/ContabilizacionDeLoCausado.cs",
        "Core/IngenIA365ERP.Application/Lending/AccrualProcesses/ProcesosDeCausacion.cs",
        "Core/IngenIA365ERP.Application/Lending/AccrualProcesses/FuenteDeAprobacionDeCausacion.cs",
        "Core/IngenIA365ERP.Domain/Lending/AccrualProcesses/PeriodoDeCausacion.cs",
        "Core/IngenIA365ERP.Domain/Entities/Lending/Operations/AccrualProcess.cs",
    ];

    private static readonly Regex Literal = new("\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Compiled);

    private static readonly Regex SoloCodigo = new(@"^[A-Za-z]+(\.[A-Za-z0-9]+)+$", RegexOptions.Compiled);

    private static readonly Regex CodigoEnTexto = new(@"\b(Lending|Approvals|Generic|Catalogo|Core)\.[A-Z]\w*\.[A-Z]\w*", RegexOptions.Compiled);

    [Fact]
    public void Los_mensajes_de_error_de_Cartera_no_muestran_codigos_ni_el_sistema_anterior()
    {
        var infracciones = new List<string>();
        foreach (var archivo in ReglaSobreFuente.ArchivosNombrados(ArchivosDeErrores))
        {
            var texto = FuenteSinComentarios.Leer(archivo);
            foreach (Match m in Literal.Matches(texto))
            {
                var valor = m.Groups[1].Value;
                if (SoloCodigo.IsMatch(valor)) continue;
                if (valor.Contains("SOLIDO", StringComparison.OrdinalIgnoreCase)) infracciones.Add($"{Path.GetFileName(archivo)}: «{valor}» nombra el sistema anterior");
                if (CodigoEnTexto.IsMatch(valor)) infracciones.Add($"{Path.GetFileName(archivo)}: «{valor}» muestra un código");
            }
        }
        ReglaSobreFuente.SinInfracciones(infracciones, "Mensajes de error de Cartera con códigos o el nombre del sistema anterior (§7.6)");
    }

    /// <summary>
    /// Fase 24 (T1063; FR-144, T98): todo lo que la persona lee de Cartera —pantallas de <c>Pages/Cartera</c>, <c>Pages/CarteraFinanciera</c>,
    /// <c>Pages/Contabilidad/Cartera</c>, sus textos y clientes (<c>Services/Cartera</c>), el menú, el manual en línea
    /// (<c>ManualCatalogo</c>), el centro de reportes, las plantillas de importación y los layouts regulatorios (en <c>Application/Lending</c>, con sus
    /// JSON), los mensajes de error y el motor (<c>Domain/Lending</c>), las semillas de Cartera (plantillas de mensaje sembradas, tipos de hecho), los
    /// documentos al deudor (<c>DocumentosDeCarteraReport</c>) y los manuales <c>docs/manual/cartera*.md</c>— no nombra el sistema anterior. En el
    /// código se miran las líneas que no son comentario; en las pantallas, los JSON y los manuales, todo el texto.
    /// </summary>
    private static readonly string[] CarpetasVisibles =
    [
        "Presentation/IngenIA365ERP.Shared/Pages/Cartera",
        "Presentation/IngenIA365ERP.Shared/Pages/CarteraFinanciera",
        "Presentation/IngenIA365ERP.Shared/Pages/Contabilidad/Cartera",
        // Feature 036 (T420): los impresos, los avisos y los títulos del Estado de cuenta salieron de su página a esta carpeta.
        "Presentation/IngenIA365ERP.Shared/Components/Cartera",
        "Presentation/IngenIA365ERP.Shared/Services/Cartera",
        "Core/IngenIA365ERP.Application/Lending",
        "Core/IngenIA365ERP.Domain/Lending",
        // Feature 014 (T232): las rutas de Cartera (sus mensajes llegan a la pantalla) y los documentos de captaciones.
        "Presentation/IngenIA365ERP.API/Endpoints/Lending",
        "Presentation/IngenIA365ERP.API/Reports/Captaciones",
    ];

    private static readonly string[] ArchivosVisibles =
    [
        "Presentation/IngenIA365ERP.Shared/Layout/NavMenu.razor",
        "Presentation/IngenIA365ERP.Shared/Services/Manual/ManualCatalogo.cs",
        "Presentation/IngenIA365ERP.Shared/Pages/CentroReportes.razor",
        "Presentation/IngenIA365ERP.API/Reports/DocumentosDeCarteraReport.cs",
        "Infrastructure/IngenIA365ERP.Persistence/Seeding/Parametric/LendingMessageTemplatesSeeder.cs",
    ];

    private static readonly Regex SistemaAnterior = new(@"\bs[oó]lido\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    [Fact]
    public void Nada_de_lo_que_se_lee_de_Cartera_nombra_el_sistema_anterior()
    {
        var root = RepoPath.FindRepoRoot();
        var codigo = CarpetasVisibles.SelectMany(c => ReglaSobreFuente.ArchivosEn([c]))
            .Concat(ReglaSobreFuente.ArchivosNombrados(ArchivosVisibles))
            .Concat(ReglaSobreFuente.ArchivosEn(["Infrastructure/IngenIA365ERP.Persistence/Seeding"]).Where(a => Path.GetFileName(a).StartsWith("Lending", StringComparison.Ordinal)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var textos = CarpetasVisibles.SelectMany(c => ReglaSobreFuente.ArchivosEn([c], "*.razor").Concat(ReglaSobreFuente.ArchivosEn([c], "*.json")))
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "docs", "manual"), "cartera*.md"))
            .ToList();
        Assert.Contains(codigo, a => a.EndsWith("ManualCatalogo.cs", StringComparison.Ordinal));
        Assert.Contains(codigo, a => a.EndsWith("CatalogoDePlantillasDeCartera.cs", StringComparison.Ordinal));
        Assert.Contains(textos, a => a.EndsWith(".json", StringComparison.Ordinal) && a.Contains("Regulatory", StringComparison.Ordinal));
        Assert.Contains(textos, a => Path.GetFileName(a) == "cartera.md");

        var infracciones = ReglaSobreFuente.Infracciones(codigo, [(SistemaAnterior, "nombra el sistema anterior")]);
        infracciones.AddRange(textos
            .SelectMany(a => File.ReadAllLines(a).Select((l, i) => (Archivo: a, Linea: l, Numero: i + 1)))
            .Where(x => SistemaAnterior.IsMatch(x.Linea))
            .Select(x => $"{ReglaSobreFuente.Relativo(root, x.Archivo)}:{x.Numero}: nombra el sistema anterior"));
        ReglaSobreFuente.SinInfracciones(infracciones, "Un texto de Cartera nombra el sistema anterior (FR-144, T98)");
    }

    [Fact]
    public void Los_textos_de_Cartera_no_muestran_codigos_ni_el_sistema_anterior()
    {
        var infracciones = ReglaSobreFuente.Infracciones(ReglaSobreFuente.ArchivosNombrados(Archivos), Prohibidos);
        ReglaSobreFuente.SinInfracciones(infracciones, "Textos de Cartera con códigos técnicos o el nombre del sistema anterior (§7.6)");
    }
}
