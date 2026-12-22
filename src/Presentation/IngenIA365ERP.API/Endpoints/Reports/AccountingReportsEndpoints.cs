using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Reports;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Accounting.Reports.AuxiliarPorUsuario;
using IngenIA365ERP.Application.Common.Interfaces;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Reports;

/// <summary>
/// Consultas e informes contables (feature 009 E2, contracts/api.md §8): una ruta por vista bajo
/// <c>/api/reports/accounting/{vista}</c>, todas con los mismos filtros combinables en la query
/// string (<see cref="FiltrosDeInforme"/>) y <c>format=json|xlsx|pdf|docx</c>. La pantalla pide
/// <c>json</c> con <c>Accounting.Reports.View</c>; un archivo exige además
/// <c>Accounting.Reports.Export</c>, que sólo se mira cuando <c>format</c> lo pide
/// (<see cref="PermissionAuthorizationExtensions.RequirePermissionWhenExporting"/>). La entrega
/// —tabla o archivo, error con el sobre— es la misma que la de nómina: <see cref="EntregaDeInformes"/>.
/// La auditoría de la exportación la emite cada handler, que es quien sabe cuántas filas salieron.
/// </summary>
public class AccountingReportsEndpoints : ICarterModule
{
    /// <summary>
    /// Los filtros tal como llegan por la query string (camelCase, mismos nombres que
    /// <see cref="FiltrosDeInforme"/>). Es una clase con <c>set</c> porque <c>[AsParameters]</c>
    /// exige un tipo que pueda poblar propiedad a propiedad; el record inmutable de Application
    /// se arma después con <see cref="ToFiltros"/>.
    /// </summary>
    public sealed class FiltrosQuery
    {
        public DateOnly? From { get; set; }
        public DateOnly? To { get; set; }
        public string? AccountFrom { get; set; }
        public string? AccountTo { get; set; }
        public Guid? AccountPublicId { get; set; }
        /// <summary>Código de rubro NIIF: las cuentas del rubro y de sus descendientes (el clic en un estado financiero llega con esto).</summary>
        public string? NiifItem { get; set; }
        public Guid? Person { get; set; }
        public Guid? CostCenter { get; set; }
        public Guid? Branch { get; set; }
        public string? CrossDocument { get; set; }
        public string? VoucherType { get; set; }
        public string? Origin { get; set; }
        public string? User { get; set; }
        public int? Level { get; set; }
        public bool? WithThirdParties { get; set; }
        public bool? IncludeClosing { get; set; }
        /// <summary>Libro auxiliar: la lista plana de cuentas de movimiento y sus líneas (2026-11-15).</summary>
        public bool? OnlyMovement { get; set; }
        /// <summary>Libro auxiliar: columnas opcionales de las líneas, separadas por coma.</summary>
        public string? Columns { get; set; }
        /// <summary>Libro auxiliar (2026-12-20): en la raíz, los movimientos de cada cuenta del filtro, agrupados por cuenta.</summary>
        public bool? ShowEntries { get; set; }
        /// <summary>Balance de prueba (2026-11-29): <c>debit-credit</c> o <c>nature</c> (defecto).</summary>
        public string? Presentation { get; set; }
        public bool? OnlyContrary { get; set; }
        public bool? IncludeZero { get; set; }
        /// <summary>2026-12-21, la presentación (<see cref="PresentedReportQuery"/>): <c>units</c> (defecto), <c>thousands</c> o <c>millions</c>.</summary>
        public string? Unit { get; set; }
        /// <summary>Acumulado desde enero del año de <c>to</c>.</summary>
        public bool? Accumulated { get; set; }
        /// <summary><c>none</c>, <c>previous-year</c>, <c>previous-period</c> o <c>custom</c> (con <c>compareFrom</c> y <c>compareTo</c>).</summary>
        public string? Compare { get; set; }
        public DateOnly? CompareFrom { get; set; }
        public DateOnly? CompareTo { get; set; }
        /// <summary>La tabla de la pantalla con el diseño del archivo.</summary>
        public bool? Executive { get; set; }
        public string? Format { get; set; }

        public FiltrosDeInforme ToFiltros() => new()
        {
            From = From,
            To = To,
            AccountFrom = AccountFrom,
            AccountTo = AccountTo,
            AccountPublicId = AccountPublicId,
            NiifItem = NiifItem,
            Person = Person,
            CrossDocument = CrossDocument,
            CostCenter = CostCenter,
            Branch = Branch,
            VoucherType = VoucherType,
            Origin = Origin,
            User = User,
            Level = Level,
            WithThirdParties = WithThirdParties ?? false,
            IncludeClosing = IncludeClosing ?? false,
            OnlyMovement = OnlyMovement ?? false,
            Columns = Columns,
            ShowEntries = ShowEntries ?? false,
            Presentation = Presentation,
            OnlyContrary = OnlyContrary ?? false,
            IncludeZero = IncludeZero ?? false,
            Unit = Unit,
            Accumulated = Accumulated ?? false,
            Compare = Compare,
            CompareFrom = CompareFrom,
            CompareTo = CompareTo,
            Executive = Executive ?? false,
            Format = Format,
        };
    }

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reports/accounting")
            .WithTags("Accounting Reports")
            .RequireAuthorization();

