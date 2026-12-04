using FluentAssertions;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Treasury.Common;
using IngenIA365ERP.Persistence.Providers;
using IngenIA365ERP.Persistence.Treasury;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Treasury.Common;

/// <summary>
/// Feature 015, T0017 (R-12; data-model §0.5): el SQL de <see cref="SqlDelCerrojoDeTesoreria"/> —la configuración compartida, los cinco niveles por
/// <c>Id</c> en una sentencia, compartido o exclusivo— y el orden de sus niveles en <see cref="OrdenDeCerrojos"/>.
/// </summary>
public class CerrojoDeTesoreriaTests
{
    [Fact]
    public void La_configuracion_de_Tesoreria_se_toma_compartida()
    {
        SqlDelCerrojoDeTesoreria.Setup(DatabaseProvider.PostgreSql, exclusivo: false).Sql
            .Should().Be("SELECT \"Id\" FROM \"dbo\".\"TES_Setup\" ORDER BY \"Id\" FOR SHARE;");
        SqlDelCerrojoDeTesoreria.Setup(DatabaseProvider.SqlServer, exclusivo: false).Sql
            .Should().Be("SELECT [Id] FROM [dbo].[TES_Setup] WITH (ROWLOCK, HOLDLOCK) ORDER BY [Id];");
    }

