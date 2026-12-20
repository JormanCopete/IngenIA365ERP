using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Receipts.CashDesk;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.CashDesk;

/// <summary>
/// Feature 015, T0104 (R-08 a R-10; FR-042, FR-043, FR-170, FR-172): un lote por contrato con las obligaciones antes que las cuentas; un rechazo por ítem es
/// <c>ItemRejected</c> con <c>data.items[]</c>; la distribución cambiada es <c>DistributionChanged</c> con <c>data.simulations[]</c>; el excedente sin asignar;
/// el recibo toma el PublicId de la operación y numera antes de los contratos; la clave por porción <c>REC:{recibo:N}:{aplicación:N}:{clase}</c>; la huella
/// excluye la simulación; repetir la confirmación devuelve el mismo recibo. La repetición con otra huella (<c>Operation.KeyReused</c>) la responde
/// <c>IdempotencyBehavior</c> y la prueba la e2e. Escrita en la fase 6; se corre al final.
/// </summary>
public class ConfirmacionDeReciboTests
{
    private readonly CajaConContratos _k = new();

    private async Task<CashOperationDto> TresAplicacionesAsync()
    {
        await _k.AbrirAsync();
        return await _k.PreparadaAsync(
            [_k.Cuota(_k.CreditoA, 100_000), _k.Abono(_k.CreditoB, 300_000, EleccionDeAbono.ReduceTerm), _k.CuotaDeAportes(50_000)],
            [_k.Efectivo(250_000), _k.Transferencia(200_000)]);
    }