        // FR-035: qué sucursales ve quien consulta, para que la pantalla diga por qué un informe sale vacío.
        group.MapGet("/branch-scope", async (ISender sender, CancellationToken ct) => await sender.Send(new MiAlcanceDeSucursalQuery(), ct))
            .WithName("Reportes_Contabilidad_BranchScope")
            .RequirePermission("Accounting.Reports.View");

        // Feature 037 (2026-12-19): el auxiliar por usuario y módulo. Los filtros comunes llegan en FiltrosQuery (columns = las columnas
        // opcionales del detalle; sin ella, las de por defecto) y los propios por nombre. `options` da los módulos y los usuarios del rango.
        group.MapGet("/user-module-ledger", async ([AsParameters] FiltrosQuery q, string? accounts, string? users, string? modules, string? modulesMode,
                string? groupBy, string? detail, string? summaries, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new UserModuleLedgerQuery(new FiltrosDelAuxiliar
                {
                    Comunes = q.ToFiltros() with { Columns = null },
                    Accounts = accounts, Users = users, Modules = modules, ModulesMode = modulesMode,
                    GroupBy = groupBy, Detail = detail, Columns = q.Columns, Summaries = EsSi(summaries),
                }), ct), q.Format, "auxiliar-por-usuario-y-modulo"))
            .WithName("Reportes_Contabilidad_UserModuleLedger")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/user-module-ledger/options", async (DateOnly? from, DateOnly? to, ISender sender, CancellationToken ct) =>
                EntregaDeInformes.EntregarDatos(await sender.Send(new UserModuleLedgerOptionsQuery(from, to), ct)))
            .WithName("Reportes_Contabilidad_UserModuleLedgerOptions")
            .RequirePermission("Accounting.Reports.View");

        // Feature 039, D3: las facturas de servicios con su estado, la DIAN y los eventos RADIAN que faltan.
        group.MapGet("/service-invoices", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new ServiceInvoicesReportQuery(q.ToFiltros()), ct), q.Format, "facturas-de-servicios"))
            .WithName("Reportes_Contabilidad_ServiceInvoices")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        // ---- Libros (US5) ----
        group.MapGet("/trial-balance", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.Balance, q.ToFiltros(), f => new TrialBalanceQuery(f)), ct), q.Format, "balance-de-prueba"))
            .WithName("Reportes_Contabilidad_TrialBalance")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        // 2026-11-27 (pedido del dueño): el balance de prueba con cada auxiliar abierto en plano por tercero, documento cruce y centro de costo,
        // y los saldos de una cuenta (o rango) con el mismo detalle; la cuenta es obligatoria en el segundo.
        group.MapGet("/trial-balance-detailed", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.BalanceDetallado, q.ToFiltros(), f => new DetailedTrialBalanceQuery(f, false)), ct), q.Format, "balance-de-prueba-detallado"))
            .WithName("Reportes_Contabilidad_TrialBalanceDetailed")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/account-balances", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.BalanceDetallado, q.ToFiltros(), f => new DetailedTrialBalanceQuery(f, true)), ct), q.Format, "saldos-por-cuenta"))
            .WithName("Reportes_Contabilidad_AccountBalances")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        // El libro auxiliar interactivo: `node` (tipo:clave) dice desde dónde se profundiza; sin él, las clases.
        group.MapGet("/ledger", async ([AsParameters] FiltrosQuery q, string? node, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.LibroAuxiliar, q.ToFiltros(), f => new LedgerQuery(f, node)), ct), q.Format, "libro-auxiliar"))
            .WithName("Reportes_Contabilidad_Ledger")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/journal", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.LibroDiario, q.ToFiltros(), f => new JournalQuery(f)), ct), q.Format, "libro-diario"))
            .WithName("Reportes_Contabilidad_Journal")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/general-ledger", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.LibroMayor, q.ToFiltros(), f => new GeneralLedgerQuery(f)), ct), q.Format, "libro-mayor-y-balances"))
            .WithName("Reportes_Contabilidad_GeneralLedger")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/voucher-list", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.RelacionDeComprobantes, q.ToFiltros(), f => new VoucherListQuery(f)), ct), q.Format, "relacion-de-comprobantes"))
            .WithName("Reportes_Contabilidad_VoucherList")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        // ---- Terceros y documentos cruce ----
        group.MapGet("/third-party-statement", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.Tercero, q.ToFiltros(), f => new ThirdPartyStatementQuery(f)), ct), q.Format, "estado-de-cuenta-tercero"))
            .WithName("Reportes_Contabilidad_ThirdPartyStatement")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/pending-documents", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.DocumentosPendientes, q.ToFiltros(), f => new PendingDocumentsQuery(f)), ct), q.Format, "documentos-pendientes"))
            .WithName("Reportes_Contabilidad_PendingDocuments")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/daily-average", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.SaldoDiario, q.ToFiltros(), f => new DailyAverageBalanceQuery(f)), ct), q.Format, "saldo-diario-promedio"))
            .WithName("Reportes_Contabilidad_DailyAverage")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        // ---- Estados financieros (FR-047) ----
        group.MapGet("/financial-position", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.SituacionFinanciera, q.ToFiltros(), f => new FinancialPositionQuery(f)), ct), q.Format, "estado-de-situacion-financiera"))
            .WithName("Reportes_Contabilidad_FinancialPosition")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/income-statement", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.Resultados, q.ToFiltros(), f => new IncomeStatementQuery(f)), ct), q.Format, "estado-de-resultados"))
            .WithName("Reportes_Contabilidad_IncomeStatement")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/equity-changes", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.CambiosEnElPatrimonio, q.ToFiltros(), f => new EquityChangesQuery(f)), ct), q.Format, "cambios-en-el-patrimonio"))
            .WithName("Reportes_Contabilidad_EquityChanges")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/cash-flow", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.FlujoDeEfectivo, q.ToFiltros(), f => new CashFlowQuery(f)), ct), q.Format, "flujo-de-efectivo"))
            .WithName("Reportes_Contabilidad_CashFlow")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        // ---- Ejecución presupuestal (US9) ----
        // `year` y `month` son propios de esta vista (contracts/api.md §10). Si no vienen, el mes
        // en curso según el reloj de la aplicación; el «último cerrado» lo decide quien consulta.
        group.MapGet("/budget-execution", async ([AsParameters] FiltrosQuery q, int? year, int? month, ISender sender, IDateTimeService clock, CancellationToken ct) =>
            {
                var hoy = DateOnly.FromDateTime(clock.UtcNow);
                var consulta = new PresentedReportQuery(VistaContable.Presupuesto, q.ToFiltros(), f => new BudgetExecutionQuery(year ?? hoy.Year, month ?? hoy.Month, f));
                return await EntregaDeInformes.EntregarAsync(await sender.Send(consulta, ct), q.Format, "ejecucion-presupuestal");
            })
            .WithName("Reportes_Contabilidad_BudgetExecution")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        // ---- Activos fijos y diferidos (feature 009 E4, US12) ----
        // Del filtro común sólo cuentan sucursal y centro; includeRetired suma los dados de baja.
        group.MapGet("/assets", async ([AsParameters] FiltrosQuery q, bool? includeRetired, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.Activos, q.ToFiltros(), f => new Application.Accounting.Assets.FixedAssetsReportQuery(f, includeRetired ?? false)), ct), q.Format, "activos-fijos"))
            .WithName("Reportes_Contabilidad_Assets")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        // ---- Impuestos (feature 009 E4, US10) ----
        group.MapGet("/withholdings", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.Impuestos, q.ToFiltros(), f => new TaxReportQuery(ImpuestosDeLaVista.Retenciones, f)), ct), q.Format, "retenciones"))
            .WithName("Reportes_Contabilidad_Withholdings")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/vat", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.Impuestos, q.ToFiltros(), f => new TaxReportQuery(ImpuestosDeLaVista.Iva, f)), ct), q.Format, "iva"))
            .WithName("Reportes_Contabilidad_Vat")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/ica", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.Impuestos, q.ToFiltros(), f => new TaxReportQuery(ImpuestosDeLaVista.Ica, f)), ct), q.Format, "ica"))
            .WithName("Reportes_Contabilidad_Ica")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");

        group.MapGet("/gmf", async ([AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.Impuestos, q.ToFiltros(), f => new TaxReportQuery(ImpuestosDeLaVista.Gmf, f)), ct), q.Format, "gmf"))
            .WithName("Reportes_Contabilidad_Gmf")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");


        group.MapGet("/tax-form/{code}", async (string code, [AsParameters] FiltrosQuery q, ISender sender, CancellationToken ct) =>
                await EntregaDeInformes.EntregarAsync(await sender.Send(new PresentedReportQuery(VistaContable.Formulario, q.ToFiltros(), f => new TaxFormSummaryQuery(code, f)), ct), q.Format, $"formulario-{code}"))
            .WithName("Reportes_Contabilidad_TaxForm")
            .RequirePermission("Accounting.Reports.View")
            .RequirePermissionWhenExporting("Accounting.Reports.Export");
    }

    /// <summary>
    /// Feature 037: «summaries» llega como 1 o true (las vistas y las direcciones de la pantalla usaban 1). Un <c>bool?</c> de Minimal API
    /// rechaza el 1 con 400 antes del validador, así que se lee como texto.
    /// </summary>
    private static bool EsSi(string? valor) => valor is not null
        && (valor == "1" || valor.Equals("true", StringComparison.OrdinalIgnoreCase) || valor.Equals("si", StringComparison.OrdinalIgnoreCase));
}
