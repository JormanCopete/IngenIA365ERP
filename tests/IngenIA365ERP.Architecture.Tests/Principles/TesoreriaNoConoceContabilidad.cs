using ArchUnitNET.Loader;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 015, T0001 (R-22, R-37; FR-004; contracts/interfaces.md §3; contracts/contabilidad.md §1): la Tesorería nueva nunca conoce una
/// cuenta ni escribe asientos. El vínculo de la cuenta bancaria propia con su auxiliar vive en Contabilidad (<c>ACC_OwnBankAccountLinks</c>)
/// y Tesorería lo pide por <c>IContabilidadParaTesoreria</c>; lo que cruza, cruza por hechos <c>TES → Accounting</c>. Molde:
/// <see cref="CarteraNoConoceContabilidad"/>; las comprobaciones son las de <see cref="ReglaContable"/>.
///
/// <para>
/// Árbol que recorre: <see cref="RecaudoYTesoreria.NamespacesDeTesoreria"/> y <see cref="RecaudoYTesoreria.CarpetasDeTesoreria"/>, enteros:
/// lo heredado (la raíz de <c>Domain/Entities/Treasury</c> y <c>Application/Treasury/{Checks, Invoices, TreasuryConcepts}</c>, R-04) se retiró en
/// la fase 46. Las listas nacen vacías en el Setup: <see cref="Puertos"/> la llena la fase 2 (T0041) con el puerto y
/// sus ocho métodos, y <see cref="ConsumidoresContables"/> la fase 16 (US8) con <c>Application.Accounting.Treasury</c>.
/// </para>
/// </summary>
[Xunit.Collection(Arquitecturas.Coleccion)]
public class TesoreriaNoConoceContabilidad
{
    // Fase 7 (T0145): el emisor de hechos del propio módulo (Application.Treasury.Accounting) no es Contabilidad: es el lado del módulo que arma los hechos.
    private const string Prohibido = @"^IngenIA365ERP\.(?!Application\.Common\.Integration\.Accounting(\.|$))(?!Application\.Treasury\.Accounting(\.|$))([\w.]+\.)?Accounting(\..+)?$";

    /// <summary>Los puertos contables de Tesorería y exactamente sus métodos.</summary>
    private static readonly (string Tipo, string[] Metodos)[] Puertos =
    [
        // Fase 2 (T0041; interfaces.md §3).
        ("IngenIA365ERP.Application.Common.Integration.Accounting.IContabilidadParaTesoreria",
            // Fase 7 (T0145): + EstadoDelPeriodoAsync, la fecha contable propuesta de los hechos de Tesorería (DT §2.7).
            // Fase 19 (DT §2.7): + CompletitudDeLaMatrizAsync, la condición de la matriz completa para activar.
            // Segunda ronda del 2026-10-27 (D-i, FR-103): + ContabilizadosAsync, qué emisiones ya están en los libros (el disponible proyectado no las resta dos veces).
            // Feature 039: + PendienteDelCruceAsync, lo que aún se debe de la factura que corrige una nota del proveedor.
            ["CompletitudDeLaMatrizAsync", "ContabilizadosAsync", "CuentasBancariasDelPlanAsync", "CuentasPorPagarAsync", "EstadoDelPeriodoAsync", "EvaluarAsync", "MovimientosDeCuentaBancariaAsync", "PendienteDelCruceAsync", "SaldoContableAsync",
             "SaldoEnLibrosAsync", "VincularCuentaBancariaAsync", "VinculoAsync"]),
    ];

    /// <summary>Los espacios del consumidor contable de Tesorería.</summary>
    private static readonly string[] ConsumidoresContables =
    [
    ];

    /// <summary>Los espacios de la Tesorería nueva cuya dependencia mira la inversa (lo heredado no viaja en mensajes).</summary>
    private static readonly string[] EspaciosNuevos = ["IngenIA365ERP.Domain.Treasury", "IngenIA365ERP.Domain.Entities.Treasury.Activation"];

    private static readonly Lazy<ArchUnitNET.Domain.Architecture> Arquitectura = Arquitecturas.DominioYAplicacion;

    [Fact]
    public void Tesoreria_no_depende_de_Contabilidad_salvo_su_puerto() =>
        ReglaContable.SinDependencia(Arquitectura.Value, RecaudoYTesoreria.NamespacesDeTesoreria, RecaudoYTesoreria.EsDeTesoreria, Prohibido,
            "FR-004, R-22: Tesorería pregunta a Contabilidad sólo por IContabilidadParaTesoreria y le avisa por hechos");

    [Fact]
    public void Tesoreria_no_escribe_asientos_ni_conoce_cuentas() =>
        ReglaContable.SinNombresContables(RecaudoYTesoreria.ArchivosDeTesoreria(), "Tesorería conoce Contabilidad fuera de su puerto (FR-004, E-04)");

    [Fact]
    public void Cada_puerto_contable_declara_exactamente_sus_metodos() =>
        ReglaContable.MetodosExactos(Puertos);

    [Fact]
    public void El_consumidor_contable_no_depende_de_Tesoreria() =>
        ReglaContable.ConsumidorSinDependencia(Arquitectura.Value, ConsumidoresContables, EspaciosNuevos,
            "R-22: Contabilidad lee lo que Tesorería manda en los mensajes y le pregunta por IDimensionesDeTesoreria, no sus tablas ni su código");
}
