using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Lending.Integration;
using IngenIA365ERP.Domain.Entities.Lending.Integration;
using IngenIA365ERP.Domain.Entities.Lending.Origination;
using IngenIA365ERP.Domain.Entities.Lending.Projections;
using IngenIA365ERP.Domain.Entities.Lending.Configuration;
using IngenIA365ERP.Domain.Enums.Compliance;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Parameters;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Lending.Integration;

/// <summary>
/// Feature 013, US6, T0567 (FR-058, FR-059, FR-060, C31, C102; interfaces.md §5.1): <see cref="ConsultasDeCartera"/>, la implementación real de
/// <c>IConsultasDeCartera</c>: el estado del deudor (activo, en mora con sus días, bloqueado con el motivo en español y sin detalle de listas, sin
/// relación), si admite la venta por estado y <c>Cupo.MoraMaximaParaVender</c>, el cupo total y el disponible (cupo − saldos vivos − reservas − aprobadas
/// sin desembolsar, como deudor y codeudor), las líneas comerciales con sus periodicidades de Comercial, las listas y la autorización <b>sin escribir</b>,
/// la lectura auditada que da la evidencia, <c>NotEnabled</c> antes de activar, y el estado de validación por el recibo (la tabla de §5.1).
/// </summary>
public sealed class ConsultasDeCarteraTests : IAsyncLifetime
{
    private VentasACreditoDePrueba _v = null!;

    public async Task InitializeAsync() => _v = await VentasACreditoDePrueba.CrearAsync();

    public Task DisposeAsync()
    {
        _v.Dispose();
        return Task.CompletedTask;
    }

    private Task<EstadoCrediticioDto> ConsultarAsync(decimal monto = 300_000m, PaymentMeansClass clase = PaymentMeansClass.AssociateCredit,
        Domain.Entities.Core.Person? persona = null) =>
        _v.Consultas().EstadoCrediticioAsync(new ConsultaCrediticia((persona ?? _v.Ana).PublicId, clase, monto, VentasACreditoDePrueba.Hoy, "MOSTRADOR"), default);

    // ---------------------------------------------------------------------------------------------------------- estado --

    [Fact]
    public async Task Un_asociado_al_dia_esta_activo_admite_la_venta_y_ve_las_lineas_comerciales_con_sus_periodicidades()
    {
        var e = await ConsultarAsync();

        (e.Status, e.AllowsSale, e.LendingEnabled).Should().Be((EstadosCrediticios.Active, true, true));
        var linea = e.Lines.Should().ContainSingle().Subject;
        (linea.Code, linea.MaxTermMonths).Should().Be(("CONLIB", 60));
        linea.Periodicities.Should().Equal("MONTHLY");
    }

    [Fact]
    public async Task Un_cliente_no_ve_lineas_que_no_admiten_no_asociados()
    {
        var e = await ConsultarAsync(clase: PaymentMeansClass.CustomerCredit);

        e.Lines.Should().BeEmpty("la línea comercial de la prueba no admite no asociados");
    }

    [Fact]
    public async Task Sin_ser_asociado_ni_tener_cupo_no_tiene_relacion()
    {
        var e = await ConsultarAsync(persona: _v.O.Carla, clase: PaymentMeansClass.CustomerCredit);

        (e.Status, e.AllowsSale).Should().Be((EstadosCrediticios.NoRelationship, false));
    }

    [Fact]
    public async Task Bloqueado_por_un_bloqueo_vigente_con_el_motivo_en_espanol()
    {
        _v.Db.DebtorBlocks.Add(DebtorBlock.Nuevo(_v.Ana.Id, DebtorBlockReason.Garnishment, "manual:1", VentasACreditoDePrueba.Hoy.AddDays(-3), "Embargo judicial", null));
        _v.Db.SaveChanges();

        var e = await ConsultarAsync();

        (e.Status, e.AllowsSale).Should().Be((EstadosCrediticios.Blocked, false));
        e.BlockReason.Should().Be("Tiene un embargo registrado.");
    }

