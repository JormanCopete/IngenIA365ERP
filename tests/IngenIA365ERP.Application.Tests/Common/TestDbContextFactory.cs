using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Entities.Approvals.Transactions;
using IngenIA365ERP.Domain.Entities.Approvals;
using IngenIA365ERP.Domain.Entities.Alerts;
using IngenIA365ERP.Domain.Entities.Audit;
using IngenIA365ERP.Domain.Entities.Compliance;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Debit;
using IngenIA365ERP.Domain.Entities.Integration;
using IngenIA365ERP.Domain.Entities.Integration.Transactions;
using IngenIA365ERP.Domain.Entities.Accounting.Inventory;
using IngenIA365ERP.Domain.Entities.Inventory;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Entities.Payroll;
using IngenIA365ERP.Domain.Entities.Security;
using IngenIA365ERP.Domain.Entities.Web;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Tests.Common;

/// <summary>
/// DbContext en memoria limitado a las entidades que los handlers de US1 tocan.
/// El resto de la superficie de <see cref="IApplicationDbContext"/> se materializa
/// con lazy <see cref="LazyDbSet{T}"/> que ignoran al modelo si jamás se acceden,
/// permitiendo a InMemory descubrir solo entidades simples sin colisión.
/// </summary>
public sealed class TestApplicationDbContext : Microsoft.EntityFrameworkCore.DbContext, IApplicationDbContext
{
    public TestApplicationDbContext(DbContextOptions<TestApplicationDbContext> options) : base(options) { }