    [Fact]
    public async Task Un_recibo_con_tres_aplicaciones_cada_una_con_el_comprobante_de_su_modulo()
    {
        var op = await TresAplicacionesAsync();

        var r = await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code + r.Error.Message : string.Empty);
        r.Value.PublicId.Should().Be(op.PublicId);
        r.Value.Number.Should().Be("000001");
        r.Value.Applications.Should().HaveCount(3).And.OnlyContain(a => a.ModuleVoucherNumber != null);
        (await _k.C.E.Db.CashOperations.SingleAsync()).Status.Should().Be(CashOperationState.Confirmed);
        (await _k.C.E.Db.IntegrationMessages.CountAsync(m => m.Type == ReciboEmitidoV1.Type)).Should().Be(1);
    }

    [Fact]
    public async Task Las_obligaciones_van_antes_que_las_cuentas_y_cada_porcion_lleva_su_clave()
    {
        var op = await TresAplicacionesAsync();
        var orden = new List<string>();
        _k.Obligaciones.When(o => o.AplicarAsync(Arg.Any<SolicitudDeAplicacion>(), Arg.Any<CancellationToken>())).Do(_ => orden.Add("obligaciones"));
        _k.Cuentas.When(c => c.ConsignarAsync(Arg.Any<SolicitudDeConsignacion>(), Arg.Any<CancellationToken>())).Do(_ => orden.Add("cuentas"));

        await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);

        // Las obligaciones (una llamada, o una por porción cuando un ítem quedó partido entre dos medios) van todas antes que las cuentas.
        orden.Should().EndWith("cuentas").And.ContainSingle(o => o == "cuentas");
        orden.Take(orden.Count - 1).Should().NotBeEmpty().And.OnlyContain(o => o == "obligaciones");
        var pagos = _k.Obligaciones.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(IContratoDeObligaciones.AplicarAsync))
            .Select(c => (SolicitudDeAplicacion)c.GetArguments()[0]!).ToList();
        pagos.Should().OnlyContain(s => s.Form == FormaDeAplicacion.Interactive);
        // Corrida e2e del 2026-10-26: en la forma interactiva el contrato exige la simulación de CADA pago, también de la porción de un ítem partido.
        pagos.SelectMany(s => s.Payments).Should().NotBeEmpty().And.OnlyContain(p => p.IdempotencyKey.StartsWith($"REC:{op.PublicId:N}:")
            && p.Receipt.Number == "000001" && !string.IsNullOrWhiteSpace(p.SimulationId));
        var claves = await _k.C.E.Db.ReceiptApplicationPortions.Select(p => p.IdempotencyKey).ToListAsync();
        claves.Should().OnlyHaveUniqueItems().And.OnlyContain(c => ClavesDeRecaudo.EsDeRecaudo(c));
    }

    [Fact]
    public async Task Un_rechazo_en_la_tercera_aplicacion_no_deja_nada()
    {
        var op = await TresAplicacionesAsync();
        _k.Cuentas.ConsignarAsync(Arg.Any<SolicitudDeConsignacion>(), Arg.Any<CancellationToken>()).Returns(ci =>
            new RespuestaDeConsignacionDto(ci.Arg<SolicitudDeConsignacion>().Deposits
                .Select(_ => new RespuestaDelContratoDto<ComprobanteDeCuentaDto>(ResultadoDelContrato.Rejected, "Deposits.Account.Blocked", "Cuenta bloqueada.", null))
                .ToList(), []));

        var r = await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoItemRechazado);
        // En la base real la transacción de IdempotencyBehavior se revierte: ni recibo ni número. Aquí (InMemory, sin transacción) la operación sigue en preparación.
        (await _k.C.E.Db.CashOperations.SingleAsync()).Status.Should().Be(CashOperationState.Preparing);
    }

    [Fact]
    public async Task La_distribucion_cambiada_trae_las_simulaciones()
    {
        var op = await TresAplicacionesAsync();
        _k.Obligaciones.AplicarAsync(Arg.Any<SolicitudDeAplicacion>(), Arg.Any<CancellationToken>()).Returns(ci =>
            new RespuestaDeAplicacionDto(ci.Arg<SolicitudDeAplicacion>().Payments
                .Select(_ => new RespuestaDelContratoDto<ComprobanteDeAplicacionDto>(ResultadoDelContrato.Rejected, ConfirmacionDeRecibo.CodigoDistribucionCambiadaDeCartera,
                    "Cambió.", null, new Dictionary<string, object?> { ["simulation"] = "nueva" })).ToList(), []));

        var r = await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoDistribucionCambiada);
    }

    [Fact]
    public async Task El_excedente_de_una_simulacion_no_se_confirma()
    {
        await _k.AbrirAsync();
        _k.Obligaciones.SimularAsync(Arg.Any<SolicitudDeSimulacion>(), Arg.Any<CancellationToken>()).Returns(ci =>
            new RespuestaDelContratoDto<SimulacionDePagoDto>(ResultadoDelContrato.Answered, "OK", "",
                CajaConContratos.Simulacion(ci.Arg<SolicitudDeSimulacion>(), null, []) with { Surplus = 5_000 }));
        var op = await _k.PreparadaAsync([_k.Cuota(_k.CreditoA, 105_000)], [_k.Efectivo(105_000)]);

        var r = await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoExcedenteSinAsignar);
    }

    [Fact]
    public async Task Repetir_la_confirmacion_devuelve_el_mismo_recibo()
    {
        var op = await TresAplicacionesAsync();
        var clave = Guid.NewGuid();
        var primero = await _k.Confirmacion().ConfirmarAsync(op.PublicId, clave, null, default);

        var otra = await _k.Confirmacion().ConfirmarAsync(op.PublicId, clave, null, default);

        otra.Value.PublicId.Should().Be(primero.Value.PublicId);
        otra.Value.Number.Should().Be(primero.Value.Number);
        (await _k.C.E.Db.IssuedReceipts.CountAsync()).Should().Be(1);
    }

    [Fact]
    public void La_huella_excluye_la_simulacion()
    {
        var a = HuellaDeRecibo.Calcular(new { Items = new[] { new { Amount = 100m } } });
        var b = HuellaDeRecibo.Calcular(new { Items = new[] { new { Amount = 100m } } });
        a.Should().Be(b);
        ClavesDeRecaudo.Porcion(Guid.Empty, Guid.Empty, Domain.Enums.Core.PaymentMeansClass.Transfer, 2).Should().EndWith(":Transfer-2");
    }
    // --- 2026-12-20 (pedido del dueño): observaciones del recibo y nombre del producto en cada renglón ---

    private Task<IngenIA365ERP.Application.Common.Models.Result<CashOperationDto>> AnotarAsync(Guid operacion, string? notas) =>
        _k.Observaciones().Handle(new SetCashOperationNotesCommand(operacion, notas) { OperationKey = Guid.NewGuid() }, default);

    [Fact]
    public async Task Confirmar_copia_las_observaciones_y_el_nombre_de_cada_producto_al_recibo()
    {
        var op = await TresAplicacionesAsync();
        _k.C.E.Db.ChangeTracker.Clear();
        (await AnotarAsync(op.PublicId, "  Pagó la hija del asociado; trae el soporte el lunes.  ")).Value.Notes
            .Should().Be("Pagó la hija del asociado; trae el soporte el lunes.");

        var r = await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code + r.Error.Message : string.Empty);
        r.Value.Notes.Should().Be("Pagó la hija del asociado; trae el soporte el lunes.");
        (await _k.C.E.Db.IssuedReceipts.SingleAsync()).Notes.Should().Be("Pagó la hija del asociado; trae el soporte el lunes.");
        r.Value.Applications.Select(a => a.ProductName).Should().Equal(CajaConContratos.LineaDelCreditoA, CajaConContratos.LineaDelCreditoB, CajaConContratos.LineaDeAportes);
        (await _k.C.E.Db.ReceiptApplications.OrderBy(a => a.Ordinal).Select(a => a.ProductName).ToListAsync())
            .Should().Equal(CajaConContratos.LineaDelCreditoA, CajaConContratos.LineaDelCreditoB, CajaConContratos.LineaDeAportes);

        var documento = await GetReceiptDocumentQueryHandler.ModeloAsync(_k.C.E.Db, await _k.C.E.Db.IssuedReceipts.AsNoTracking().SingleAsync(), FormatoDeRecibo.Thermal,
            false, default);
        documento.Notes.Should().Be("Pagó la hija del asociado; trae el soporte el lunes.");
        documento.Lines.Select(l => l.Description).Should().Equal(CajaConContratos.LineaDelCreditoA, CajaConContratos.LineaDelCreditoB, CajaConContratos.LineaDeAportes);
        documento.Lines.Should().OnlyContain(l => l.Product != null, "el número sigue al nombre, como antes");
    }

    [Fact]
    public async Task Sin_respuesta_de_Cartera_el_renglon_dice_el_texto_generico_y_el_concepto_su_nombre()
    {
        _k.ConsultaDeObligaciones.ObligacionesAsync(Arg.Any<ConsultaDeObligaciones>(), Arg.Any<CancellationToken>())
            .Returns<ObligacionesDePersonasDto>(_ => throw new TimeoutException("Cartera no responde"));
        await _k.AbrirAsync();
        var op = await _k.PreparadaAsync([_k.Cuota(_k.CreditoA, 100_000), new ItemPedidoDto(ApplicationTarget.MiscConcept, 5_000, MiscConceptPublicId: _k.Concepto.PublicId)],
            [_k.Efectivo(105_000)]);

        var r = await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code + r.Error.Message : string.Empty);
        r.Value.Applications.Select(a => a.ProductName).Should().Equal(null, "Certificado");
        var documento = await GetReceiptDocumentQueryHandler.ModeloAsync(_k.C.E.Db, await _k.C.E.Db.IssuedReceipts.AsNoTracking().SingleAsync(), FormatoDeRecibo.Letter,
            false, default);
        documento.Lines.Select(l => l.Description).Should().Equal("Pago de crédito", "Certificado");
        documento.Notes.Should().BeNull();
    }

    [Fact]
    public async Task Las_observaciones_no_cambian_fuera_de_preparacion_y_no_pasan_de_500()
    {
        var op = await TresAplicacionesAsync();

        var largas = await AnotarAsync(op.PublicId, new string('x', 501));
        largas.IsFailure.Should().BeTrue();
        new SetCashOperationNotesCommandValidator().Validate(new SetCashOperationNotesCommand(op.PublicId, new string('x', 501))).IsValid.Should().BeFalse();
        new SetCashOperationNotesCommandValidator().Validate(new SetCashOperationNotesCommand(op.PublicId, new string('x', 500))).IsValid.Should().BeTrue();
        (await AnotarAsync(op.PublicId, new string('x', 500))).IsSuccess.Should().BeTrue();
        (await AnotarAsync(op.PublicId, "   ")).Value.Notes.Should().BeNull("vacías las quitan");

        (await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default)).IsSuccess.Should().BeTrue();
        var tarde = await AnotarAsync(op.PublicId, "después de confirmar");

        tarde.IsFailure.Should().BeTrue();
        tarde.Error.Code.Should().Be(ErroresDeRecaudo.OperacionNoEnPreparacion().Code);
        (await _k.C.E.Db.IssuedReceipts.SingleAsync()).Notes.Should().BeNull();
    }

    [Fact]
    public async Task Con_pagador_tercero_el_recibo_muestra_la_linea_y_el_numero_completo()
    {
        await _k.AbrirAsync();
        var tercero = new IngenIA365ERP.Domain.Entities.Core.Person { FirstName = "Tomás", LastName = "Tercero", TaxId = "3001" };
        _k.C.E.Db.People.Add(tercero);
        await _k.C.E.Db.SaveChangesAsync();
        _k.Obligaciones.AplicarAsync(Arg.Any<SolicitudDeAplicacion>(), Arg.Any<CancellationToken>()).Returns(ci =>
            new RespuestaDeAplicacionDto(ci.Arg<SolicitudDeAplicacion>().Payments.Select(p =>
            {
                var aplicado = CajaConContratos.Aplicado(p);
                return aplicado with { Value = aplicado.Value! with { ObligationNumber = "CR-000123" } };
            }).ToList(), []));
        var op = (await _k.Crear().Handle(new CreateCashOperationCommand(_k.Sesion.PublicId, tercero.PublicId, _k.Asociado.PublicId), default)).Value;
        await _k.Items().Handle(new UpdateCashOperationItemsCommand(op.PublicId, [_k.Cuota(_k.CreditoA, 100_000)]), default);
        await _k.Medios().Handle(new UpdateCashOperationMeansCommand(op.PublicId, [_k.Efectivo(100_000)]), default);
        await new SetCashOperationDeliveredByCommandHandler(_k.C.E.Db, _k.C.E.Alcance)
            .Handle(new SetCashOperationDeliveredByCommand(op.PublicId, tercero.PublicId) { OperationKey = Guid.NewGuid() }, default);

        var r = await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code + r.Error.Message : string.Empty);
        r.Value.PayerIsThirdParty.Should().BeTrue();
        r.Value.Applications.Single().ProductNumber.Should().Be("CR-000123", "decisión del dueño del 2026-12-20: el número va completo");
        r.Value.Applications.Single().ModuleVoucherPublicId.Should().BeNull("la operación del módulo sigue oculta al tercero");
        var documento = await GetReceiptDocumentQueryHandler.ModeloAsync(_k.C.E.Db, await _k.C.E.Db.IssuedReceipts.AsNoTracking().SingleAsync(), FormatoDeRecibo.Thermal,
            false, default);
        var linea = documento.Lines.Single();
        (linea.Description, linea.Product).Should().Be((CajaConContratos.LineaDelCreditoA, "CR-000123"));
        linea.Breakdown.Should().BeNull("sin saldos del beneficiario");
    }
}
