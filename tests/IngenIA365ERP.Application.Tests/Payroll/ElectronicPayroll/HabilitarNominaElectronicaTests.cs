using FluentAssertions;
using IngenIA365ERP.Application.Attachments.Common;
using IngenIA365ERP.Application.Common.Interfaces.Storage;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Payroll.ElectronicPayroll;
using IngenIA365ERP.Domain.Enums.Dian;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Payroll.ElectronicPayroll;

/// <summary>Feature 010, US6: la habilitación nace apagada, no se enciende incompleta y nunca pide secretos. Y lo que se revisa y se baja.</summary>
public class HabilitarNominaElectronicaTests
{
    private readonly NominaElectronicaDePrueba _p = new();
    private readonly IElectronicPayrollGateway _servicio = Substitute.For<IElectronicPayrollGateway>();

    private static readonly UpdateElectronicPayrollSettingsCommand Completa = new(DianEnvironment.Testing, Guid.Parse("11111111-2222-3333-4444-555555555555"), "QA", "NOM", "NAJ", "3");

    public HabilitarNominaElectronicaTests()
    {
        _servicio.Endpoints(DianEnvironment.Testing).Returns(["QA"]);
        _servicio.Endpoints(DianEnvironment.Production).Returns([]);
    }

    private Task<Result<ElectronicPayrollSettingsDto>> GuardarAsync(UpdateElectronicPayrollSettingsCommand c) =>
        new UpdateElectronicPayrollSettingsCommandHandler(_p.D.Db, _servicio, _p.D.Clock, _p.D.User, _p.D.AuditEmitter).Handle(c, CancellationToken.None);

    private Task<Result<ElectronicPayrollSettingsDto>> EncenderAsync(bool encendida) =>
        new SetElectronicPayrollEnabledCommandHandler(_p.D.Db, _servicio, _p.D.Clock, _p.D.User, _p.D.AuditEmitter).Handle(new SetElectronicPayrollEnabledCommand(encendida), CancellationToken.None);

    [Fact]
    public async Task Nace_apagada_y_en_pruebas_y_sin_completar_no_enciende()
    {
        var r = (await new GetElectronicPayrollSettingsQueryHandler(_p.D.Db, _servicio).Handle(new GetElectronicPayrollSettingsQuery(), default)).Value;
        r.Should().BeEquivalentTo(new { IsEnabled = false, Environment = DianEnvironment.Testing });
        r.Missing.Should().HaveCount(4);

        (await EncenderAsync(true)).Error.Code.Should().Be("Payroll.ElectronicPayroll.SettingsIncomplete");
        _p.D.Db.ElectronicPayrollSettings.Should().BeEmpty();
    }

    [Fact]
    public async Task Guardar_no_enciende_y_encender_deja_quien_y_cuando()
    {
        (await GuardarAsync(Completa)).Value.IsEnabled.Should().BeFalse();

        var r = (await EncenderAsync(true)).Value;
        r.IsEnabled.Should().BeTrue();
        r.EnabledAt.Should().NotBeNull();
        (await EncenderAsync(false)).Value.Should().BeEquivalentTo(new { IsEnabled = false, EnabledBy = (string?)null });
        _p.D.Db.ElectronicPayrollSettings.Should().ContainSingle();
    }

    [Fact]
    public async Task El_lugar_de_trabajo_de_la_habilitacion_sirve_a_quien_no_lo_tiene_en_la_ficha()
    {
        _p.Ana.WorkMunicipalityDaneCode = null;
        _p.Pagar(_p.Diciembre, _p.Ana, new DateTime(2026, 12, 30, 15, 0, 0));
        (await _p.FilaDelMesAsync(_p.Ana)).State.Should().Be(ElectronicPayrollRowState.Blocked);

        await GuardarAsync(Completa with { WorkplaceMunicipalityCode = "76001" });

        (await _p.FilaDelMesAsync(_p.Ana)).State.Should().Be(ElectronicPayrollRowState.Pending);
    }

