using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Deposits;

namespace IngenIA365ERP.Application.Lending.Deposits.BulkAccounts;

/// <summary>Los errores de las corridas masivas de aportes (2026-12-01, pedido del dueño). (nuevo)</summary>
public static class ErroresDeCorridasDeAportes
{
    public const string CodigoInexistente = "Lending.ContributionBulk.NotFound";
    public const string CodigoLineaInexistente = "Lending.ContributionBulk.LineNotFound";
    public const string CodigoLineaSinVersion = "Lending.ContributionBulk.LineWithoutVersion";
    public const string CodigoNoBorrador = ContributionBulkRun.CodigoNoBorrador;
    public const string CodigoEstadoInvalido = ContributionBulkRun.CodigoEstadoInvalido;
    public const string CodigoDatosInvalidos = ReglasDeCorridasDeAportes.CodigoDatosInvalidos;
    public const string CodigoVistaCambiada = "Lending.ContributionBulk.PreviewChanged";
    public const string CodigoNadaQueAplicar = "Lending.ContributionBulk.NothingToApply";
    public const string CodigoNoSeDeshace = "Lending.ContributionBulk.CannotUndo";
    public const string CodigoNoEsPlano = "Lending.ContributionBulk.NotFileSource";
    public const string CodigoAportesSinActivar = "Lending.ContributionBulk.ContributionsNotActivated";

    public static Error Inexistente() => new(CodigoInexistente, "La corrida no existe.");

    public static Error LineaInexistente() => new(CodigoLineaInexistente, "La línea de aportes no existe o está fuera de su alcance.");

    public static Error LineaSinVersion(string codigo, DateOnly fecha) => new ErrorConDatos(CodigoLineaSinVersion,
        $"La línea {codigo} no tiene condiciones vigentes al {fecha:dd/MM/yyyy}.", new { creditLineCode = codigo, date = fecha });

    public static Error De(ProblemaDeCartera p) => new ErrorConDatos(p.Codigo, p.Mensaje, p.Datos ?? new Dictionary<string, object?>());

    public static Error Datos(string mensaje, string campo) => new ErrorConDatos(CodigoDatosInvalidos, mensaje, new { field = campo });

    public static Error VistaCambiada() => new(CodigoVistaCambiada,
        "La vista previa cambió desde que la revisó (una cuenta cambió de cuota, se cerró o se abrió otra). Revise la vista previa nueva y confirme otra vez.");

    public static Error NadaQueAplicar() => new(CodigoNadaQueAplicar, "La vista previa no tiene ninguna cuenta que cambiar o abrir.");

    public static Error NoSeDeshace(int cuentas) => new ErrorConDatos(CodigoNoSeDeshace,
        $"{cuentas} {(cuentas == 1 ? "cuenta ya generó" : "cuentas ya generaron")} cuota con el valor nuevo: la corrida no se deshace. Corrija esas cuentas con otra " +
        "actualización.", new { accounts = cuentas });

    public static Error NoEsPlano() => new(CodigoNoEsPlano, "Esta corrida toma las cuentas de los filtros, no de un plano.");

    public static Error AportesSinActivar() => new(CodigoAportesSinActivar, "Los aportes todavía no están activados en esta cooperativa.");
}