    [Fact]
    public void Cada_nivel_bloquea_su_tabla_por_Id()
    {
        SqlDelCerrojoDeTesoreria.Filas(DatabaseProvider.PostgreSql, NivelDeTesoreria.Ordenes, [4, 1], exclusivo: true)!.Sql
            .Should().Be("SELECT \"Id\" FROM \"dbo\".\"TES_PaymentOrders\" WHERE \"Id\" IN (1, 4) ORDER BY \"Id\" FOR UPDATE;");
        SqlDelCerrojoDeTesoreria.Filas(DatabaseProvider.SqlServer, NivelDeTesoreria.CuentaDeOrigen, [2], exclusivo: false)!.Sql
            .Should().Be("SELECT [Id] FROM [dbo].[TES_BankAccounts] WITH (ROWLOCK, HOLDLOCK) WHERE [Id] IN (2) ORDER BY [Id];");
        var configuracion = () => SqlDelCerrojoDeTesoreria.Filas(DatabaseProvider.SqlServer, NivelDeTesoreria.Configuracion, [1], true);
        configuracion.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Los_niveles_de_Tesoreria_van_en_su_orden()
    {
        var orden = new OrdenDeCerrojos();
        orden.Tomar(OrdenDeCerrojos.DeTesoreria(NivelDeTesoreria.Configuracion), "TES_Setup");
        orden.Tomar(OrdenDeCerrojos.DeTesoreria(NivelDeTesoreria.CuentaDeOrigen), "TES_BankAccounts");
        orden.Tomar(OrdenDeCerrojos.DeTesoreria(NivelDeTesoreria.Lote), "TES_PaymentBatches");
        var cuentaDespues = () => orden.Tomar(OrdenDeCerrojos.DeTesoreria(NivelDeTesoreria.CuentaDeOrigen), "TES_BankAccounts");
        cuentaDespues.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void La_configuracion_tomada_es_reentrante_aun_tras_la_numeracion()
    {
        // Feature 021 (fase 18): el reverso del canal por Tesorería toma la configuración antes de numerar la anulación; la orden de pago la
        // vuelve a pedir después y la encuentra tomada. Pedirla exclusiva cuando se tomó compartida no es re-entrante.
        var orden = new OrdenDeCerrojos();
        orden.YaTieneLaFilaUnica("TES_Setup", exclusivo: false).Should().BeFalse();
        orden.Tomar(OrdenDeCerrojos.DeTesoreria(NivelDeTesoreria.Configuracion), "TES_Setup");
        orden.AnotarFilaUnica("TES_Setup", exclusivo: false);
        orden.Tomar(OrdenDeCerrojos.Numeracion, "ADM_Sequences");

        orden.YaTieneLaFilaUnica("TES_Setup", exclusivo: false).Should().BeTrue();
        orden.YaTieneLaFilaUnica("TES_Setup", exclusivo: true).Should().BeFalse();
    }

    [Fact]
    public void El_egreso_directo_toma_lo_que_existe_al_principio_y_lo_demas_es_reentrante()
    {
        // Feature 034 (2026-12-04, producción): el egreso directo corre comandos enteros en una sola transacción. Antes, la orden numeraba y después el
        // lote pedía TES_BankAccounts: «pidió TES_BankAccounts después de la numeración» y no se registraba nada. Ahora toma la configuración y la cuenta
        // al principio, anota como suyas la orden y el lote que crea, y lo que los comandos siguientes vuelven a pedir no espera a nadie.
        var orden = new OrdenDeCerrojos();
        orden.Tomar(OrdenDeCerrojos.DeTesoreria(NivelDeTesoreria.Configuracion), "TES_Setup");
        orden.AnotarFilaUnica("TES_Setup", exclusivo: false);
        orden.Tomar(OrdenDeCerrojos.DeTesoreria(NivelDeTesoreria.CuentaDeOrigen), "TES_BankAccounts");
        orden.AnotarFilas("TES_BankAccounts", [7], exclusivo: true);

        // La orden: numera y queda anotada como propia.
        orden.Tomar(OrdenDeCerrojos.Numeracion, "COR_Sequences");
        orden.AnotarFilas("TES_PaymentOrders", [41], exclusivo: true);

        // El lote: la cuenta compartida y la orden ya los tiene la transacción.
        orden.YaTieneLaFilaUnica("TES_Setup", exclusivo: false).Should().BeTrue();
        orden.YaTieneLasFilas("TES_BankAccounts", [7], exclusivo: false).Should().BeTrue();
        orden.YaTieneLasFilas("TES_PaymentOrders", [41], exclusivo: true).Should().BeTrue();
        orden.Tomar(OrdenDeCerrojos.Numeracion, "COR_Sequences");
        orden.AnotarFilas("TES_PaymentBatches", [9], exclusivo: true);

        // Enviar, aprobar y marcar enviado: la cuenta en exclusivo, el lote y la orden.
        orden.YaTieneLasFilas("TES_BankAccounts", [7], exclusivo: true).Should().BeTrue();
        orden.YaTieneLasFilas("TES_PaymentBatches", [9], exclusivo: true).Should().BeTrue();

        // Lo que la transacción no tiene sigue sujeto al orden: otra cuenta después de numerar lanza.
        orden.YaTieneLasFilas("TES_BankAccounts", [7, 8], exclusivo: true).Should().BeFalse();
        var otraCuenta = () => orden.Tomar(OrdenDeCerrojos.DeTesoreria(NivelDeTesoreria.CuentaDeOrigen), "TES_BankAccounts");
        otraCuenta.Should().Throw<InvalidOperationException>().WithMessage("*después de la numeración*");
    }

    [Fact]
    public void Una_fila_tomada_compartida_no_es_reentrante_en_exclusivo_y_otra_transaccion_empieza_de_cero()
    {
        var orden = new OrdenDeCerrojos();
        orden.EnLaTransaccion(Guid.NewGuid());
        orden.AnotarFilas("TES_BankAccounts", [7], exclusivo: false);
        orden.YaTieneLasFilas("TES_BankAccounts", [7], exclusivo: false).Should().BeTrue();
        orden.YaTieneLasFilas("TES_BankAccounts", [7], exclusivo: true).Should().BeFalse();
        orden.YaTieneLasFilas("TES_BankAccounts", [], exclusivo: false).Should().BeFalse();

        orden.EnLaTransaccion(Guid.NewGuid());
        orden.YaTieneLasFilas("TES_BankAccounts", [7], exclusivo: false).Should().BeFalse();
    }
}