    [Fact]
    public async Task Encendida_no_queda_incompleta_ni_con_un_servicio_que_no_existe()
    {
        await GuardarAsync(Completa);
        await EncenderAsync(true);

        (await GuardarAsync(Completa with { PayrollPrefix = null })).Error.Code.Should().Be("Payroll.ElectronicPayroll.SettingsIncomplete");
        (await GuardarAsync(Completa with { Environment = DianEnvironment.Production })).Error.Code.Should().Be("Payroll.ElectronicPayroll.EndpointUnknown");
    }

    [Theory]
    [InlineData("NOM", "nom", "3", false)]
    [InlineData("NOMIN", "NAJ", "3", false)]
    [InlineData("N-1", "NAJ", "3", false)]
    [InlineData("NOM", "NAJ", "1", false)]
    [InlineData("NOM", "NAJ", "2", true)]
    [InlineData(null, null, null, true)]
    public void Valida_prefijos_distintos_y_el_tipo_de_incapacidad(string? nomina, string? ajuste, string? incapacidad, bool vale) =>
        new UpdateElectronicPayrollSettingsCommandValidator()
            .Validate(Completa with { PayrollPrefix = nomina, AdjustmentPrefix = ajuste, WorkDisabilityTypeCode = incapacidad }).IsValid.Should().Be(vale);

    [Fact]
    public async Task Probar_la_conexion_usa_lo_guardado()
    {
        var consulta = new CheckElectronicPayrollServiceQueryHandler(_p.D.Db, _servicio);
        (await consulta.Handle(new CheckElectronicPayrollServiceQuery(), default)).Error.Code.Should().Be("Payroll.ElectronicPayroll.SettingsIncomplete");

        await GuardarAsync(Completa);
        _servicio.CheckAsync(new PayrollGatewayTarget(DianEnvironment.Testing, "QA", Completa.ConectaTenantId!.Value), Arg.Any<CancellationToken>()).Returns(new PayrollGatewayCheck(true, "Lista", []));
        (await consulta.Handle(new CheckElectronicPayrollServiceQuery(), default)).Value.Ok.Should().BeTrue();
    }

    [Fact]
    public async Task Los_renglones_del_detalle_suman_los_totales_del_documento()
    {
        _p.Pagar(_p.Diciembre, _p.Ana, new DateTime(2026, 12, 30, 15, 0, 0));
        await _p.GenerarAsync();
        var d = _p.Documento(_p.Ana);

        var r = (await new GetElectronicPayrollDocumentQueryHandler(_p.D.Db).Handle(new GetElectronicPayrollDocumentQuery(d.PublicId), default)).Value;

        r.Lines.Where(l => l.Earning).Sum(l => l.Amount).Should().Be(d.TotalAccrued);
        r.Lines.Where(l => !l.Earning).Sum(l => l.Amount).Should().Be(d.TotalDeductions);
    }

    [Fact]
    public async Task Un_archivo_que_no_ha_llegado_lo_dice()
    {
        _p.Pagar(_p.Diciembre, _p.Ana, new DateTime(2026, 12, 30, 15, 0, 0));
        await _p.GenerarAsync();
        var enlace = new ElectronicPayrollFileLinkCommandHandler(_p.D.Db, Substitute.For<IBlobStore>(), _p.D.Clock, Options.Create(new LimitesDeAdjuntos()));

        (await enlace.Handle(new ElectronicPayrollFileLinkCommand(_p.Documento(_p.Ana).PublicId, PayrollServiceFile.Pdf), default)).Error.Code.Should().Be("Payroll.ElectronicPayroll.FileNotReady");
        (await enlace.Handle(new ElectronicPayrollFileLinkCommand(Guid.NewGuid(), PayrollServiceFile.Pdf), default)).Error.Code.Should().Be("Payroll.ElectronicPayroll.Document.NotFound");
    }
}
