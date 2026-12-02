using FluentAssertions;
using IngenIA365ERP.Application.Inventory.Integration;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Entities.Inventory.Pos;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Inventory.Integration;

/// <summary>
/// 2026-12-02 (pedido del dueño): el detalle del punto de venta para «Movimiento de caja» lee sólo los pagos de las sesiones unidas a las sesiones de Recaudo
/// pedidas, con la regla del esperado (documento confirmado, pago vivo) y sin los medios de crédito.
/// </summary>
public class VentasDeLaCajaUnidaTests
{
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();
    private static readonly DateTime Hora = new(2026, 12, 2, 14, 0, 0, DateTimeKind.Utc);

    private CashSession Sesion(Guid? unida)
    {
        var s = new CashSession { CashRegisterId = 1, PointOfSaleId = 1, CashierUserId = 1, OpenedAt = Hora, LinkedSessionPublicId = unida };
        _db.CashSessions.Add(s);
        _db.SaveChanges();
        return s;
    }

    private void Venta(CashSession sesion, long numero, bool confirmada, params (PaymentMeansClass Clase, PaymentDirection Direccion, decimal Valor, bool Borrado)[] pagos)
    {
        var d = new InventoryDocument { Prefix = "FV-", Number = numero, CashSessionId = sesion.Id };
        if (confirmada) d.Confirmar(1, Hora.AddMinutes(numero));
        _db.InventoryDocuments.Add(d);
        _db.SaveChanges();
        short linea = 1;
        foreach (var p in pagos)
            _db.DocumentPayments.Add(new DocumentPayment
            {
                DocumentId = d.Id, LineNumber = linea++, PaymentMeansId = 1, MeansCode = p.Clase.ToString(), MeansName = p.Clase.ToString(), MeansClass = p.Clase,
                Direction = p.Direccion, Amount = p.Valor, CashSessionId = sesion.Id, DianPaymentMeansCode = "10", IsDeleted = p.Borrado,
            });
        _db.SaveChanges();
    }

    [Fact]
    public async Task Trae_los_pagos_de_la_sesion_unida_con_la_regla_del_esperado()
    {
        var recaudo = Guid.NewGuid();
        var unida = Sesion(recaudo);
        var otra = Sesion(null);
        Venta(unida, 10, true, (PaymentMeansClass.Cash, PaymentDirection.Received, 30_000m, false), (PaymentMeansClass.AssociateCredit, PaymentDirection.Received, 9_000m, false));
        Venta(unida, 11, true, (PaymentMeansClass.Cash, PaymentDirection.Refunded, 5_000m, false), (PaymentMeansClass.Cash, PaymentDirection.Received, 7_000m, true));
        Venta(unida, 12, false, (PaymentMeansClass.Cash, PaymentDirection.Received, 1_000m, false));
        Venta(otra, 13, true, (PaymentMeansClass.Cash, PaymentDirection.Received, 2_000m, false));

        var pagos = await new VentasDeLaCajaUnida(_db).PorSesionesDeRecaudoAsync([recaudo], default);

        pagos.Select(p => (p.DocumentNumber, p.Refund, p.Amount)).Should().BeEquivalentTo([("FV-10", false, 30_000m), ("FV-11", true, 5_000m)]);
        pagos.Should().OnlyContain(p => p.ReceiptsSessionPublicId == recaudo);
    }
}