    /// <summary>
    /// Feature 017: como <c>ApplicationDbContext</c>, toda persona que entra o cambia de documento sale
    /// con su usuario derivado. Sin esto las personas sembradas por las pruebas quedaban con usuario
    /// vacío y la búsqueda por usuario (unicidad, consumidor final) no las encontraba.
    /// </summary>
    private void DerivarUsuarioDePersonas()
    {
        foreach (var entry in ChangeTracker.Entries<IngenIA365ERP.Domain.Entities.Core.Person>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Entity.Username = IngenIA365ERP.Domain.Common.Identidad.UsuarioDeDocumento.DerivarParaPersona(entry.Entity.IdType, entry.Entity.TaxId);
                // Feature 022 (T011): como ApplicationDbContext, el texto de búsqueda se recalcula al guardar.
                entry.Entity.RecalcularTextoDeBusqueda();
            }
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        DerivarUsuarioDePersonas();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <summary>
    /// 2026-12-14: para simular otro proceso que escribe la fila entre la lectura y el guardado. Si devuelve una excepción, el guardado la
    /// lanza sin escribir nada.
    /// </summary>
    public Func<Exception?>? AntesDeGuardar { get; set; }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        if (AntesDeGuardar?.Invoke() is { } falla) throw falla;
        DerivarUsuarioDePersonas();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public void DescartarCambios() => ChangeTracker.Clear();

    public void DescartarCambiosSalvo(params object[] conservar)
    {
        ChangeTracker.Clear();
        foreach (var entidad in conservar.Distinct(ReferenceEqualityComparer.Instance)) Attach(entidad!);
    }

    // === Auth-related, sí registradas ===
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<LoginAttempt> LoginAttempts => Set<LoginAttempt>();
    public DbSet<UserTenantAssignment> UserTenantAssignments => Set<UserTenantAssignment>();
    public DbSet<UserBranchAssignment> UserBranchAssignments => Set<UserBranchAssignment>();
    public DbSet<PasswordPolicy> PasswordPolicies => Set<PasswordPolicy>();
    public DbSet<PasswordHistory> PasswordHistory => Set<PasswordHistory>();
    public DbSet<MfaBackupCode> MfaBackupCodes => Set<MfaBackupCode>();
    public DbSet<MfaResetRequest> MfaResetRequests => Set<MfaResetRequest>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationDeliveryFailure> NotificationDeliveryFailures => Set<NotificationDeliveryFailure>();
    public DbSet<HabeasDataPolicyVersion> HabeasDataPolicyVersions => Set<HabeasDataPolicyVersion>();
    public DbSet<HabeasDataConsent> HabeasDataConsents => Set<HabeasDataConsent>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    // Feature 041: el asistente.
    public DbSet<IngenIA365ERP.Domain.Entities.Assistant.AssistantConversation> AssistantConversations => Set<IngenIA365ERP.Domain.Entities.Assistant.AssistantConversation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Assistant.AssistantMessage> AssistantMessages => Set<IngenIA365ERP.Domain.Entities.Assistant.AssistantMessage>();
    public DbSet<IngenIA365ERP.Domain.Entities.Assistant.AssistantFeedback> AssistantFeedback => Set<IngenIA365ERP.Domain.Entities.Assistant.AssistantFeedback>();
    // Feature 012 (T13): claves de idempotencia de IdempotencyBehavior.
    public DbSet<OperationKey> OperationKeys => Set<OperationKey>();
    public DbSet<BackgroundLease> BackgroundLeases => Set<BackgroundLease>();
    public DbSet<HeldEmail> HeldEmails => Set<HeldEmail>();
    public DbSet<HeldEmailAttachment> HeldEmailAttachments => Set<HeldEmailAttachment>();
    // Feature 012 (T37, T38): auditoria de los modulos encadenados.
    public DbSet<AuditOutboxEntry> AuditOutbox => Set<AuditOutboxEntry>();
    public DbSet<AuditChainHead> AuditChainHeads => Set<AuditChainHead>();
    public DbSet<AuditAnchor> AuditAnchors => Set<AuditAnchor>();
    // Feature 012 (T21): parametros con vigencia de LectorDeParametros y AddParameterVersionCommand.
    public DbSet<ParameterVersion> ParameterVersions => Set<ParameterVersion>();
    // Feature 012 (T7, T9): bandeja de salida de EmisorDeMensajes.
    public DbSet<IntegrationMessage> IntegrationMessages => Set<IntegrationMessage>();
    public DbSet<IntegrationMessageDependency> IntegrationMessageDependencies => Set<IntegrationMessageDependency>();
    public DbSet<IntegrationMessageDelivery> IntegrationMessageDeliveries => Set<IntegrationMessageDelivery>();
    // Feature 012, entrega I2 (T483).
    public DbSet<IntegrationDeliveryAttempt> IntegrationDeliveryAttempts => Set<IntegrationDeliveryAttempt>();
    public DbSet<IntegrationBatch> IntegrationBatches => Set<IntegrationBatch>();
    public DbSet<IntegrationBatchCounter> IntegrationBatchCounters => Set<IntegrationBatchCounter>();
    public DbSet<InventoryPostingRule> InventoryPostingRules => Set<InventoryPostingRule>();
    public DbSet<InventoryVoucherMapping> InventoryVoucherMappings => Set<InventoryVoucherMapping>();
    public DbSet<InventoryPosting> InventoryPostings => Set<InventoryPosting>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.Lending.LendingPostingRule> LendingPostingRules => Set<IngenIA365ERP.Domain.Entities.Accounting.Lending.LendingPostingRule>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.Lending.LendingVoucherMapping> LendingVoucherMappings => Set<IngenIA365ERP.Domain.Entities.Accounting.Lending.LendingVoucherMapping>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.Transactions.LendingPosting> LendingPostings => Set<IngenIA365ERP.Domain.Entities.Accounting.Transactions.LendingPosting>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.Lending.RegulatoryIndicator> RegulatoryIndicators => Set<IngenIA365ERP.Domain.Entities.Accounting.Lending.RegulatoryIndicator>();
    // Feature 012 (T33, T34): aprobaciones y montos maximos por permiso.
    public DbSet<ApprovalPolicy> ApprovalPolicies => Set<ApprovalPolicy>();
    public DbSet<ApprovalPolicyLevel> ApprovalPolicyLevels => Set<ApprovalPolicyLevel>();
    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();
    public DbSet<ApprovalDecision> ApprovalDecisions => Set<ApprovalDecision>();
    public DbSet<PermissionAmountLimit> PermissionAmountLimits => Set<PermissionAmountLimit>();
    // Feature 012 (T39): alertas de plataforma.
    public DbSet<AlertType> AlertTypes => Set<AlertType>();
    public DbSet<Alert> Alerts => Set<Alert>();
    // Feature 013 (T0024–T0026): la copia de los valores nacionales, la bitácora de réplicas y las revisiones.
    public DbSet<IngenIA365ERP.Domain.Entities.Core.NationalValues.NationalValue> NationalValues => Set<IngenIA365ERP.Domain.Entities.Core.NationalValues.NationalValue>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.NationalValues.RegulatoryDocument> RegulatoryDocuments => Set<IngenIA365ERP.Domain.Entities.Core.NationalValues.RegulatoryDocument>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.NationalValues.NationalValueReplication> NationalValueReplications => Set<IngenIA365ERP.Domain.Entities.Core.NationalValues.NationalValueReplication>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.NationalValues.NationalValueReview> NationalValueReviews => Set<IngenIA365ERP.Domain.Entities.Core.NationalValues.NationalValueReview>();
    // Feature 013 (T0035): el perfil regulatorio.
    public DbSet<RegulatoryProfileVersion> RegulatoryProfileVersions => Set<RegulatoryProfileVersion>();
    // Feature 013 (T0033): listas restrictivas y solicitudes del titular.
    public DbSet<RestrictiveListLoad> RestrictiveListLoads => Set<RestrictiveListLoad>();
    public DbSet<RestrictiveListEntry> RestrictiveListEntries => Set<RestrictiveListEntry>();
    public DbSet<DataSubjectRequest> DataSubjectRequests => Set<DataSubjectRequest>();
    // Feature 013 (T0077): el registro de participantes de la integración.
    public DbSet<IntegrationParticipant> IntegrationParticipants => Set<IntegrationParticipant>();
    public DbSet<IntegrationParticipantAdoption> IntegrationParticipantAdoptions => Set<IntegrationParticipantAdoption>();
    // Feature 013 (T0080, T0084): canales externos y plantillas de mensaje versionadas.
    public DbSet<ExternalChannelSetting> ExternalChannelSettings => Set<ExternalChannelSetting>();
    public DbSet<NotificationTemplate> NotificationTemplates => Set<NotificationTemplate>();

    // === Nomina (feature 005): registradas para probar handlers de novedades y liquidacion ===
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<WorkRiskRate> WorkRiskRates => Set<WorkRiskRate>();
    public DbSet<PayPeriod> PayPeriods => Set<PayPeriod>();
    public DbSet<SalaryChange> SalaryChanges => Set<SalaryChange>();
    public DbSet<PayrollPlan> PayrollPlans => Set<PayrollPlan>();
    public DbSet<PayrollConceptDefinition> PayrollConceptDefinitions => Set<PayrollConceptDefinition>();
    public DbSet<PayrollConceptDefinitionAccount> PayrollConceptDefinitionAccounts => Set<PayrollConceptDefinitionAccount>();
    public DbSet<PayrollLegalParameter> PayrollLegalParameters => Set<PayrollLegalParameter>();
    public DbSet<WithholdingParameter> WithholdingParameters => Set<WithholdingParameter>();
    public DbSet<PayrollLegalParameterRange> PayrollLegalParameterRanges => Set<PayrollLegalParameterRange>();
    public DbSet<PayrollNovelty> PayrollNovelties => Set<PayrollNovelty>();
    public DbSet<PayrollRecurringNovelty> PayrollRecurringNovelties => Set<PayrollRecurringNovelty>();
    public DbSet<EmployeeWithholdingRate> EmployeeWithholdingRates => Set<EmployeeWithholdingRate>();
    public DbSet<EmployeeTaxDeduction> EmployeeTaxDeductions => Set<EmployeeTaxDeduction>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRun> PayrollRuns => Set<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRun>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRunEmployee> PayrollRunEmployees => Set<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRunEmployee>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRunLine> PayrollRunLines => Set<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRunLine>();
    public DbSet<PayrollPayment> PayrollPayments => Set<PayrollPayment>();
    public DbSet<PayslipDelivery> PayslipDeliveries => Set<PayslipDelivery>();
    // === Nomina (feature 010, entrega N1): liquidaciones especiales y su parametrizacion ===
    public DbSet<CompanyPolicy> CompanyPolicies => Set<CompanyPolicy>();
    public DbSet<Holiday> Holidays => Set<Holiday>();
    public DbSet<EmployeeBenefitOpeningBalance> EmployeeBenefitOpeningBalances => Set<EmployeeBenefitOpeningBalance>();
    public DbSet<VacationMovement> VacationMovements => Set<VacationMovement>();
    public DbSet<TerminationReason> TerminationReasons => Set<TerminationReason>();
    public DbSet<EmploymentTermination> EmploymentTerminations => Set<EmploymentTermination>();
    public DbSet<SettlementDeduction> SettlementDeductions => Set<SettlementDeduction>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollLoanDeduction> PayrollLoanDeductions => Set<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollLoanDeduction>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollAccountDeduction> PayrollAccountDeductions => Set<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollAccountDeduction>();
    public DbSet<WithholdingRateCalculation> WithholdingRateCalculations => Set<WithholdingRateCalculation>();
    public DbSet<WithholdingRateCalculationMonth> WithholdingRateCalculationMonths => Set<WithholdingRateCalculationMonth>();
    public DbSet<SeveranceFundDeposit> SeveranceFundDeposits => Set<SeveranceFundDeposit>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Transactions.BankDisbursementFile> BankDisbursementFiles => Set<IngenIA365ERP.Domain.Entities.Payroll.Transactions.BankDisbursementFile>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Transactions.BankDisbursementFileLine> BankDisbursementFileLines => Set<IngenIA365ERP.Domain.Entities.Payroll.Transactions.BankDisbursementFileLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Pila.PilaSettings> PilaSettings => Set<IngenIA365ERP.Domain.Entities.Payroll.Pila.PilaSettings>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PilaGeneration> PilaGenerations => Set<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PilaGeneration>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PilaGenerationLine> PilaGenerationLines => Set<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PilaGenerationLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Pila.PilaIssue> PilaIssues => Set<IngenIA365ERP.Domain.Entities.Payroll.Pila.PilaIssue>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.ElectronicPayroll.ElectronicPayrollSettings> ElectronicPayrollSettings => Set<IngenIA365ERP.Domain.Entities.Payroll.ElectronicPayroll.ElectronicPayrollSettings>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.ElectronicPayroll.ElectronicPayrollNumberingRange> ElectronicPayrollNumberingRanges => Set<IngenIA365ERP.Domain.Entities.Payroll.ElectronicPayroll.ElectronicPayrollNumberingRange>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Transactions.ElectronicPayrollDocument> ElectronicPayrollDocuments => Set<IngenIA365ERP.Domain.Entities.Payroll.Transactions.ElectronicPayrollDocument>();
    public DbSet<IngenIA365ERP.Domain.Entities.Payroll.Transactions.ElectronicPayrollTransmission> ElectronicPayrollTransmissions => Set<IngenIA365ERP.Domain.Entities.Payroll.Transactions.ElectronicPayrollTransmission>();
    // TenantBranches salio de IApplicationDbContext: es del plano de control.

    // === Resto de la interfaz — throw on access (auth no las toca) ===
    public DbSet<Person> People => Set<Person>();
    // Feature 008: asociados, ciudades y vendedores entran al modelo para probar las fábricas
    // de persona (duplicado, ciudad inexistente) y la reconciliación de banderas al restaurar.
    public DbSet<Associate> Associates => Set<Associate>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<CostCenter> CostCenters => Set<CostCenter>();
    public DbSet<AssociateGroup> AssociateGroups => Set<AssociateGroup>();
    public DbSet<City> Cities => Set<City>();
    public DbSet<Bank> Banks => Set<Bank>();
    public DbSet<BankFileFormat> BankFileFormats => Set<BankFileFormat>();
    public DbSet<BankFileFormatField> BankFileFormatFields => Set<BankFileFormatField>();
    public DbSet<HealthInsuranceProvider> HealthInsuranceProviders => Set<HealthInsuranceProvider>();
    // Feature 010 (US8): la cabecera del archivo de dispersión lleva NIT y razón social de la empresa.
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Committee> Committees => Set<Committee>();
    DbSet<Beneficiary> IApplicationDbContext.Beneficiaries => throw new NotImplementedException();
    DbSet<Reference> IApplicationDbContext.References => throw new NotImplementedException();
    public DbSet<Country> Countries => Set<Country>();
    public DbSet<Department> Departments => Set<Department>();
    DbSet<Section> IApplicationDbContext.Sections => throw new NotImplementedException();
    DbSet<Profession> IApplicationDbContext.Professions => throw new NotImplementedException();
    public DbSet<Position> Positions => Set<Position>();
    DbSet<Relationship> IApplicationDbContext.Relationships => throw new NotImplementedException();
    // Feature 013 (T0115): el retiro de asociado se prueba con su motivo y su registro.
    public DbSet<WithdrawalReason> WithdrawalReasons => Set<WithdrawalReason>();
    DbSet<Sport> IApplicationDbContext.Sports => throw new NotImplementedException();
    DbSet<CulturalActivity> IApplicationDbContext.CulturalActivities => throw new NotImplementedException();
    DbSet<Disease> IApplicationDbContext.Diseases => throw new NotImplementedException();
    DbSet<ExternalEntity> IApplicationDbContext.ExternalEntities => throw new NotImplementedException();
    DbSet<Agreement> IApplicationDbContext.Agreements => throw new NotImplementedException();
    DbSet<Course> IApplicationDbContext.Courses => throw new NotImplementedException();
    DbSet<Spouse> IApplicationDbContext.Spouses => throw new NotImplementedException();
    DbSet<PersonFinancial> IApplicationDbContext.PeopleFinancial => throw new NotImplementedException();
    DbSet<AssociateCategory> IApplicationDbContext.AssociateCategories => throw new NotImplementedException();
    DbSet<CommitteeMember> IApplicationDbContext.CommitteeMembers => throw new NotImplementedException();
    // Feature 014 (T091): el archivo de un grupo busca las cuentas de los asociados por su empresa empleadora.
    DbSet<EmployerCompany> IApplicationDbContext.EmployerCompanies => Set<EmployerCompany>();
    DbSet<Advisor> IApplicationDbContext.Advisors => throw new NotImplementedException();
    DbSet<PaymentMethod> IApplicationDbContext.PaymentMethods => throw new NotImplementedException();
    // Feature 009: el contabilizador lee configuración, plan, tipos y períodos, y escribe documentos y líneas.
    public DbSet<AccountingSetup> AccountingSetups => Set<AccountingSetup>();
    public DbSet<AccountCatalog> AccountCatalogs => Set<AccountCatalog>();
    public DbSet<AccountCatalogEntry> AccountCatalogEntries => Set<AccountCatalogEntry>();
    public DbSet<FinancialStatementItem> FinancialStatementItems => Set<FinancialStatementItem>();
    public DbSet<ChartOfAccount> ChartOfAccounts => Set<ChartOfAccount>();
    public DbSet<AccountTaxRate> AccountTaxRates => Set<AccountTaxRate>();
    public DbSet<CrossDocumentType> CrossDocumentTypes => Set<CrossDocumentType>();
    public DbSet<FiscalYear> FiscalYears => Set<FiscalYear>();
    DbSet<BankStatementColumnMap> IApplicationDbContext.BankStatementColumnMaps => throw new NotImplementedException();
    DbSet<BankStatementLine> IApplicationDbContext.BankStatementLines => throw new NotImplementedException();
    public DbSet<BudgetLine> BudgetLines => Set<BudgetLine>();
    public DbSet<BudgetHistory> BudgetHistory => Set<BudgetHistory>();
    public DbSet<BudgetScenario> BudgetScenarios => Set<BudgetScenario>();
    public DbSet<BudgetScenarioLine> BudgetScenarioLines => Set<BudgetScenarioLine>();
    public DbSet<BudgetAssumption> BudgetAssumptions => Set<BudgetAssumption>();
    public DbSet<BudgetRule> BudgetRules => Set<BudgetRule>();
    public DbSet<BudgetOwner> BudgetOwners => Set<BudgetOwner>();
    public DbSet<BudgetNote> BudgetNotes => Set<BudgetNote>();
    public DbSet<ReportView> ReportViews => Set<ReportView>();
    // Feature 009 E4: los satélites (certificados, formularios, exógena y activos) ya tienen handlers.
    public DbSet<WithholdingCertificate> WithholdingCertificates => Set<WithholdingCertificate>();
    public DbSet<WithholdingCertificateLine> WithholdingCertificateLines => Set<WithholdingCertificateLine>();
    public DbSet<TaxForm> TaxForms => Set<TaxForm>();
    public DbSet<TaxFormLine> TaxFormLines => Set<TaxFormLine>();
    public DbSet<ExogenousFormat> ExogenousFormats => Set<ExogenousFormat>();
    public DbSet<ExogenousConcept> ExogenousConcepts => Set<ExogenousConcept>();
    public DbSet<ExogenousConceptAccount> ExogenousConceptAccounts => Set<ExogenousConceptAccount>();
    public DbSet<ExogenousRun> ExogenousRuns => Set<ExogenousRun>();
    public DbSet<ExogenousRunLine> ExogenousRunLines => Set<ExogenousRunLine>();
    public DbSet<FixedAsset> FixedAssets => Set<FixedAsset>();
    public DbSet<FixedAssetInstallment> FixedAssetInstallments => Set<FixedAssetInstallment>();
    public DbSet<AssetRun> AssetRuns => Set<AssetRun>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<VoucherType> VoucherTypes => Set<VoucherType>();
    public DbSet<AccountingPeriod> AccountingPeriods => Set<AccountingPeriod>();
    public DbSet<AccountingDocument> AccountingDocuments => Set<AccountingDocument>();
    // La reapertura de un período deja «desactualizadas» las conciliaciones cerradas del mes (US3); las líneas del extracto son de E3.
    public DbSet<BankReconciliation> BankReconciliations => Set<BankReconciliation>();
    public DbSet<Budget> Budgets => Set<Budget>();
    // Feature 010: la definitiva lee Cartera por persona (FR-018a) y, al aprobar, recauda de verdad
    // (RecaudoDeCredito: cuotas pendientes, transacción RC y comprobante por el contrato).
    public DbSet<PayrollConcept> PayrollConcepts => Set<PayrollConcept>();
    public DbSet<WorkRiskProvider> WorkRiskProviders => Set<WorkRiskProvider>();
    public DbSet<PensionProvider> PensionProviders => Set<PensionProvider>();
    public DbSet<SeveranceProvider> SeveranceProviders => Set<SeveranceProvider>();
    public DbSet<FamilyCompensationFund> FamilyCompensationFunds => Set<FamilyCompensationFund>();
    DbSet<ConceptAccount> IApplicationDbContext.ConceptAccounts => throw new NotImplementedException();
    DbSet<WithholdingCause> IApplicationDbContext.WithholdingCauses => throw new NotImplementedException();
    DbSet<AutoContributionParam> IApplicationDbContext.AutoContributionParams => throw new NotImplementedException();
    // Feature 008: el detalle de la ficha lista movimientos recientes; entra vacío para poder probar by-person.
    public DbSet<PayrollTransaction> PayrollTransactions => Set<PayrollTransaction>();
    DbSet<PayrollEntry> IApplicationDbContext.PayrollEntries => throw new NotImplementedException();
    DbSet<Absence> IApplicationDbContext.Absences => throw new NotImplementedException();
    DbSet<TaxCertificate> IApplicationDbContext.TaxCertificates => throw new NotImplementedException();
    public DbSet<Salesperson> Salespeople => Set<Salesperson>();
    // Feature 012 (T136): documento generico de inventario (Numerador, ciclo comun).
    public DbSet<InventoryDocument> InventoryDocuments => Set<InventoryDocument>();
    public DbSet<InventoryDocumentLine> InventoryDocumentLines => Set<InventoryDocumentLine>();
    public DbSet<DocumentLink> DocumentLinks => Set<DocumentLink>();
    public DbSet<DocumentLineLink> DocumentLineLinks => Set<DocumentLineLink>();
    public DbSet<DocumentPartySnapshot> DocumentPartySnapshots => Set<DocumentPartySnapshot>();
    public DbSet<DocumentTaxLine> DocumentTaxLines => Set<DocumentTaxLine>();
    public DbSet<InventoryDocumentType> InventoryDocumentTypes => Set<InventoryDocumentType>();
    public DbSet<DocumentTypeWarehouse> DocumentTypeWarehouses => Set<DocumentTypeWarehouse>();
    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();
    // Feature 012 (T209, US1): catalogo y bodegas (tablas en InventarioComercialNucleo, T440).
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.UnitOfMeasure> UnitsOfMeasure => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.UnitOfMeasure>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductCategory> ProductCategories => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductCategory>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Brand> Brands => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Brand>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductCodeSubgroup> ProductCodeSubgroups => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductCodeSubgroup>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.AccountingGroup> AccountingGroups => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.AccountingGroup>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.SalesChannel> SalesChannels => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.SalesChannel>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Product> Products => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Product>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductUnit> ProductUnits => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductUnit>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductBarcode> ProductBarcodes => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductBarcode>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductTax> ProductTaxes => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductTax>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductAccountingGroupChange> ProductAccountingGroupChanges => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductAccountingGroupChange>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.WarehouseType> WarehouseTypes => Set<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.WarehouseType>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.Warehouse> Warehouses => Set<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.Warehouse>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.WarehouseLocation> WarehouseLocations => Set<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.WarehouseLocation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.ReorderPolicy> ReorderPolicies => Set<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.ReorderPolicy>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Documents.AdjustmentCause> AdjustmentCauses => Set<IngenIA365ERP.Domain.Entities.Inventory.Documents.AdjustmentCause>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Security.UserWarehouseScope> UserWarehouseScopes => Set<IngenIA365ERP.Domain.Entities.Inventory.Security.UserWarehouseScope>();
    // Feature 012 (T250, US2): kardex y proyecciones.
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Transactions.KardexEntry> KardexEntries => Set<IngenIA365ERP.Domain.Entities.Inventory.Transactions.KardexEntry>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Projections.StockBalance> StockBalances => Set<IngenIA365ERP.Domain.Entities.Inventory.Projections.StockBalance>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Projections.StockDetail> StockDetails => Set<IngenIA365ERP.Domain.Entities.Inventory.Projections.StockDetail>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Projections.CostState> CostStates => Set<IngenIA365ERP.Domain.Entities.Inventory.Projections.CostState>();
    // Feature 012 (T284, US3): puesta en marcha, períodos y valorizado fijado.
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Periods.InventorySetup> InventorySetups => Set<IngenIA365ERP.Domain.Entities.Inventory.Periods.InventorySetup>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Periods.InventoryPeriod> InventoryPeriods => Set<IngenIA365ERP.Domain.Entities.Inventory.Periods.InventoryPeriod>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Periods.PeriodClosingBalance> PeriodClosingBalances => Set<IngenIA365ERP.Domain.Entities.Inventory.Periods.PeriodClosingBalance>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Periods.DeferredCost> DeferredCosts => Set<IngenIA365ERP.Domain.Entities.Inventory.Periods.DeferredCost>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Periods.PeriodCostPosting> PeriodCostPostings => Set<IngenIA365ERP.Domain.Entities.Inventory.Periods.PeriodCostPosting>();
    // Feature 012 (T307, US4): activación de bodegas y cifras de referencia.
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.GoLive.WarehouseActivation> WarehouseActivations => Set<IngenIA365ERP.Domain.Entities.Inventory.GoLive.WarehouseActivation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.GoLive.LegacyFigure> LegacyFigures => Set<IngenIA365ERP.Domain.Entities.Inventory.GoLive.LegacyFigure>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.SupplierInvoiceDetail> SupplierInvoiceDetails => Set<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.SupplierInvoiceDetail>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.SupplierInvoiceEvent> SupplierInvoiceEvents => Set<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.SupplierInvoiceEvent>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.SupplierItemCode> SupplierItemCodes => Set<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.SupplierItemCode>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Documents.TransferDiscrepancy> TransferDiscrepancies => Set<IngenIA365ERP.Domain.Entities.Inventory.Documents.TransferDiscrepancy>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Documents.CountSnapshotLine> CountSnapshotLines => Set<IngenIA365ERP.Domain.Entities.Inventory.Documents.CountSnapshotLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Documents.CountCapture> CountCaptures => Set<IngenIA365ERP.Domain.Entities.Inventory.Documents.CountCapture>();
    // Feature 012, I5 (T835): cruce a tres vías, reparto de costos adicionales, capas PEPS y sus consumos.
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.PurchaseMatchLine> PurchaseMatchLines => Set<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.PurchaseMatchLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.LandedCostAllocation> LandedCostAllocations => Set<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.LandedCostAllocation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Projections.CostLayer> CostLayers => Set<IngenIA365ERP.Domain.Entities.Inventory.Projections.CostLayer>();
    // Feature 012, I6 (T859): catálogo avanzado, lotes y series, reservas y promociones.
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductComponent> ProductComponents => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductComponent>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.VariantAttribute> VariantAttributes => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.VariantAttribute>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.VariantAttributeValue> VariantAttributeValues => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.VariantAttributeValue>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductVariantValue> ProductVariantValues => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductVariantValue>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Lot> Lots => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Lot>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Serial> Serials => Set<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Serial>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.Reservation> Reservations => Set<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.Reservation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pricing.Promotion> Promotions => Set<IngenIA365ERP.Domain.Entities.Inventory.Pricing.Promotion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PromotionScope> PromotionScopes => Set<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PromotionScope>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PromotionTier> PromotionTiers => Set<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PromotionTier>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Transactions.LayerConsumption> LayerConsumptions => Set<IngenIA365ERP.Domain.Entities.Inventory.Transactions.LayerConsumption>();
    // Feature 012 (T585, I3): medios de pago, punto de venta y caja, precios y satélites de la venta.
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Payments.PaymentMeans> PaymentMeans => Set<IngenIA365ERP.Domain.Entities.Core.Payments.PaymentMeans>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Payments.CardNetwork> CardNetworks => Set<IngenIA365ERP.Domain.Entities.Core.Payments.CardNetwork>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Payments.CardAcquirer> CardAcquirers => Set<IngenIA365ERP.Domain.Entities.Core.Payments.CardAcquirer>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Payments.CardTerminal> CardTerminals => Set<IngenIA365ERP.Domain.Entities.Core.Payments.CardTerminal>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Payments.CashDenomination> CashDenominations => Set<IngenIA365ERP.Domain.Entities.Core.Payments.CashDenomination>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.PointOfSale> PointsOfSale => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.PointOfSale>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashRegister> CashRegisters => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashRegister>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashRegisterCashier> CashRegisterCashiers => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashRegisterCashier>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashRegisterDocumentType> CashRegisterDocumentTypes => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashRegisterDocumentType>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.PaymentMeansPointOfSale> PaymentMeansPointsOfSale => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.PaymentMeansPointOfSale>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.SalesTransferAccount> SalesTransferAccounts => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.SalesTransferAccount>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.PaymentMeansChannel> PaymentMeansChannels => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.PaymentMeansChannel>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.PaymentMeansDocumentType> PaymentMeansDocumentTypes => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.PaymentMeansDocumentType>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashSession> CashSessions => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashSession>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashMovementDetail> CashMovementDetails => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashMovementDetail>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashCount> CashCounts => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashCount>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashCountLine> CashCountLines => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashCountLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashCountDenomination> CashCountDenominations => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashCountDenomination>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashCountTerminalBatch> CashCountTerminalBatches => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashCountTerminalBatch>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashCountReferenceCheck> CashCountReferenceChecks => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashCountReferenceCheck>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashDocumentLine> CashDocumentLines => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashDocumentLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.DayClose> DayCloses => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.DayClose>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pos.DayCloseLine> DayCloseLines => Set<IngenIA365ERP.Domain.Entities.Inventory.Pos.DayCloseLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Documents.DocumentPayment> DocumentPayments => Set<IngenIA365ERP.Domain.Entities.Inventory.Documents.DocumentPayment>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Documents.LendingObligationResponse> LendingObligationResponses => Set<IngenIA365ERP.Domain.Entities.Inventory.Documents.LendingObligationResponse>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Documents.VoucherRedemption> VoucherRedemptions => Set<IngenIA365ERP.Domain.Entities.Inventory.Documents.VoucherRedemption>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Documents.DocumentLineDiscount> DocumentLineDiscounts => Set<IngenIA365ERP.Domain.Entities.Inventory.Documents.DocumentLineDiscount>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PriceList> PriceLists => Set<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PriceList>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PriceListItem> PriceListItems => Set<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PriceListItem>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PriceListItemHistory> PriceListItemHistory => Set<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PriceListItemHistory>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Sales.DocumentFieldDefinition> DocumentFieldDefinitions => Set<IngenIA365ERP.Domain.Entities.Inventory.Sales.DocumentFieldDefinition>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Sales.DocumentFieldValue> DocumentFieldValues => Set<IngenIA365ERP.Domain.Entities.Inventory.Sales.DocumentFieldValue>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Pricing.DiscountCap> DiscountCaps => Set<IngenIA365ERP.Domain.Entities.Inventory.Pricing.DiscountCap>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Security.UserPointOfSaleScope> UserPointOfSaleScopes => Set<IngenIA365ERP.Domain.Entities.Inventory.Security.UserPointOfSaleScope>();

    // Facturación electrónica DIAN (feature 012, I4, T698)
    public DbSet<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.ElectronicEmissionSetting> ElectronicEmissionSettings => Set<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.ElectronicEmissionSetting>();
    public DbSet<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.DianNumberingResolution> DianNumberingResolutions => Set<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.DianNumberingResolution>();
    public DbSet<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.DianResolutionChannel> DianResolutionChannels => Set<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.DianResolutionChannel>();
    public DbSet<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.DianContingencyEvent> DianContingencyEvents => Set<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.DianContingencyEvent>();
    public DbSet<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.ElectronicDocument> ElectronicDocuments => Set<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.ElectronicDocument>();
    public DbSet<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.Transactions.ElectronicDocumentVersion> ElectronicDocumentVersions => Set<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.Transactions.ElectronicDocumentVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.Transactions.ElectronicDocumentTransmission> ElectronicDocumentTransmissions => Set<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.Transactions.ElectronicDocumentTransmission>();
    // Feature 012 (T161): catalogo tributario de Core.
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Taxes.TaxDefinition> TaxDefinitions => Set<IngenIA365ERP.Domain.Entities.Core.Taxes.TaxDefinition>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Taxes.TaxRate> TaxRates => Set<IngenIA365ERP.Domain.Entities.Core.Taxes.TaxRate>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Taxes.WithholdingConcept> WithholdingConcepts => Set<IngenIA365ERP.Domain.Entities.Core.Taxes.WithholdingConcept>();

    // Feature 013, fase 3 (T0236): Cartera nueva, migración CarteraNucleo. Sólo forma; cada historia les da comportamiento.
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.CreditReportClaim> CreditReportClaims => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.CreditReportClaim>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.DebtorMessage> DebtorMessages => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.DebtorMessage>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.DebtorMessageEvent> DebtorMessageEvents => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.DebtorMessageEvent>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.PriorNotice> PriorNotices => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.PriorNotice>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.CommercialTermEquivalence> CommercialTermEquivalences => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.CommercialTermEquivalence>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.ContributionBalanceLoad> ContributionBalanceLoads => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.ContributionBalanceLoad>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLine> CreditLines => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineCollateralRule> CreditLineCollateralRules => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineCollateralRule>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineDocumentRequirement> CreditLineDocumentRequirements => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineDocumentRequirement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineInsurance> CreditLineInsurances => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineInsurance>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineRateBand> CreditLineRateBands => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineRateBand>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineVersion> CreditLineVersions => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.LendingFactType> LendingFactTypes => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.LendingFactType>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.LendingNumberSequence> LendingNumberSequences => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.LendingNumberSequence>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.LendingSetup> LendingSetups => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.LendingSetup>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Configuration.UserCreditLineScope> UserCreditLineScopes => Set<IngenIA365ERP.Domain.Entities.Lending.Configuration.UserCreditLineScope>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Documents.IssuedDocumentEvent> IssuedDocumentEvents => Set<IngenIA365ERP.Domain.Entities.Lending.Documents.IssuedDocumentEvent>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Documents.IssuedDocumentLoan> IssuedDocumentLoans => Set<IngenIA365ERP.Domain.Entities.Lending.Documents.IssuedDocumentLoan>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Documents.IssuedLendingDocument> IssuedLendingDocuments => Set<IngenIA365ERP.Domain.Entities.Lending.Documents.IssuedLendingDocument>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Documents.SignatureDocumentTemplate> SignatureDocumentTemplates => Set<IngenIA365ERP.Domain.Entities.Lending.Documents.SignatureDocumentTemplate>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Documents.SignatureDocumentField> SignatureDocumentFields => Set<IngenIA365ERP.Domain.Entities.Lending.Documents.SignatureDocumentField>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Documents.SignatureDocumentSet> SignatureDocumentSets => Set<IngenIA365ERP.Domain.Entities.Lending.Documents.SignatureDocumentSet>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Documents.RegulatoryFile> RegulatoryFiles => Set<IngenIA365ERP.Domain.Entities.Lending.Documents.RegulatoryFile>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Documents.RegulatoryFileLine> RegulatoryFileLines => Set<IngenIA365ERP.Domain.Entities.Lending.Documents.RegulatoryFileLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.AttributionLevel> AttributionLevels => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.AttributionLevel>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.AttributionMatrix> AttributionMatrices => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.AttributionMatrix>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.AttributionRule> AttributionRules => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.AttributionRule>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.CaseParticipation> CaseParticipations => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.CaseParticipation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.ConnectedGroup> ConnectedGroups => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.ConnectedGroup>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.ConnectedGroupMember> ConnectedGroupMembers => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.ConnectedGroupMember>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.CreditDecision> CreditDecisions => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.CreditDecision>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.GoverningBody> GoverningBodies => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.GoverningBody>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.GoverningBodyMember> GoverningBodyMembers => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.GoverningBodyMember>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.GoverningBodyRuleVersion> GoverningBodyRuleVersions => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.GoverningBodyRuleVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.RelatedParty> RelatedParties => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.RelatedParty>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.Session> LendingSessions => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.Session>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.SessionAttendance> SessionAttendances => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.SessionAttendance>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.SessionItem> SessionItems => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.SessionItem>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Governance.SessionVote> SessionVotes => Set<IngenIA365ERP.Domain.Entities.Lending.Governance.SessionVote>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Integration.AccountingFactPart> AccountingFactParts => Set<IngenIA365ERP.Domain.Entities.Lending.Integration.AccountingFactPart>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingInboundMessage> LendingInboundMessages => Set<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingInboundMessage>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingInboundMessageEvaluation> LendingInboundMessageEvaluations => Set<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingInboundMessageEvaluation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingProcessRun> LendingProcessRuns => Set<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingProcessRun>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingProcessRunError> LendingProcessRunErrors => Set<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingProcessRunError>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Loans.InsolvencyProceeding> InsolvencyProceedings => Set<IngenIA365ERP.Domain.Entities.Lending.Loans.InsolvencyProceeding>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Loans.InsuranceClaim> InsuranceClaims => Set<IngenIA365ERP.Domain.Entities.Lending.Loans.InsuranceClaim>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Loans.Loan> Loans => Set<IngenIA365ERP.Domain.Entities.Lending.Loans.Loan>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Loans.LoanControl> LoanControls => Set<IngenIA365ERP.Domain.Entities.Lending.Loans.LoanControl>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Loans.LoanParty> LoanParties => Set<IngenIA365ERP.Domain.Entities.Lending.Loans.LoanParty>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Loans.LoanTermsVersion> LoanTermsVersions => Set<IngenIA365ERP.Domain.Entities.Lending.Loans.LoanTermsVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.LendingActivation> LendingActivations => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.LendingActivation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationArrearsHistoryRow> MigrationArrearsHistoryRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationArrearsHistoryRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationAuthorizationRow> MigrationAuthorizationRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationAuthorizationRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationBalanceRow> MigrationBalanceRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationBalanceRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationBlockRow> MigrationBlockRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationBlockRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationBureauReportRow> MigrationBureauReportRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationBureauReportRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationChargedOffRow> MigrationChargedOffRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationChargedOffRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationClaimRow> MigrationClaimRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationClaimRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationCoDebtorRow> MigrationCoDebtorRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationCoDebtorRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationCollateralRow> MigrationCollateralRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationCollateralRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationCreditLimitRow> MigrationCreditLimitRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationCreditLimitRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationInstallmentRow> MigrationInstallmentRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationInstallmentRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoad> MigrationLoads => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoad>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoadDifference> MigrationLoadDifferences => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoadDifference>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoadPart> MigrationLoadParts => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoadPart>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoanRow> MigrationLoanRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoanRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationPriorNoticeRow> MigrationPriorNoticeRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationPriorNoticeRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationRelatedPartyRow> MigrationRelatedPartyRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationRelatedPartyRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationRestructuringRow> MigrationRestructuringRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationRestructuringRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationRiskDataRow> MigrationRiskDataRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationRiskDataRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationSaleReconciliation> MigrationSaleReconciliations => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationSaleReconciliation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationSaleRow> MigrationSaleRows => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationSaleRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Migration.ProvisionalCollection> ProvisionalCollections => Set<IngenIA365ERP.Domain.Entities.Lending.Migration.ProvisionalCollection>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementFile> DisbursementFiles => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementFile>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementFileLine> DisbursementFileLines => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementFileLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementOrder> DisbursementOrders => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementOrder>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementOrderResult> DisbursementOrderResults => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementOrderResult>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.InstallmentNonDeduction> InstallmentNonDeductions => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.InstallmentNonDeduction>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanOperation> LoanOperations => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanOperation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.BureauQuery> BureauQueries => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.BureauQuery>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.Collateral> Collaterals => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.Collateral>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplication> CreditApplications => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplication>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplicationCheck> CreditApplicationChecks => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplicationCheck>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplicationDocument> CreditApplicationDocuments => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplicationDocument>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplicationParty> CreditApplicationParties => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplicationParty>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditLimit> CreditLimits => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditLimit>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditScore> CreditScores => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditScore>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplicationEdit> CreditApplicationEdits => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplicationEdit>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.DebtorBlock> DebtorBlocks => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.DebtorBlock>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.DebtorControl> DebtorControls => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.DebtorControl>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.LoanNumberReservation> LoanNumberReservations => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.LoanNumberReservation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.PrepaymentPreference> PrepaymentPreferences => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.PrepaymentPreference>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.PromissoryNote> PromissoryNotes => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.PromissoryNote>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Origination.ScreeningResult> ScreeningResults => Set<IngenIA365ERP.Domain.Entities.Lending.Origination.ScreeningResult>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.LoanPayrollLink> LoanPayrollLinks => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.LoanPayrollLink>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreement> PayrollAgreements => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementVersion> PayrollAgreementVersions => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementContact> PayrollAgreementContacts => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementContact>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementResultCode> PayrollAgreementResultCodes => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementResultCode>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementFileGroup> PayrollAgreementFileGroups => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementFileGroup>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementConceptEquivalence> PayrollAgreementConceptEquivalences => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementConceptEquivalence>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionFile> PayrollDeductionFiles => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionFile>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionFileLine> PayrollDeductionFileLines => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionFileLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionResult> PayrollDeductionResults => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionResult>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionFileAccountLine> PayrollDeductionFileAccountLines => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionFileAccountLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionAccountResult> PayrollDeductionAccountResults => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionAccountResult>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionUnmatchedLine> PayrollDeductionUnmatchedLines => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionUnmatchedLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payroll.NonDeductionFollowUp> NonDeductionFollowUps => Set<IngenIA365ERP.Domain.Entities.Lending.Payroll.NonDeductionFollowUp>();
    // K3 (feature 013, CarteraNovedades).
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanNovelty> LoanNovelties => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanNovelty>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanNoveltyLoan> LoanNoveltyLoans => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanNoveltyLoan>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanNoveltyConsent> LoanNoveltyConsents => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanNoveltyConsent>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.Waiver> Waivers => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.Waiver>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.WaiverLine> WaiverLines => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.WaiverLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.WriteOffBatch> WriteOffBatches => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.WriteOffBatch>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.WriteOffBatchItem> WriteOffBatchItems => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.WriteOffBatchItem>();
    // Feature 024, fase 3 (ProcesoDeCausacion).
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.AccrualProcess> AccrualProcesses => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.AccrualProcess>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.AccrualProcessFact> AccrualProcessFacts => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.AccrualProcessFact>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Operations.AccrualProcessLine> AccrualProcessLines => Set<IngenIA365ERP.Domain.Entities.Lending.Operations.AccrualProcessLine>();
    // 2026-11-25 (feature 026): los cargos masivos.
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.BulkCharges.BulkChargeRun> BulkChargeRuns => Set<IngenIA365ERP.Domain.Entities.Lending.BulkCharges.BulkChargeRun>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.BulkCharges.BulkChargeLine> BulkChargeLines => Set<IngenIA365ERP.Domain.Entities.Lending.BulkCharges.BulkChargeLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.ContributionBulkRun> ContributionBulkRuns => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.ContributionBulkRun>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.ContributionBulkRunLine> ContributionBulkRunLines => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.ContributionBulkRunLine>();
    // Feature 035: las notas de ajuste de cartera.
    public DbSet<IngenIA365ERP.Domain.Entities.Adjustments.AdjustmentNote> AdjustmentNotes => Set<IngenIA365ERP.Domain.Entities.Adjustments.AdjustmentNote>();
    public DbSet<IngenIA365ERP.Domain.Entities.Adjustments.AdjustmentNoteLine> AdjustmentNoteLines => Set<IngenIA365ERP.Domain.Entities.Adjustments.AdjustmentNoteLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Adjustments.AdjustmentReason> AdjustmentReasons => Set<IngenIA365ERP.Domain.Entities.Adjustments.AdjustmentReason>();
    // 2026-11-27 (feature 028): la recogida proyectada en la solicitud y la aplicada en el desembolso.
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payoffs.CreditApplicationPayoff> CreditApplicationPayoffs => Set<IngenIA365ERP.Domain.Entities.Lending.Payoffs.CreditApplicationPayoff>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Payoffs.DisbursementPayoff> DisbursementPayoffs => Set<IngenIA365ERP.Domain.Entities.Lending.Payoffs.DisbursementPayoff>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Risk.PortfolioEvaluation> PortfolioEvaluations => Set<IngenIA365ERP.Domain.Entities.Lending.Risk.PortfolioEvaluation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Risk.PortfolioEvaluationLoan> PortfolioEvaluationLoans => Set<IngenIA365ERP.Domain.Entities.Lending.Risk.PortfolioEvaluationLoan>();
    // K4 (feature 013, CarteraCobranza).
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.MessageCampaign> MessageCampaigns => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.MessageCampaign>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectionStage> CollectionStages => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectionStage>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectionStageHistoryEntry> CollectionStageHistory => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectionStageHistoryEntry>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectorAssignmentRule> CollectorAssignmentRules => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectorAssignmentRule>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectorAssignment> CollectorAssignments => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectorAssignment>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectionAction> CollectionActions => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectionAction>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.PaymentPromise> PaymentPromises => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.PaymentPromise>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.PaymentAgreement> PaymentAgreements => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.PaymentAgreement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.PaymentAgreementInstallment> PaymentAgreementInstallments => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.PaymentAgreementInstallment>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.LegalProcess> LegalProcesses => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.LegalProcess>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Collections.LegalProcessAction> LegalProcessActions => Set<IngenIA365ERP.Domain.Entities.Lending.Collections.LegalProcessAction>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyClose> MonthlyCloses => Set<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyClose>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyCloseLoan> MonthlyCloseLoans => Set<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyCloseLoan>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyCloseGeneralImpairment> MonthlyCloseGeneralImpairments => Set<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyCloseGeneralImpairment>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyCloseReopening> MonthlyCloseReopenings => Set<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyCloseReopening>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Risk.LoanArrearsHistoryEntry> LoanArrearsHistory => Set<IngenIA365ERP.Domain.Entities.Lending.Risk.LoanArrearsHistoryEntry>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Risk.AnalysisRating> AnalysisRatings => Set<IngenIA365ERP.Domain.Entities.Lending.Risk.AnalysisRating>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Risk.RiskPolicyVersion> RiskPolicyVersions => Set<IngenIA365ERP.Domain.Entities.Lending.Risk.RiskPolicyVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Risk.ImpairmentModelElection> ImpairmentModelElections => Set<IngenIA365ERP.Domain.Entities.Lending.Risk.ImpairmentModelElection>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Risk.ArrearsHistoryLoad> ArrearsHistoryLoads => Set<IngenIA365ERP.Domain.Entities.Lending.Risk.ArrearsHistoryLoad>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Projections.LoanDailyPosition> LoanDailyPositions => Set<IngenIA365ERP.Domain.Entities.Lending.Projections.LoanDailyPosition>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Schedules.RepaymentInstallment> RepaymentInstallments => Set<IngenIA365ERP.Domain.Entities.Lending.Schedules.RepaymentInstallment>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Schedules.RepaymentScheduleVersion> RepaymentScheduleVersions => Set<IngenIA365ERP.Domain.Entities.Lending.Schedules.RepaymentScheduleVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Transactions.LoanTransaction> LoanTransactions => Set<IngenIA365ERP.Domain.Entities.Lending.Transactions.LoanTransaction>();
    // Feature 014 (T021–T026): las cuentas de captación y aportes y su libro.
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.MemberAccount> MemberAccounts => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.MemberAccount>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.MemberAccountParty> MemberAccountParties => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.MemberAccountParty>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.GmfExemptAccount> GmfExemptAccounts => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.GmfExemptAccount>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Restrictions.AccountHold> AccountHolds => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Restrictions.AccountHold>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Restrictions.Garnishment> Garnishments => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Restrictions.Garnishment>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Restrictions.GarnishmentResponse> GarnishmentResponses => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Restrictions.GarnishmentResponse>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.AccountInstallment> AccountInstallments => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.AccountInstallment>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.AccountInstallmentNonDeduction> AccountInstallmentNonDeductions => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.AccountInstallmentNonDeduction>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.ContributionRequest> ContributionRequests => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.ContributionRequest>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.MembershipWithdrawal> MembershipWithdrawals => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.MembershipWithdrawal>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.MembershipWithdrawalLine> MembershipWithdrawalLines => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.MembershipWithdrawalLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.AssemblyDistribution> AssemblyDistributions => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.AssemblyDistribution>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.AssemblyDistributionLine> AssemblyDistributionLines => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.AssemblyDistributionLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.AssemblyReturnBase> AssemblyReturnBases => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.AssemblyReturnBase>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.DeceasedHolderCase> DeceasedHolderCases => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.DeceasedHolderCase>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.UnclaimedBalance> UnclaimedBalances => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes.UnclaimedBalance>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Liquidity.LiquidityFundSnapshot> LiquidityFundSnapshots => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Liquidity.LiquidityFundSnapshot>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Liquidity.LiquidityFundHolding> LiquidityFundHoldings => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Liquidity.LiquidityFundHolding>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.AssociateInboundMessage> AssociateInboundMessages => Set<IngenIA365ERP.Domain.Entities.Core.AssociateInboundMessage>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Documents.IssuedDocumentAccount> IssuedDocumentAccounts => Set<IngenIA365ERP.Domain.Entities.Lending.Documents.IssuedDocumentAccount>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.AccountPayoutOrder> AccountPayoutOrders => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.AccountPayoutOrder>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Transactions.MemberAccountOperation> MemberAccountOperations => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Transactions.MemberAccountOperation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Transactions.MemberAccountTransaction> MemberAccountTransactions => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Transactions.MemberAccountTransaction>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Projections.MemberAccountDailyPosition> MemberAccountDailyPositions => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Projections.MemberAccountDailyPosition>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Projections.MemberAccountControl> MemberAccountControls => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Projections.MemberAccountControl>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration.DepositLineVersion> DepositLineVersions => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration.DepositLineVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration.DepositLineRateTier> DepositLineRateTiers => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration.DepositLineRateTier>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration.ContributionLineVersion> ContributionLineVersions => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration.ContributionLineVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Transactions.GmfMonthlyUsage> GmfMonthlyUsages => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Transactions.GmfMonthlyUsage>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Transactions.InterestSettlement> InterestSettlements => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Transactions.InterestSettlement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Transactions.WithholdingAccumulation> WithholdingAccumulations => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Transactions.WithholdingAccumulation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationLineEquivalenceRow> MigrationLineEquivalenceRows => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationLineEquivalenceRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationContributionAccountRow> MigrationContributionAccountRows => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationContributionAccountRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationAccountRow> MigrationAccountRows => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationAccountRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationAccountPartyRow> MigrationAccountPartyRows => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationAccountPartyRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationAccountInstallmentRow> MigrationAccountInstallmentRows => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationAccountInstallmentRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationGmfExemptionRow> MigrationGmfExemptionRows => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationGmfExemptionRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationHoldRow> MigrationHoldRows => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationHoldRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationTaxYearRow> MigrationTaxYearRows => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationTaxYearRow>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration.DepositLineCharge> DepositLineCharges => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration.DepositLineCharge>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.AccountCharge> AccountCharges => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.AccountCharge>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.AccountChargeExemption> AccountChargeExemptions => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.AccountChargeExemption>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.DirectDebitMandate> DirectDebitMandates => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.DirectDebitMandate>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.MemberAccountTermsVersion> MemberAccountTermsVersions => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.MemberAccountTermsVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.TermDepositScheduleItem> TermDepositScheduleItems => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.TermDepositScheduleItem>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration.NegotiatedRateRule> NegotiatedRateRules => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration.NegotiatedRateRule>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.NegotiatedRateRequest> NegotiatedRateRequests => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.NegotiatedRateRequest>();
    public DbSet<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationTermDepositRow> MigrationTermDepositRows => Set<IngenIA365ERP.Domain.Entities.Lending.Deposits.Migration.MigrationTermDepositRow>();
    // ---- Feature 015 (T0028, T0033, T0036, T0039): plataforma y esqueleto de Recaudo y Tesorería ----
    public DbSet<IngenIA365ERP.Domain.Entities.Core.PersonBankAccount> PersonBankAccounts => Set<IngenIA365ERP.Domain.Entities.Core.PersonBankAccount>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.GoLive.GoLiveChecklist> GoLiveChecklists => Set<IngenIA365ERP.Domain.Entities.Core.GoLive.GoLiveChecklist>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.GoLive.GoLiveChecklistItem> GoLiveChecklistItems => Set<IngenIA365ERP.Domain.Entities.Core.GoLive.GoLiveChecklistItem>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Sequence> Sequences => Set<IngenIA365ERP.Domain.Entities.Core.Sequence>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ReceiptsSetup> ReceiptsSetups => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ReceiptsSetup>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerControl> PayerControls => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerControl>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasurySetup> TreasurySetups => Set<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasurySetup>();
    // ---- Feature 015, fases 3 a 6: Recaudo y Tesorería ----
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.UserCollectionPointScope> UserCollectionPointScopes => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.UserCollectionPointScope>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.UserCashBoxScope> UserCashBoxScopes => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.UserCashBoxScope>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.UserPaymasterScope> UserPaymasterScopes => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.UserPaymasterScope>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.UserBankAccountScope> UserBankAccountScopes => Set<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.UserBankAccountScope>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.CollectionPoint> CollectionPoints => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.CollectionPoint>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.CashBox> CashBoxes => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.CashBox>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.CashBoxCashier> CashBoxCashiers => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.CashBoxCashier>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.PaymentMeansCollectionPoint> PaymentMeansCollectionPoints => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.PaymentMeansCollectionPoint>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ReceiptDocumentType> ReceiptDocumentTypes => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ReceiptDocumentType>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.MiscConcept> MiscConcepts => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.MiscConcept>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.MiscConceptThirdParty> MiscConceptThirdParties => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.MiscConceptThirdParty>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.MiscConceptDiscountOption> MiscConceptDiscountOptions => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.MiscConceptDiscountOption>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ContingencyBook> ContingencyBooks => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ContingencyBook>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.SupervisorDelegation> SupervisorDelegations => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.SupervisorDelegation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ChannelModalityRule> ChannelModalityRules => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ChannelModalityRule>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Vaults.Vault> Vaults => Set<IngenIA365ERP.Domain.Entities.Receipts.Vaults.Vault>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultCustodian> VaultCustodians => Set<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultCustodian>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CollectionPointDay> CollectionPointDays => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CollectionPointDay>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSession> ReceiptsCashSessions => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSession>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCount> ReceiptsCashCounts => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCount>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountLine> ReceiptsCashCountLines => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountDenomination> ReceiptsCashCountDenominations => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountDenomination>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountTerminalBatch> ReceiptsCashCountTerminalBatches => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountTerminalBatch>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountReference> CashCountReferences => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountReference>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashMovement> CashMovements => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashMovement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashMovementDenomination> CashMovementDenominations => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashMovementDenomination>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSessionAdjustment> CashSessionAdjustments => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSessionAdjustment>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSessionReopenRequest> CashSessionReopenRequests => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSessionReopenRequest>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DayClose> ReceiptsDayCloses => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DayClose>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DayCloseLine> ReceiptsDayCloseLines => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DayCloseLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DayCloseReopening> ReceiptsDayCloseReopenings => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DayCloseReopening>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DailySquare> DailySquares => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DailySquare>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashierReceivable> CashierReceivables => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashierReceivable>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.PosDeliveryRejection> PosDeliveryRejections => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.PosDeliveryRejection>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSurplus> CashSurpluses => Set<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSurplus>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultMovement> VaultMovements => Set<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultMovement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultMovementDenomination> VaultMovementDenominations => Set<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultMovementDenomination>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultDenominationBalance> VaultDenominationBalances => Set<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultDenominationBalance>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.CashOperation> CashOperations => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.CashOperation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.Receipt> IssuedReceipts => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.Receipt>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptMeans> ReceiptMeans => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptMeans>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptApplication> ReceiptApplications => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptApplication>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptApplicationPortion> ReceiptApplicationPortions => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptApplicationPortion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.SourceOfFundsDeclaration> SourceOfFundsDeclarations => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.SourceOfFundsDeclaration>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptVoiding> ReceiptVoidings => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptVoiding>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.ModuleReversal> ModuleReversals => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.ModuleReversal>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.PendingApplication> PendingApplications => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.PendingApplication>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.PendingApplicationResolution> PendingApplicationResolutions => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.PendingApplicationResolution>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.CashDisbursement> CashDisbursements => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.CashDisbursement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.CashDisbursementVoiding> CashDisbursementVoidings => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.CashDisbursementVoiding>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Banks.IdentificationRule> IdentificationRules => Set<IngenIA365ERP.Domain.Entities.Receipts.Banks.IdentificationRule>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Banks.ReportedDeposit> ReportedDeposits => Set<IngenIA365ERP.Domain.Entities.Receipts.Banks.ReportedDeposit>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterCalendarEntry> PaymasterCalendar => Set<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterCalendarEntry>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Compliance.CashTransactionReport> CashTransactionReports => Set<IngenIA365ERP.Domain.Entities.Receipts.Compliance.CashTransactionReport>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Compliance.CashTransactionReportLine> CashTransactionReportLines => Set<IngenIA365ERP.Domain.Entities.Receipts.Compliance.CashTransactionReportLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.CommercialReceivableApplication> CommercialReceivableApplications => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.CommercialReceivableApplication>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerCreditBalance> PayerCreditBalances => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerCreditBalance>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerCreditBalanceMovement> PayerCreditBalanceMovements => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerCreditBalanceMovement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerReceivable> PayerReceivables => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerReceivable>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptsInboundMessage> ReceiptsInboundMessages => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptsInboundMessage>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsActivation> ReceiptsActivations => Set<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsActivation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryActivation> TreasuryActivations => Set<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryActivation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.OwnBankAccount> OwnBankAccounts => Set<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.OwnBankAccount>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.LiquidityFundUse> LiquidityFundUses => Set<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.LiquidityFundUse>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.TreasuryInboundMessage> TreasuryInboundMessages => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.TreasuryInboundMessage>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentOrder> PaymentOrders => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentOrder>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.PriorSupplierInvoice> PriorSupplierInvoices => Set<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.PriorSupplierInvoice>();
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.PriorSupplierInvoiceLine> PriorSupplierInvoiceLines => Set<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.PriorSupplierInvoiceLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.SupplierCredit> SupplierCredits => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.SupplierCredit>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.SupplierCreditApplication> SupplierCreditApplications => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.SupplierCreditApplication>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentBatch> PaymentBatches => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentBatch>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentBatchItem> PaymentBatchItems => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentBatchItem>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentFile> PaymentFiles => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentFile>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentFileLine> PaymentFileLines => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentFileLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentResponse> PaymentResponses => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentResponse>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentResponseLine> PaymentResponseLines => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentResponseLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.DisbursementResult> DisbursementResults => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.DisbursementResult>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.Integration.OwnBankAccountLink> OwnBankAccountLinks => Set<IngenIA365ERP.Domain.Entities.Accounting.Integration.OwnBankAccountLink>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.Integration.ReceiptsPostingRule> ReceiptsPostingRules => Set<IngenIA365ERP.Domain.Entities.Accounting.Integration.ReceiptsPostingRule>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.Integration.TreasuryPostingRule> TreasuryPostingRules => Set<IngenIA365ERP.Domain.Entities.Accounting.Integration.TreasuryPostingRule>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.Integration.ReceiptsVoucherMapping> ReceiptsVoucherMappings => Set<IngenIA365ERP.Domain.Entities.Accounting.Integration.ReceiptsVoucherMapping>();
    // Feature 039 (frente D): facturas de servicios y gastos.
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoice> ServiceInvoices => Set<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoice>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceLine> ServiceInvoiceLines => Set<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceTax> ServiceInvoiceTaxes => Set<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceTax>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoicePartySnapshot> ServiceInvoicePartySnapshots => Set<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoicePartySnapshot>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceRadianEvent> ServiceInvoiceRadianEvents => Set<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceRadianEvent>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceDefault> ServiceInvoiceDefaults => Set<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceDefault>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.Integration.TreasuryVoucherMapping> TreasuryVoucherMappings => Set<IngenIA365ERP.Domain.Entities.Accounting.Integration.TreasuryVoucherMapping>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.Integration.ReceiptsPosting> ReceiptsPostings => Set<IngenIA365ERP.Domain.Entities.Accounting.Integration.ReceiptsPosting>();
    public DbSet<IngenIA365ERP.Domain.Entities.Accounting.Integration.TreasuryPosting> TreasuryPostings => Set<IngenIA365ERP.Domain.Entities.Accounting.Integration.TreasuryPosting>();
    // Feature 015, fases 11 a 16 (DbSets).
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Statements.BankStatement> TreasuryBankStatements => Set<IngenIA365ERP.Domain.Entities.Treasury.Statements.BankStatement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Statements.BankStatementLine> TreasuryBankStatementLines => Set<IngenIA365ERP.Domain.Entities.Treasury.Statements.BankStatementLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.LendingDisbursementFile> LendingDisbursementFiles => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.LendingDisbursementFile>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.LendingDisbursementFileOrder> LendingDisbursementFileOrders => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.LendingDisbursementFileOrder>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Banks.BankItemIdentification> BankItemIdentifications => Set<IngenIA365ERP.Domain.Entities.Receipts.Banks.BankItemIdentification>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Banks.UnidentifiedItem> UnidentifiedItems => Set<IngenIA365ERP.Domain.Entities.Receipts.Banks.UnidentifiedItem>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Banks.UnidentifiedItemResolution> UnidentifiedItemResolutions => Set<IngenIA365ERP.Domain.Entities.Receipts.Banks.UnidentifiedItemResolution>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Banks.ProcessingRun> ProcessingRuns => Set<IngenIA365ERP.Domain.Entities.Receipts.Banks.ProcessingRun>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Banks.ProcessingRunLine> ProcessingRunLines => Set<IngenIA365ERP.Domain.Entities.Receipts.Banks.ProcessingRunLine>();
    DbSet<DebitCard> IApplicationDbContext.DebitCards => throw new NotImplementedException();
    DbSet<DebitAgreementParameter> IApplicationDbContext.DebitAgreementParameters => throw new NotImplementedException();
    DbSet<PosTerminal> IApplicationDbContext.PosTerminals => throw new NotImplementedException();
    DbSet<DebitDailyParameter> IApplicationDbContext.DebitDailyParameters => throw new NotImplementedException();
    DbSet<DebitTransaction> IApplicationDbContext.DebitTransactions => throw new NotImplementedException();
    DbSet<DebitAgreement> IApplicationDbContext.DebitAgreements => throw new NotImplementedException();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PayrollDeductionFile> ReceiptsPayrollDeductionFiles => Set<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PayrollDeductionFile>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PayrollDeductionFileLine> ReceiptsPayrollDeductionFileLines => Set<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PayrollDeductionFileLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PayrollFileSending> PayrollFileSendings => Set<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PayrollFileSending>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterResponse> PaymasterResponses => Set<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterResponse>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterResponseLine> PaymasterResponseLines => Set<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterResponseLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterRemittance> PaymasterRemittances => Set<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterRemittance>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterRemittanceLine> PaymasterRemittanceLines => Set<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterRemittanceLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceivedCheck> ReceivedChecks => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceivedCheck>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceivedCheckEvent> ReceivedCheckEvents => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceivedCheckEvent>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.CheckReturnCause> CheckReturnCauses => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.CheckReturnCause>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.Checkbook> Checkbooks => Set<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.Checkbook>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.IssuedCheck> IssuedChecks => Set<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.IssuedCheck>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.IssuedCheckEvent> IssuedCheckEvents => Set<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.IssuedCheckEvent>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Remittances.CashRemittance> CashRemittances => Set<IngenIA365ERP.Domain.Entities.Treasury.Remittances.CashRemittance>();
    // Feature 015, R2 (fase 37): el lote de canje de los cheques recibidos.
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Operations.ClearingBatch> ClearingBatches => Set<IngenIA365ERP.Domain.Entities.Receipts.Operations.ClearingBatch>();
    // Feature 015, T2 (fase 44): conciliación de adquirentes.
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.AcquirerSettlement> TreasuryAcquirerSettlements => Set<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.AcquirerSettlement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.AcquirerSettlementLine> TreasuryAcquirerSettlementLines => Set<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.AcquirerSettlementLine>();
    // Feature 015, T2 (fase 43): flujo de caja y liquidez.
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Liquidity.CashFlowCategory> TreasuryCashFlowCategories => Set<IngenIA365ERP.Domain.Entities.Treasury.Liquidity.CashFlowCategory>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Liquidity.CashFlowProjection> TreasuryCashFlowProjections => Set<IngenIA365ERP.Domain.Entities.Treasury.Liquidity.CashFlowProjection>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Liquidity.LiquiditySnapshot> TreasuryLiquiditySnapshots => Set<IngenIA365ERP.Domain.Entities.Treasury.Liquidity.LiquiditySnapshot>();
    // Feature 015, T2 (fase 42): los pagos de facturas informados a Comercial.
    public DbSet<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.SupplierInvoicePayment> SupplierInvoicePayments => Set<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.SupplierInvoicePayment>();
    // Feature 015, T2 (fase 41): conciliación completa.
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.ReconciliationRule> TreasuryReconciliationRules => Set<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.ReconciliationRule>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.BankNote> TreasuryBankNotes => Set<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.BankNote>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.PayrollDispersion> TreasuryPayrollDispersions => Set<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.PayrollDispersion>();
    // Feature 015, T2 (fase 40): los pendientes heredados.
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Activation.LegacyPendingLoad> TreasuryLegacyPendingLoads => Set<IngenIA365ERP.Domain.Entities.Treasury.Activation.LegacyPendingLoad>();
    // Feature 015, R2 (fase 38): convenios.
    // Feature 021: el canal digital del asociado.
    public DbSet<IngenIA365ERP.Domain.Entities.Channel.ChannelSettings> ChannelSettings => Set<IngenIA365ERP.Domain.Entities.Channel.ChannelSettings>();
    public DbSet<IngenIA365ERP.Domain.Entities.Channel.ChannelLegalText> ChannelLegalTexts => Set<IngenIA365ERP.Domain.Entities.Channel.ChannelLegalText>();
    public DbSet<IngenIA365ERP.Domain.Entities.Channel.ChannelPaymentDestination> ChannelPaymentDestinations => Set<IngenIA365ERP.Domain.Entities.Channel.ChannelPaymentDestination>();
    public DbSet<IngenIA365ERP.Domain.Entities.Channel.ChannelPublishedConcept> ChannelPublishedConcepts => Set<IngenIA365ERP.Domain.Entities.Channel.ChannelPublishedConcept>();
    public DbSet<IngenIA365ERP.Domain.Entities.Channel.ChannelOption> ChannelOptions => Set<IngenIA365ERP.Domain.Entities.Channel.ChannelOption>();
    public DbSet<IngenIA365ERP.Domain.Entities.Channel.ChannelEnablement> ChannelEnablements => Set<IngenIA365ERP.Domain.Entities.Channel.ChannelEnablement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Channel.ChannelContactUpdate> ChannelContactUpdates => Set<IngenIA365ERP.Domain.Entities.Channel.ChannelContactUpdate>();
    public DbSet<IngenIA365ERP.Domain.Entities.Channel.ChannelPaymentNotice> ChannelPaymentNotices => Set<IngenIA365ERP.Domain.Entities.Channel.ChannelPaymentNotice>();
    public DbSet<IngenIA365ERP.Domain.Entities.Channel.ChannelPaymentNoticeItem> ChannelPaymentNoticeItems => Set<IngenIA365ERP.Domain.Entities.Channel.ChannelPaymentNoticeItem>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Agreements.CollectionAgreement> CollectionAgreements => Set<IngenIA365ERP.Domain.Entities.Receipts.Agreements.CollectionAgreement>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Agreements.CollectionAgreementVersion> CollectionAgreementVersions => Set<IngenIA365ERP.Domain.Entities.Receipts.Agreements.CollectionAgreementVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Agreements.PaymentReference> PaymentReferences => Set<IngenIA365ERP.Domain.Entities.Receipts.Agreements.PaymentReference>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Agreements.AgreementFile> AgreementFiles => Set<IngenIA365ERP.Domain.Entities.Receipts.Agreements.AgreementFile>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Agreements.AgreementFileLine> AgreementFileLines => Set<IngenIA365ERP.Domain.Entities.Receipts.Agreements.AgreementFileLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Agreements.GatewayFile> GatewayFiles => Set<IngenIA365ERP.Domain.Entities.Receipts.Agreements.GatewayFile>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Agreements.GatewayFileLine> GatewayFileLines => Set<IngenIA365ERP.Domain.Entities.Receipts.Agreements.GatewayFileLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Agreements.AgreementReconciliation> AgreementReconciliations => Set<IngenIA365ERP.Domain.Entities.Receipts.Agreements.AgreementReconciliation>();
    // Feature 015, T1 (fase 35): el comprobante de pago.
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentVoucher> PaymentVouchers => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentVoucher>();
    // Feature 015, T1 (fase 34): el catálogo de órdenes manuales, los firmantes y los tokens.
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Payments.ManualOrderConcept> ManualOrderConcepts => Set<IngenIA365ERP.Domain.Entities.Treasury.Payments.ManualOrderConcept>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.BankAccountSigner> BankAccountSigners => Set<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.BankAccountSigner>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.BankAccountToken> BankAccountTokens => Set<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.BankAccountToken>();
    // Feature 015, T1 (fase 33): los traslados entre cuentas propias y el cierre del mes de los cheques.
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Remittances.Transfer> TreasuryTransfers => Set<IngenIA365ERP.Domain.Entities.Treasury.Remittances.Transfer>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.MonthEndCheckRun> MonthEndCheckRuns => Set<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.MonthEndCheckRun>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Compliance.CashTransaction> ReceiptsCashTransactions => Set<IngenIA365ERP.Domain.Entities.Receipts.Compliance.CashTransaction>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Compliance.ComplianceAlertLog> ReceiptsComplianceAlertLogs => Set<IngenIA365ERP.Domain.Entities.Receipts.Compliance.ComplianceAlertLog>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Compliance.ScreeningRelease> ScreeningReleases => Set<IngenIA365ERP.Domain.Entities.Receipts.Compliance.ScreeningRelease>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Configuration.TransferAccount> TransferAccounts => Set<IngenIA365ERP.Domain.Entities.Receipts.Configuration.TransferAccount>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.Reconciliation> TreasuryReconciliations => Set<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.Reconciliation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.ReconciliationMatch> TreasuryReconciliationMatches => Set<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.ReconciliationMatch>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.ReconcilingItem> TreasuryReconcilingItems => Set<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.ReconcilingItem>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsOpeningSquare> ReceiptsOpeningSquares => Set<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsOpeningSquare>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsOpeningSquareLine> ReceiptsOpeningSquareLines => Set<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsOpeningSquareLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsReferenceFigure> ReceiptsReferenceFigures => Set<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsReferenceFigure>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryOpeningSquare> TreasuryOpeningSquares => Set<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryOpeningSquare>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryOpeningSquareLine> TreasuryOpeningSquareLines => Set<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryOpeningSquareLine>();
    public DbSet<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryReferenceFigure> TreasuryReferenceFigures => Set<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryReferenceFigure>();

    // Feature 020 (data-model §2, §3): Transporte y conectores de la cooperativa.
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.TransportCatalogItem> TransportCatalogItems => Set<IngenIA365ERP.Domain.Entities.Transport.TransportCatalogItem>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.TransportDocumentType> TransportDocumentTypes => Set<IngenIA365ERP.Domain.Entities.Transport.TransportDocumentType>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.Vehicle> Vehicles => Set<IngenIA365ERP.Domain.Entities.Transport.Vehicle>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.VehicleEvent> VehicleEvents => Set<IngenIA365ERP.Domain.Entities.Transport.VehicleEvent>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.VehicleEquipment> VehicleEquipment => Set<IngenIA365ERP.Domain.Entities.Transport.VehicleEquipment>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.VehicleDocument> VehicleDocuments => Set<IngenIA365ERP.Domain.Entities.Transport.VehicleDocument>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.Driver> Drivers => Set<IngenIA365ERP.Domain.Entities.Transport.Driver>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.DriverAssignment> DriverAssignments => Set<IngenIA365ERP.Domain.Entities.Transport.DriverAssignment>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.TransportService> TransportServices => Set<IngenIA365ERP.Domain.Entities.Transport.TransportService>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.VehicleSubscription> VehicleSubscriptions => Set<IngenIA365ERP.Domain.Entities.Transport.VehicleSubscription>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.SubscriptionPrice> SubscriptionPrices => Set<IngenIA365ERP.Domain.Entities.Transport.SubscriptionPrice>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.BillingPolicy> TransportBillingPolicies => Set<IngenIA365ERP.Domain.Entities.Transport.BillingPolicy>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.BillingRun> TransportBillingRuns => Set<IngenIA365ERP.Domain.Entities.Transport.BillingRun>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.ServiceCharge> ServiceCharges => Set<IngenIA365ERP.Domain.Entities.Transport.ServiceCharge>();
    public DbSet<IngenIA365ERP.Domain.Entities.Transport.ChargeAllocation> ChargeAllocations => Set<IngenIA365ERP.Domain.Entities.Transport.ChargeAllocation>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Connectors.Connector> Connectors => Set<IngenIA365ERP.Domain.Entities.Core.Connectors.Connector>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorVersion> ConnectorVersions => Set<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorVersion>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorCredential> ConnectorCredentials => Set<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorCredential>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorRequest> ConnectorRequests => Set<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorRequest>();
    public DbSet<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorCall> ConnectorCalls => Set<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorCall>();
    public DbSet<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundClient> InboundClients => Set<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundClient>();
    public DbSet<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundServiceMapping> InboundServiceMappings => Set<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundServiceMapping>();
    public DbSet<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundTransaction> InboundTransactions => Set<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundTransaction>();
    public DbSet<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundTransactionEvent> InboundTransactionEvents => Set<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundTransactionEvent>();
    public DbSet<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundWebhookDelivery> InboundWebhookDeliveries => Set<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundWebhookDelivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Ignorar entidades transitivamente alcanzables que no necesitamos.
        // Feature 008: City sí entra (PersonFactory valida CityPublicId). Feature 012 (T113): también su departamento y
        // país, que DivipolaSeeder crea cuando faltan.
        modelBuilder.Ignore<Spouse>();
        modelBuilder.Ignore<Subscription>();
        modelBuilder.Ignore<TenantSetting>();
        modelBuilder.Ignore<TenantBranch>();
        modelBuilder.Ignore<BankStatementLine>();

        base.OnModelCreating(modelBuilder);

        // Feature 021: el canal digital, con su filtro de borrado lógico y sin RowVersion (InMemory), como el modelo real.
        modelBuilder.Entity<HeldEmail>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); b.HasMany(x => x.Attachments).WithOne().HasForeignKey(x => x.HeldEmailId); });
        modelBuilder.Entity<HeldEmailAttachment>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Channel.ChannelSettings>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Channel.ChannelLegalText>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Channel.ChannelPaymentDestination>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Channel.ChannelPublishedConcept>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Channel.ChannelOption>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Channel.ChannelEnablement>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Channel.ChannelContactUpdate>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Channel.ChannelPaymentNoticeItem>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Channel.ChannelPaymentNotice>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); b.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.PaymentNoticeId); });
        // Feature 015 (T0028, T0033, T0036): las entidades nuevas con su filtro de borrado lógico, sin RowVersion (InMemory).
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.PersonBankAccount>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.GoLive.GoLiveChecklist>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.GoLive.GoLiveChecklistItem>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.Sequence>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ReceiptsSetup>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerControl>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasurySetup>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        // Feature 015 (corrida del 2026-10-26): los cuadres, las cifras de referencia y la conciliación también se borran lógicamente, como en el modelo real.
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsOpeningSquare>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsOpeningSquareLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsReferenceFigure>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryOpeningSquare>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryOpeningSquareLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryReferenceFigure>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });

        // Feature 020: Transporte y conectores, con su filtro de borrado lógico, sin RowVersion (InMemory).
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.TransportCatalogItem>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.TransportDocumentType>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.Vehicle>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.VehicleEvent>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.VehicleEquipment>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.VehicleDocument>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.Driver>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.DriverAssignment>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.TransportService>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.VehicleSubscription>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.SubscriptionPrice>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.BillingPolicy>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.BillingRun>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.ServiceCharge>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Transport.ChargeAllocation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.Connectors.Connector>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorVersion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorCredential>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorRequest>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.Connectors.ConnectorCall>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundClient>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundServiceMapping>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundTransaction>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundTransactionEvent>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Integration.Inbound.InboundWebhookDelivery>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.Reconciliation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.ReconciliationMatch>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.ReconcilingItem>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.UserCollectionPointScope>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.UserCashBoxScope>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.UserPaymasterScope>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.UserBankAccountScope>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.CollectionPoint>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.CashBox>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.CashBoxCashier>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.PaymentMeansCollectionPoint>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Pos.CashRegisterCashier>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ReceiptDocumentType>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.MiscConcept>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ContingencyBook>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.SupervisorDelegation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.ChannelModalityRule>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Vaults.Vault>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultCustodian>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CollectionPointDay>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSession>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCount>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountDenomination>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountTerminalBatch>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashCountReference>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashMovement>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashMovementDenomination>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSessionAdjustment>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSessionReopenRequest>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DayClose>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DayCloseLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DayCloseReopening>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.DailySquare>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashierReceivable>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.PosDeliveryRejection>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Sessions.CashSurplus>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultMovement>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultMovementDenomination>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Vaults.VaultDenominationBalance>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.CashOperation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.Receipt>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        // Feature 015, fases 7 a 10: las entidades de Tesorería, de la integración contable de su cuenta, de los reversos y de la activación.
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.OwnBankAccount>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.LiquidityFundUse>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.TreasuryInboundMessage>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentOrder>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentBatch>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentBatchItem>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentFile>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentFileLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentResponse>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentResponseLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.DisbursementResult>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Activation.TreasuryActivation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.Integration.OwnBankAccountLink>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.Integration.ReceiptsPostingRule>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.Integration.TreasuryPostingRule>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.Integration.ReceiptsVoucherMapping>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoice>(b => { b.Ignore("RowVersion"); b.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierPersonId); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceTax>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoicePartySnapshot>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceRadianEvent>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices.ServiceInvoiceDefault>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.Integration.TreasuryVoucherMapping>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.Integration.ReceiptsPosting>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.Integration.TreasuryPosting>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptVoiding>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PayrollDeductionFile>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PayrollDeductionFileLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PayrollFileSending>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterResponse>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterResponseLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterRemittance>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterRemittanceLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceivedCheck>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceivedCheckEvent>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.CheckReturnCause>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.Checkbook>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.IssuedCheck>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.IssuedCheckEvent>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Remittances.CashRemittance>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.ClearingBatch>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Activation.LegacyPendingLoad>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.SupplierInvoicePayment>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Liquidity.CashFlowCategory>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Liquidity.CashFlowProjection>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Liquidity.LiquiditySnapshot>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.AcquirerSettlement>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.AcquirerSettlementLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.ReconciliationRule>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.BankNote>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.PayrollDispersion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Agreements.CollectionAgreement>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Agreements.CollectionAgreementVersion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Agreements.PaymentReference>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Agreements.AgreementFile>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Agreements.AgreementFileLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Agreements.GatewayFile>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Agreements.GatewayFileLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Agreements.AgreementReconciliation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.PaymentVoucher>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.ManualOrderConcept>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.BankAccountSigner>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.BankAccounts.BankAccountToken>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Remittances.Transfer>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Checkbooks.MonthEndCheckRun>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Compliance.CashTransaction>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Compliance.ComplianceAlertLog>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Compliance.ScreeningRelease>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Configuration.TransferAccount>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Statements.BankStatement>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Statements.BankStatementLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.LendingDisbursementFile>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.LendingDisbursementFileOrder>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Banks.BankItemIdentification>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Banks.UnidentifiedItem>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Banks.UnidentifiedItemResolution>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Banks.ProcessingRun>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Banks.ProcessingRunLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.ModuleReversal>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.PendingApplication>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.PendingApplicationResolution>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.CashDisbursement>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.CashDisbursementVoiding>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Banks.IdentificationRule>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Banks.ReportedDeposit>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Paymasters.PaymasterCalendarEntry>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Compliance.CashTransactionReport>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Compliance.CashTransactionReportLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.CommercialReceivableApplication>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerCreditBalance>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerCreditBalanceMovement>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.PayerReceivable>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptsInboundMessage>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Activation.ReceiptsActivation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptMeans>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptApplication>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.ReceiptApplicationPortion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Receipts.Operations.SourceOfFundsDeclaration>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        // 2026-12-01: las corridas masivas de aportes, con su filtro de borrado lógico, sin RowVersion (InMemory).
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.ContributionBulkRun>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts.ContributionBulkRunLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Adjustments.AdjustmentNote>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Adjustments.AdjustmentNoteLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Adjustments.AdjustmentReason>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        // Feature 041: el asistente, con su filtro de borrado lógico, sin RowVersion (InMemory).
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Assistant.AssistantConversation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Assistant.AssistantMessage>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Assistant.AssistantFeedback>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        // Feature 013 (T0236): Cartera nueva con su filtro de borrado lógico, sin RowVersion (InMemory).
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.CreditReportClaim>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.DebtorMessage>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.DebtorMessageEvent>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.PriorNotice>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.CommercialTermEquivalence>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.ContributionBalanceLoad>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineCollateralRule>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineDocumentRequirement>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineInsurance>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineRateBand>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.CreditLineVersion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.LendingFactType>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.LendingNumberSequence>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.LendingSetup>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Configuration.UserCreditLineScope>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Documents.IssuedDocumentEvent>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Documents.IssuedDocumentLoan>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Documents.IssuedLendingDocument>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Documents.SignatureDocumentTemplate>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Documents.SignatureDocumentField>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Documents.SignatureDocumentSet>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Documents.RegulatoryFile>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Documents.RegulatoryFileLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.AttributionLevel>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.AttributionMatrix>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.AttributionRule>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.CaseParticipation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.ConnectedGroup>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.ConnectedGroupMember>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.CreditDecision>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.GoverningBody>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.GoverningBodyMember>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.GoverningBodyRuleVersion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.RelatedParty>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.Session>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.SessionAttendance>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.SessionItem>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Governance.SessionVote>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Integration.AccountingFactPart>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingInboundMessage>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingInboundMessageEvaluation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingProcessRun>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Integration.LendingProcessRunError>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Loans.InsolvencyProceeding>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Loans.InsuranceClaim>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Loans.Loan>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Loans.LoanControl>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Loans.LoanParty>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Loans.LoanTermsVersion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.LendingActivation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationArrearsHistoryRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationAuthorizationRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationBalanceRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationBlockRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationBureauReportRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationChargedOffRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationClaimRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationCoDebtorRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationCollateralRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationCreditLimitRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationInstallmentRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoad>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoadDifference>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoadPart>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationLoanRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationPriorNoticeRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationRelatedPartyRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationRestructuringRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationRiskDataRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationSaleReconciliation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.MigrationSaleRow>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Migration.ProvisionalCollection>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementFile>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementFileLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementOrder>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.DisbursementOrderResult>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.InstallmentNonDeduction>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanOperation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.BureauQuery>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.Collateral>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplication>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplicationCheck>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplicationDocument>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditApplicationParty>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditLimit>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.CreditScore>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.DebtorBlock>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.DebtorControl>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.LoanNumberReservation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.PrepaymentPreference>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.PromissoryNote>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Origination.ScreeningResult>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Payroll.LoanPayrollLink>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreement>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementVersion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementContact>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollAgreementResultCode>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionFile>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionFileLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Payroll.PayrollDeductionResult>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Payroll.NonDeductionFollowUp>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanNovelty>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanNoveltyLoan>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.LoanNoveltyConsent>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.Waiver>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.WaiverLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.WriteOffBatch>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Operations.WriteOffBatchItem>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.PortfolioEvaluation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.PortfolioEvaluationLoan>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.MessageCampaign>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectionStage>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectionStageHistoryEntry>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectorAssignmentRule>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectorAssignment>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.CollectionAction>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.PaymentPromise>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.PaymentAgreement>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.PaymentAgreementInstallment>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.LegalProcess>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Collections.LegalProcessAction>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Projections.LoanDailyPosition>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Schedules.RepaymentInstallment>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Schedules.RepaymentScheduleVersion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Transactions.LoanTransaction>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyClose>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyCloseLoan>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyCloseGeneralImpairment>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyCloseReopening>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.LoanArrearsHistoryEntry>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.AnalysisRating>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.RiskPolicyVersion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.ImpairmentModelElection>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); b.Ignore(x => x.Segmentos); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.ArrearsHistoryLoad>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.MonthlyCloseLoan>(b => b.Ignore(x => x.EnlaceValido));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.AnalysisRating>(b => b.Ignore(x => x.Vigente));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Lending.Risk.RiskPolicyVersion>(b => b.Ignore(x => x.Status));

        modelBuilder.Entity<User>(b =>
        {
            b.Ignore(u => u.Person);
            b.Ignore("RowVersion");
            b.HasMany(u => u.Roles).WithMany(r => r.Users);
        });
        modelBuilder.Entity<Role>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<RefreshToken>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<LoginAttempt>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<UserTenantAssignment>(b => { b.Ignore(a => a.Tenant); b.Ignore(a => a.User); b.Ignore("RowVersion"); });
        modelBuilder.Entity<UserBranchAssignment>(b => { b.Ignore(a => a.Tenant); b.Ignore(a => a.User); b.Ignore(a => a.Branch); b.Ignore("RowVersion"); });
        modelBuilder.Entity<PasswordPolicy>(b => { b.Ignore(p => p.Tenant); b.Ignore("RowVersion"); });
        modelBuilder.Entity<PasswordHistory>(b => b.Ignore(h => h.User));
        modelBuilder.Entity<MfaBackupCode>(b => { b.Ignore(c => c.User); b.Ignore("RowVersion"); });
        modelBuilder.Entity<MfaResetRequest>(b => { b.Ignore(r => r.User); b.Ignore("RowVersion"); });
        modelBuilder.Entity<Tenant>(b => { b.Ignore(t => t.Subscriptions); b.Ignore(t => t.Settings); b.Ignore("RowVersion"); });
        modelBuilder.Entity<Attachment>(b => b.Ignore("RowVersion"));

        // Nomina (feature 005): las cuentas contables y los centros de costo no hacen
        // falta para probar los handlers; el empleado se prueba sin su Person.
        // Feature 008: Employee.Person ya no se ignora — el alta en un paso enlaza la ficha a una
        // persona sin Id por navegación y la prueba tiene que ver el PersonId resuelto.
        modelBuilder.Entity<Employee>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<Associate>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<Salesperson>(b => b.Ignore("RowVersion"));
        // Feature 012 (T136): documento generico. Las dos referencias de anulacion y los dos extremos de los
        // vinculos son relaciones distintas; sin declararlas la convencion las empareja.
        modelBuilder.Entity<InventoryDocument>(b =>
        {
            b.Ignore("RowVersion");
            b.HasOne(d => d.DocumentType).WithMany().HasForeignKey(d => d.DocumentTypeId);
            b.HasMany(d => d.Lines).WithOne(l => l.Document).HasForeignKey(l => l.DocumentId);
        });
        modelBuilder.Entity<InventoryDocumentLine>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<DocumentLink>(b =>
        {
            b.Ignore("RowVersion");
            b.HasOne(l => l.SourceDocument).WithMany().HasForeignKey(l => l.SourceDocumentId);
            b.HasOne(l => l.TargetDocument).WithMany().HasForeignKey(l => l.TargetDocumentId);
            b.HasMany(l => l.LineLinks).WithOne(x => x.DocumentLink).HasForeignKey(x => x.DocumentLinkId);
        });
        modelBuilder.Entity<DocumentLineLink>(b =>
        {
            b.Ignore("RowVersion");
            b.HasOne(l => l.SourceLine).WithMany().HasForeignKey(l => l.SourceLineId);
            b.HasOne(l => l.TargetLine).WithMany().HasForeignKey(l => l.TargetLineId);
        });
        modelBuilder.Entity<DocumentPartySnapshot>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<DocumentTaxLine>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<InventoryDocumentType>(b =>
        {
            b.Ignore("RowVersion");
            b.HasMany(t => t.Warehouses).WithOne(w => w.DocumentType).HasForeignKey(w => w.DocumentTypeId);
            b.HasMany(t => t.Sequences).WithOne(s => s.DocumentType).HasForeignKey(s => s.DocumentTypeId);
        });
        modelBuilder.Entity<DocumentTypeWarehouse>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<DocumentSequence>(b => b.Ignore("RowVersion"));
        // Feature 012 (T209, US1): catalogo y bodegas, con el filtro de borrado logico de sus configuraciones (los
        // comandos confian en el: un codigo de barras dado de baja queda libre, una politica retirada no cuenta).
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.UnitOfMeasure>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductCategory>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); b.HasOne(c => c.Parent).WithMany().HasForeignKey(c => c.ParentId); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Brand>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.AccountingGroup>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.SalesChannel>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Product>(b =>
        {
            b.Ignore("RowVersion");
            b.HasQueryFilter(x => !x.IsDeleted);
            b.HasMany(p => p.Units).WithOne(u => u.Product).HasForeignKey(u => u.ProductId);
            b.HasMany(p => p.Barcodes).WithOne(x => x.Product).HasForeignKey(x => x.ProductId);
            b.HasMany(p => p.Taxes).WithOne(x => x.Product).HasForeignKey(x => x.ProductId);
            // I6 (T857): la variante y su plantilla; los componentes (dos FK a producto) y los valores de la variante.
            b.HasOne(p => p.ParentProduct).WithMany(p => p.Variants).HasForeignKey(p => p.ParentProductId);
            b.HasMany(p => p.Components).WithOne(c => c.Product).HasForeignKey(c => c.ProductId);
            b.HasMany(p => p.VariantValues).WithOne(v => v.Product).HasForeignKey(v => v.ProductId);
        });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductComponent>(b =>
        {
            b.Ignore("RowVersion");
            b.HasQueryFilter(x => !x.IsDeleted);
            b.HasOne(c => c.ComponentProduct).WithMany().HasForeignKey(c => c.ComponentProductId);
        });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.VariantAttribute>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.VariantAttributeValue>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductVariantValue>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Lot>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.Serial>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.Reservation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Pricing.Promotion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PromotionScope>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Pricing.PromotionTier>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductUnit>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductBarcode>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductTax>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Catalog.ProductAccountingGroupChange>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.WarehouseType>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.Warehouse>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); b.HasMany(w => w.Locations).WithOne(l => l.Warehouse).HasForeignKey(l => l.WarehouseId); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.WarehouseLocation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Warehousing.ReorderPolicy>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Documents.AdjustmentCause>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Security.UserWarehouseScope>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Transactions.KardexEntry>(b =>
        {
            b.Ignore("RowVersion");
            b.HasOne(k => k.ReversesEntry).WithMany().HasForeignKey(k => k.ReversesEntryId);
            b.HasOne(k => k.AffectsEntry).WithMany().HasForeignKey(k => k.AffectsEntryId);
        });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Projections.StockBalance>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Projections.StockDetail>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Projections.CostState>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Periods.InventorySetup>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Periods.InventoryPeriod>(b => { b.Ignore("RowVersion"); b.Ignore(x => x.Inicio); b.Ignore(x => x.Fin); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Periods.PeriodClosingBalance>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.GoLive.WarehouseActivation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.GoLive.LegacyFigure>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.SupplierInvoiceDetail>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        // Feature 039: la factura anterior del proveedor y su saldo a favor.
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.PriorSupplierInvoice>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.PriorSupplierInvoiceLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); b.HasOne(x => x.Invoice).WithMany(f => f.Lines).HasForeignKey(x => x.PriorSupplierInvoiceId); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.SupplierCredit>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Treasury.Payments.SupplierCreditApplication>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); b.HasOne(x => x.Credit).WithMany(c => c.Applications).HasForeignKey(x => x.SupplierCreditId); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.SupplierInvoiceEvent>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Documents.TransferDiscrepancy>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Documents.CountSnapshotLine>(b =>
        {
            b.Ignore("RowVersion");
            b.HasQueryFilter(x => !x.IsDeleted);
            b.HasMany(x => x.Captures).WithOne(c => c.SnapshotLine).HasForeignKey(c => c.SnapshotLineId);
        });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Documents.CountCapture>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        // I5 (T835): cruce, reparto de costos adicionales, capas PEPS y consumos.
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.PurchaseMatchLine>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Purchasing.LandedCostAllocation>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Projections.CostLayer>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Inventory.Transactions.LayerConsumption>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.Taxes.TaxDefinition>(b =>
        {
            b.Ignore("RowVersion");
            b.HasOne(d => d.TaxedOnDefinition).WithMany().HasForeignKey(d => d.TaxedOnDefinitionId);
            b.HasMany(d => d.Rates).WithOne(r => r.TaxDefinition).HasForeignKey(r => r.TaxDefinitionId);
        });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.Taxes.TaxRate>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Core.Taxes.WithholdingConcept>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PayrollTransaction>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PayrollConcept>(b => b.Ignore("RowVersion"));
        // City.People choca con las dos navegaciones Person→City (City y MailingCity); aquí no hace falta.
        modelBuilder.Entity<City>(b => { b.Ignore(c => c.People); b.Ignore(c => c.Beneficiaries); b.Ignore(c => c.References); b.Ignore("RowVersion"); });
        // Feature 005: lo que el cargador de insumos y el contabilizador leen. ChartOfAccount
        // sigue fuera del modelo (su grafo arrastra medio dominio): las navegaciones hacia el
        // se ignoran y las cuentas se referencian por Id.
        modelBuilder.Entity<Person>(b =>
        {
            b.Ignore(x => x.Beneficiaries); b.Ignore(x => x.References); b.Ignore(x => x.CommitteeMemberships); b.Ignore("RowVersion");
            // Feature 008: dos navegaciones a City; se fija la de residencia y se ignora la de correspondencia.
            b.HasOne(x => x.City).WithMany().HasForeignKey(x => x.CityId);
            b.Ignore(x => x.MailingCity);
        });
        modelBuilder.Entity<Branch>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<Bank>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<OperationKey>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<ParameterVersion>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<ApprovalPolicy>(b =>
        {
            b.Ignore("RowVersion");
            b.HasMany(p => p.Levels).WithOne(l => l.Policy).HasForeignKey(l => l.PolicyId);
        });
        modelBuilder.Entity<ApprovalPolicyLevel>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<ApprovalRequest>(b =>
        {
            b.Ignore("RowVersion");
            b.HasOne(r => r.Policy).WithMany().HasForeignKey(r => r.PolicyId);
            b.HasMany(r => r.Decisions).WithOne(d => d.Request).HasForeignKey(d => d.RequestId);
        });
        modelBuilder.Entity<ApprovalDecision>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<AlertType>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<Alert>(b =>
        {
            b.Ignore("RowVersion");
            b.HasOne(a => a.AlertType).WithMany().HasForeignKey(a => a.AlertTypeId);
        });
        modelBuilder.Entity<PermissionAmountLimit>(b =>
        {
            b.Ignore("RowVersion");
            b.HasOne(l => l.Role).WithMany().HasForeignKey(l => l.RoleId);
        });
        modelBuilder.Entity<IntegrationMessage>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IntegrationMessageDelivery>(b =>
        {
            b.Ignore("RowVersion");
            b.HasOne(d => d.Message).WithMany().HasForeignKey(d => d.MessageId);
        });
        // Feature 012, entrega I2 (T483): el lote y su intento, sin RowVersion como el resto.
        modelBuilder.Entity<IntegrationDeliveryAttempt>(b => { b.Ignore("RowVersion"); b.HasOne(a => a.Delivery).WithMany().HasForeignKey(a => a.DeliveryId); });
        modelBuilder.Entity<IntegrationBatch>(b => { b.Ignore("RowVersion"); b.Ignore(l => l.EstaCerrado); });
        modelBuilder.Entity<IntegrationBatchCounter>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<InventoryPostingRule>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<InventoryVoucherMapping>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<InventoryPosting>(b => b.Ignore("RowVersion"));
        // Feature 013, US7 (T0636): el lado contable de Cartera.
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.Lending.LendingPostingRule>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.Lending.LendingVoucherMapping>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.Transactions.LendingPosting>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Accounting.Lending.RegulatoryIndicator>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IntegrationMessageDependency>(b =>
        {
            b.Ignore("RowVersion");
            b.HasOne(d => d.Message).WithMany().HasForeignKey(d => d.MessageId);
            b.HasOne(d => d.DependsOnMessage).WithMany().HasForeignKey(d => d.DependsOnMessageId);
        });
        modelBuilder.Entity<Position>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<CostCenter>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<VoucherType>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<AccountingPeriod>(b => b.Ignore("RowVersion"));
        // Feature 009: las dos referencias de reversion son relaciones distintas (original -> reverso y
        // reverso -> original); sin esto la convencion las empareja como uno a uno y el modelo no valida.
        modelBuilder.Entity<AccountingDocument>(b =>
        {
            b.Ignore("RowVersion");
            b.HasOne(d => d.ReversesDocument).WithMany().HasForeignKey(d => d.ReversesDocumentId);
            b.HasOne(d => d.ReversedByDocument).WithMany().HasForeignKey(d => d.ReversedByDocumentId);
            b.HasMany(d => d.Lines).WithOne(l => l.Document).HasForeignKey(l => l.DocumentId);
        });
        modelBuilder.Entity<JournalEntry>(b => b.Ignore("RowVersion"));
        // Feature 009: el plan de cuentas entra al modelo (el contabilizador lo lee y fija FirstMovementAt).
        modelBuilder.Entity<AccountingSetup>(b => b.Ignore("RowVersion"));
        // Feature 009: entidades institucionales con su persona vinculada (parametrizaciones invalidas).
        modelBuilder.Entity<WorkRiskProvider>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PensionProvider>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<SeveranceProvider>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<FamilyCompensationFund>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<AccountCatalog>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<AccountCatalogEntry>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<FinancialStatementItem>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<ChartOfAccount>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<AccountTaxRate>(b => b.Ignore("RowVersion"));
        // Feature 009 E2: la empresa (encabezado de los informes) y el presupuesto.
        modelBuilder.Entity<Company>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<Budget>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<WithholdingCertificate>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<WithholdingCertificateLine>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<TaxForm>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<TaxFormLine>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<ExogenousFormat>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<ExogenousConcept>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<ExogenousConceptAccount>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<ExogenousRun>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<ExogenousRunLine>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<FixedAsset>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<FixedAssetInstallment>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<AssetRun>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<BudgetLine>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<CrossDocumentType>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<FiscalYear>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PayPeriod>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<SalaryChange>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PayrollPlan>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PayrollConceptDefinition>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PayrollConceptDefinitionAccount>(b =>
        {
            b.Ignore(a => a.CostCenter); b.Ignore(a => a.DebitAccount); b.Ignore(a => a.CreditAccount); b.Ignore("RowVersion");
        });
        modelBuilder.Entity<PayrollLegalParameter>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PayrollLegalParameterRange>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PayrollNovelty>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PayrollRecurringNovelty>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<EmployeeWithholdingRate>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<EmployeeTaxDeduction>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRun>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRunEmployee>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRunLine>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PayrollPayment>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<PayslipDelivery>(b => b.Ignore("RowVersion"));

        // Feature 010: corridas con Kind y las tablas de N1. BankAccountType es el alias en Domain de
        // PayrollBankAccountType (misma columna en la base); aqui tambien se ignora para no duplicarla.
        modelBuilder.Entity<Employee>(b => b.Ignore(e => e.BankAccountType));
        // Centro de costo del empleado: la FK explícita (la convención la ataría al código heredado de texto, CostCenterId).
        modelBuilder.Entity<Employee>(b => b.HasOne(e => e.CostCenter).WithMany().HasForeignKey(e => e.CostCenterRefId));
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRun>(b =>
        {
            b.Ignore(r => r.EsEspecial); b.Ignore(r => r.EsCoherente); b.Ignore(r => r.SourceTypeName);
        });
        modelBuilder.Entity<CompanyPolicy>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<Holiday>(b => { b.Ignore(h => h.EsSembrado); b.Ignore("RowVersion"); });
        modelBuilder.Entity<EmployeeBenefitOpeningBalance>(b => { b.Ignore(x => x.EsEditable); b.Ignore("RowVersion"); });
        modelBuilder.Entity<VacationMovement>(b =>
        {
            b.Ignore(x => x.EstaVivo); b.Ignore("RowVersion");
            // Como en VacationMovementConfiguration (US4): la corrida navega al movimiento que la originó y el
            // movimiento apunta a la corrida que lo liquidó SIN navegación. Por convención, con una FK candidata a
            // cada lado, EF emparejaba PayrollRun.VacationMovement con VacationMovement.PayrollRunId y al guardar
            // la corrida nueva dejaba VacationMovementId en nulo.
            b.HasOne<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRun>().WithMany().HasForeignKey(x => x.PayrollRunId);
        });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollRun>(b =>
            b.HasOne(r => r.VacationMovement).WithMany().HasForeignKey(r => r.VacationMovementId));
        modelBuilder.Entity<TerminationReason>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<EmploymentTermination>(b => { b.Ignore(x => x.EstaViva); b.Ignore("RowVersion"); });
        modelBuilder.Entity<SettlementDeduction>(b => { b.Ignore(x => x.FueAjustado); b.Ignore("RowVersion"); });
        // Feature 013 (T0155): descuentos de Cartera de la ordinaria, sin FK a Cartera.
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.Payroll.Transactions.PayrollLoanDeduction>(b =>
        {
            b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted);
            b.HasOne(x => x.PayrollRun).WithMany().HasForeignKey(x => x.PayrollRunId);
            b.HasOne(x => x.PayrollRunEmployee).WithMany().HasForeignKey(x => x.PayrollRunEmployeeId);
            b.HasOne(x => x.PayrollRunLine).WithMany().HasForeignKey(x => x.PayrollRunLineId);
        });
        modelBuilder.Entity<WithholdingRateCalculation>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<WithholdingRateCalculationMonth>(b => b.Ignore("RowVersion"));
        modelBuilder.Entity<SeveranceFundDeposit>(b => b.Ignore("RowVersion"));

        // Feature 012, I4 (T698): facturación electrónica. Como en ElectronicDocumentConfiguration: las dos
        // autorreferencias del documento son relaciones distintas (sin esto la convención las empareja como uno a
        // uno) y la versión vigente va sin navegación.
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.ElectronicEmissionSetting>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.DianNumberingResolution>(b =>
        {
            b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted);
            b.Ignore(x => x.TieneNumerosEmitidos); b.Ignore(x => x.Agotada); b.Ignore(x => x.Disponibles);
            b.HasMany(x => x.Channels).WithOne(c => c.Resolution).HasForeignKey(c => c.ResolutionId);
        });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.DianResolutionChannel>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.DianContingencyEvent>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); b.Ignore(x => x.EstaAbierto); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.ElectronicDocument>(b =>
        {
            b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); b.Ignore(x => x.EsFinal);
            b.HasOne(x => x.Resolution).WithMany().HasForeignKey(x => x.ResolutionId);
            b.HasOne(x => x.EmissionSetting).WithMany().HasForeignKey(x => x.EmissionSettingId);
            b.HasOne(x => x.ContingencyEvent).WithMany().HasForeignKey(x => x.ContingencyEventId);
            b.HasOne(x => x.CorrectsDocument).WithMany().HasForeignKey(x => x.CorrectsDocumentId);
            b.HasOne(x => x.WaitsForDocument).WithMany().HasForeignKey(x => x.WaitsForDocumentId);
            b.HasOne<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.Transactions.ElectronicDocumentVersion>().WithMany().HasForeignKey(x => x.CurrentVersionId);
            b.HasMany(x => x.Versions).WithOne(v => v.ElectronicDocument).HasForeignKey(v => v.ElectronicDocumentId);
            b.HasMany(x => x.Transmissions).WithOne(t => t.ElectronicDocument).HasForeignKey(t => t.ElectronicDocumentId);
        });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.Transactions.ElectronicDocumentVersion>(b => { b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<IngenIA365ERP.Domain.Entities.ElectronicInvoicing.Transactions.ElectronicDocumentTransmission>(b =>
        {
            b.Ignore("RowVersion"); b.HasQueryFilter(x => !x.IsDeleted);
            b.HasOne(x => x.Version).WithMany().HasForeignKey(x => x.VersionId);
        });
    }
}

public static class TestDbContextFactory
{
    public static TestApplicationDbContext Create(string? dbName = null)
    {
        var options = new DbContextOptionsBuilder<TestApplicationDbContext>()
            .UseInMemoryDatabase(dbName ?? Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var ctx = new TestApplicationDbContext(options);
        ctx.PasswordPolicies.Add(new PasswordPolicy
        {
            TenantId = null,
            MinLength = 8,
            ExpiryDays = 90,
            HistorySize = 5,
            LockoutThreshold = 5,
            LockoutMinutes = 15
        });
        ctx.SaveChanges();
        return ctx;
    }
}