    [Fact]
    public async Task Una_coincidencia_en_listas_bloquea_sin_detalle_y_sin_escribir()
    {
        _v.Verificacion.CoincideAsync(_v.Ana.Id, Arg.Any<CancellationToken>()).Returns(true);

        var e = await ConsultarAsync();

        (e.Status, e.AllowsSale).Should().Be((EstadosCrediticios.Blocked, false));
        e.BlockReason.Should().Contain("oficial de cumplimiento").And.NotContain("OFAC");
        (await _v.Db.ScreeningResults.CountAsync()).Should().Be(0, "la consulta verifica listas sin escribir (C31)");
        (await _v.Db.DebtorBlocks.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Sin_autorizacion_de_tratamiento_para_credito_queda_bloqueado()
    {
        _v.O.QuitarAutorizacion(_v.Ana, DataAuthorizationPurpose.CreditProcessing);

        var e = await ConsultarAsync();

        (e.Status, e.AllowsSale).Should().Be((EstadosCrediticios.Blocked, false));
        e.BlockReason.Should().Contain("autorización");
    }

    [Fact]
    public async Task En_mora_dice_los_dias_y_admite_la_venta_segun_Cupo_MoraMaximaParaVender()
    {
        var credito = _v.O.Credito(_v.Ana, 1_000_000m, "CR-MORA");
        _v.Db.LoanDailyPositions.Add(new LoanDailyPosition
        {
            LoanId = credito.Id, PositionDate = VentasACreditoDePrueba.Hoy.AddDays(-1), Version = 1, RegisteredAt = _v.G.UtcNow, Status = LoanStatus.Active,
            BranchId = _v.O.Norte.Id, CreditLineId = 1, ModalityCode = "CONSUMO", Principal = 1_000_000m, DaysPastDue = 12, InputsSha256 = "x",
        });
        _v.Db.SaveChanges();

        var sinTolerancia = await ConsultarAsync();
        (sinTolerancia.Status, sinTolerancia.DaysPastDue, sinTolerancia.AllowsSale).Should().Be((EstadosCrediticios.InArrears, (int?)12, false),
            "con el defecto (0) en mora no se vende");

        await ParametroAsync(ParametrosDeCartera.CupoMoraMaximaParaVender, "15");
        (await ConsultarAsync()).AllowsSale.Should().BeTrue("12 días caben en los 15 que admite la cooperativa");
    }

    // ------------------------------------------------------------------------------------------------------------ cupo --

    [Fact]
    public async Task El_disponible_resta_saldos_vivos_reservas_y_lo_de_codeudor()
    {
        var rotativo = _v.Rotativo(_v.Ana, 5_000_000m);
        _v.O.Credito(_v.O.Beto, 700_000m, "CR-BETO", _v.Ana);
        _v.Db.LoanNumberReservations.Add(new LoanNumberReservation
        {
            Number = "CR-R1", PersonId = _v.Ana.Id, Amount = 300_000m, CreditLimitId = rotativo.Id, IdempotencyKey = "INV:r1", RequestSha256 = new string('a', 64),
            SalesDocumentPublicId = Guid.NewGuid(), PaymentPublicId = Guid.NewGuid(), Status = LoanNumberReservationStatus.Reserved, ReservedAt = _v.G.UtcNow,
            ReservedByUserId = _v.Cajera.Id, ExpiresOn = VentasACreditoDePrueba.Hoy.AddDays(3),
        });
        _v.Db.SaveChanges();

        var e = await ConsultarAsync();

        e.TotalQuota.Should().Be(5_000_000m);
        e.AvailableQuota.Should().Be(5_000_000m - 300_000m, "el rotativo cuenta las reservas vigentes; lo de codeudor pesa en el consolidado (FR-058)");
    }

    [Fact]
    public async Task El_cupo_rotativo_de_la_linea_de_la_venta_le_da_relacion_a_un_no_asociado()
    {
        // 2026-11-30 (COOFLOPAL): los cupos de ventas a crédito a clientes se cargaron ligados a la línea de la venta y la consulta sólo buscaba el
        // rotativo general: todo tercero salía «sin relación» y Comercial no le vendía a crédito.
        var linea = await _v.Db.CreditLines.AsNoTracking().SingleAsync(l => l.Code == "CONLIB");
        _v.Db.CreditLimits.Add(CreditLimit.NuevaVersion(_v.O.Carla.Id, CreditLimitKind.Revolving, linea.Id, 2_000_000m, CreditLimitOrigin.Assigned,
            new DateOnly(2026, 1, 1), 1, _v.G.UtcNow.AddDays(-30), "Cupo de la línea de la venta", null));
        _v.Db.SaveChanges();

        var conLinea = await ConsultarConLineaAsync(_v.O.Carla, "conlib");
        (conLinea.Status, conLinea.AllowsSale, conLinea.TotalQuota, conLinea.AvailableQuota)
            .Should().Be((EstadosCrediticios.Active, true, 2_000_000m, 2_000_000m), "la consulta mide el cupo con la línea de la venta, como la reserva");

        var sinLinea = await ConsultarConLineaAsync(_v.O.Carla, null);
        (sinLinea.Status, sinLinea.AllowsSale).Should().Be((EstadosCrediticios.NoRelationship, false),
            "sin línea en la consulta sólo aplican el rotativo general y el consolidado");
    }

    // ------------------------------------------------------------------------------------- cupo por defecto de clientes --
    // 2026-11-30 (pedido del dueño, COOFLOPAL): Cupo.ClientesConCupoPorDefecto y Cupo.MontoPorDefectoDeClientes.

    [Fact]
    public async Task Con_el_cupo_por_defecto_encendido_un_cliente_sin_cupo_compra_hasta_el_monto_menos_lo_que_debe()
    {
        await ParametroAsync(ParametrosDeCartera.CupoClientesConCupoPorDefecto, "true");
        await ParametroAsync(ParametrosDeCartera.CupoMontoPorDefectoDeClientes, "1000000");
        _v.O.Credito(_v.O.Carla, 300_000m, "CR-CARLA");

        var e = await ConsultarConLineaAsync(_v.O.Carla, "CONLIB");

        (e.Status, e.AllowsSale, e.TotalQuota, e.AvailableQuota).Should().Be((EstadosCrediticios.Active, true, 1_000_000m, 700_000m),
            "el cupo por defecto se mide como un consolidado: el monto menos lo que la persona ya debe");

        var cupo = await _v.O.Disponible().ParaVentaAsync(_v.O.Carla.Id, null, VentasACreditoDePrueba.Hoy, default);
        (cupo!.PorDefecto, cupo.Cupo.Id).Should().Be((true, 0), "no se guarda: la reserva y el nacimiento no lo enlazan (sólo toman un Id > 0)");
    }

    [Fact]
    public async Task El_cupo_por_defecto_no_rige_apagado()
    {
        await ParametroAsync(ParametrosDeCartera.CupoMontoPorDefectoDeClientes, "1000000");

        (await ConsultarConLineaAsync(_v.O.Carla, "CONLIB")).Status.Should().Be(EstadosCrediticios.NoRelationship, "de fábrica está apagado");
    }

    [Fact]
    public async Task El_cupo_por_defecto_no_rige_con_monto_cero()
    {
        await ParametroAsync(ParametrosDeCartera.CupoClientesConCupoPorDefecto, "true");

        (await ConsultarConLineaAsync(_v.O.Carla, "CONLIB")).Status.Should().Be(EstadosCrediticios.NoRelationship, "el monto de fábrica es 0");
    }

    [Fact]
    public async Task Un_cupo_otorgado_manda_sobre_el_de_defecto_y_el_asociado_no_lo_toma()
    {
        await ParametroAsync(ParametrosDeCartera.CupoClientesConCupoPorDefecto, "true");
        await ParametroAsync(ParametrosDeCartera.CupoMontoPorDefectoDeClientes, "1000000");
        _v.Rotativo(_v.O.Carla, 250_000m);

        (await ConsultarConLineaAsync(_v.O.Carla, "CONLIB")).TotalQuota.Should().Be(250_000m, "el cupo otorgado a la persona manda");
        (await ConsultarAsync()).AvailableQuota.Should().BeNull("Ana es asociada: el cupo por defecto es de los clientes y ella no lo necesita");
    }

    private Task<EstadoCrediticioDto> ConsultarConLineaAsync(Domain.Entities.Core.Person persona, string? linea) =>
        _v.Consultas().EstadoCrediticioAsync(new ConsultaCrediticia(persona.PublicId, PaymentMeansClass.CustomerCredit, 300_000m, VentasACreditoDePrueba.Hoy,
            "MOSTRADOR") { CreditLineCode = linea }, default);

    [Fact]
    public async Task El_consolidado_cuenta_lo_que_la_persona_debe_como_codeudora()
    {
        _v.Db.CreditLimits.Add(CreditLimit.NuevaVersion(_v.Ana.Id, CreditLimitKind.Consolidated, null, 5_000_000m, CreditLimitOrigin.Assigned,
            new DateOnly(2026, 1, 1), 1, _v.G.UtcNow.AddDays(-30), "Consolidado", null));
        _v.Db.SaveChanges();
        _v.O.Credito(_v.O.Beto, 700_000m, "CR-BETO", _v.Ana);

        var e = await ConsultarAsync();

        e.AvailableQuota.Should().Be(4_300_000m, "como deudor y como codeudor (FR-058)");
    }

    // --------------------------------------------------------------------------------------------------- evidencia --

    [Fact]
    public async Task Deja_la_lectura_auditada_y_su_EventId_es_la_evidencia()
    {
        var e = await ConsultarAsync();

        e.EvidenceId.Should().NotBeNullOrEmpty();
        var fila = await _v.Db.AuditOutbox.AsNoTracking().SingleAsync();
        fila.EventId.ToString().Should().Be(e.EvidenceId);
        (await _v.G.EventosAsync()).Should().Equal("Lending.CreditStatus.Queried");
    }

    [Fact]
    public async Task Antes_de_activar_responde_NotEnabled()
    {
        var setup = await _v.Db.LendingSetups.SingleAsync();
        setup.ActivationDate = null;
        await _v.Db.SaveChangesAsync();

        var e = await ConsultarAsync();

        (e.Status, e.LendingEnabled).Should().Be((EstadosCrediticios.NotEnabled, false));
    }

    // -------------------------------------------------------------------------------------------- estado de validación --

    [Fact]
    public async Task El_estado_de_validacion_sigue_la_tabla_del_recibo()
    {
        (await _v.Consultas().EstadoDeValidacionAsync(Guid.NewGuid(), default)).Status.Should().Be(EstadosDeValidacion.Pending, "sin recibo todavía");

        var casos = new (InboundMessageStatus Estado, DateTime? NoReprocesable, string Esperado)[]
        {
            (InboundMessageStatus.Processed, null, EstadosDeValidacion.Validated),
            (InboundMessageStatus.ConfirmedByException, null, EstadosDeValidacion.Validated),
            (InboundMessageStatus.ValidationFailed, null, EstadosDeValidacion.Failed),
            (InboundMessageStatus.NotIncorporated, null, EstadosDeValidacion.NotIncorporated),
            (InboundMessageStatus.Rejected, null, EstadosDeValidacion.Pending),
            (InboundMessageStatus.Rejected, _v.G.UtcNow, EstadosDeValidacion.NotIncorporated),
        };
        foreach (var (estado, noReprocesable, esperado) in casos)
        {
            var recibo = new LendingInboundMessage
            {
                MessagePublicId = Guid.NewGuid(), MessageType = "VentaACreditoRegistrada", MessageVersion = 2, OriginModule = "INV", OriginPublicId = Guid.NewGuid(),
                OriginEventKey = "Confirmation", ChainRootPublicId = Guid.NewGuid(), OperationDate = VentasACreditoDePrueba.Hoy, Status = estado,
                NotRetryableAt = noReprocesable, NotRetryableReason = noReprocesable is null ? null : "No se va a reprocesar",
                ExceptionReason = estado == InboundMessageStatus.ConfirmedByException ? "Cliente de confianza" : null,
                FirstReceivedAt = _v.G.UtcNow, LastProcessedAt = _v.G.UtcNow,
            };
            _v.Db.LendingInboundMessages.Add(recibo);
            await _v.Db.SaveChangesAsync();

            var r = await _v.Consultas().EstadoDeValidacionAsync(recibo.MessagePublicId, default);

            r.Status.Should().Be(esperado, $"{estado}{(noReprocesable is null ? string.Empty : " no reprocesable")}");
            if (estado == InboundMessageStatus.ConfirmedByException) r.Reason.Should().Contain("confirmada por excepción").And.Contain("Cliente de confianza");
            if (estado == InboundMessageStatus.Rejected && noReprocesable is null) r.Reason.Should().Contain("reproceso");
        }
    }

    private async Task ParametroAsync(string clave, string valor)
    {
        _v.Db.ParameterVersions.Add(new Domain.Entities.Parameters.ParameterVersion
        {
            Module = ParametrosDeCartera.Modulo, Key = clave, ScopeKind = Domain.Enums.Parameters.ParameterScopeKind.None, Value = valor,
            ValidFrom = new DateOnly(2026, 1, 1), Reason = "prueba", CreatedAt = _v.G.UtcNow.AddDays(-10),
        });
        await _v.Db.SaveChangesAsync();
        _v.Db.ChangeTracker.Clear();
    }
}
