using IngenIA365ERP.Application.Accounting.Budgets.FollowUp;
using IngenIA365ERP.Application.Accounting.Budgets.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Accounting.Budgeting;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Enums.Parameters;

namespace IngenIA365ERP.Application.Tests.Accounting.Common;

/// <summary>Los parámetros del presupuesto y su guarda sobre los datos de prueba: sin sembrar nada rigen los valores por defecto.</summary>
internal static class PresupuestoDePrueba
{
    public static ConfiguracionDePresupuesto Configuracion(ContabilidadTestData d) => new(new LectorDeParametros(d.Db), d.Clock);

    public static GuardaDelPresupuesto Guarda(ContabilidadTestData d, ICurrentUserService? quien = null) => new(d.Db, quien ?? d.User, Configuracion(d));

    public static void Poner(ContabilidadTestData d, string clave, string valor)
    {
        d.Db.ParameterVersions.Add(new ParameterVersion
        {
            Module = ParametrosDePresupuesto.Modulo, Key = clave, ScopeKind = ParameterScopeKind.None, ScopeId = 0, Value = valor, ValidFrom = new DateOnly(2026, 1, 1), Reason = "prueba",
        });
        d.Db.SaveChanges();
    }
}
