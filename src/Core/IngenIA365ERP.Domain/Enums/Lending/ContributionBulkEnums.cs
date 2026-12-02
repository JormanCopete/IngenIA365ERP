namespace IngenIA365ERP.Domain.Enums.Lending;

// 2026-12-01 (pedido del dueño): las corridas masivas de aportes —actualizar la cuota de muchas cuentas a la vez y abrir cuentas de aportes en masa—.
// Ver Domain/Entities/Lending/Deposits/Accounts/ContributionBulkRun.cs. (nuevo)

/// <summary>Qué hace una corrida masiva de aportes.</summary>
public enum ContributionBulkRunKind
{
    /// <summary>Cambia la cuota (y, si se pide, el canal de pago) de las cuentas de aportes elegidas, desde un mes.</summary>
    InstallmentUpdate = 1,

    /// <summary>Abre una cuenta de aportes a cada asociado elegido.</summary>
    AccountOpening = 2,
}

/// <summary>El ciclo de vida de una corrida masiva de aportes.</summary>
public enum ContributionBulkRunStatus
{
    /// <summary>Borrador: se cambia, se recalcula su vista previa y se confirma o se descarta.</summary>
    Draft = 1,

    /// <summary>Confirmada para un mes que todavía no empieza: la aplica el paso de captaciones del primer día de ese mes.</summary>
    Scheduled = 2,

    /// <summary>Apertura confirmada: la pantalla abre las cuentas por tandas.</summary>
    Running = 3,

    /// <summary>Aplicada: cada cuenta quedó aplicada, omitida o fallida con su motivo.</summary>
    Completed = 4,

    /// <summary>Descartada en borrador, o programada y cancelada antes de aplicarse.</summary>
    Discarded = 5,

    /// <summary>Actualización deshecha: las cuentas volvieron a la cuota y el canal de antes.</summary>
    Undone = 6,
}

/// <summary>Lo que pasó con una cuenta (o un asociado) de la corrida.</summary>
public enum ContributionBulkLineStatus
{
    /// <summary>Entra: se aplicará al confirmar (o al llegar el mes, o en la tanda de la apertura).</summary>
    Included = 1,

    /// <summary>Queda fuera, con su motivo.</summary>
    Skipped = 2,

    /// <summary>Se aplicó: la cuota cambió o la cuenta se abrió.</summary>
    Applied = 3,

    /// <summary>Se intentó y falló, con el error.</summary>
    Failed = 4,

    /// <summary>Se aplicó y se deshizo.</summary>
    Undone = 5,
}

/// <summary>Qué le hace a la cuota una actualización masiva.</summary>
public enum ContributionInstallmentAction
{
    /// <summary>Pone un valor (0 = la cuenta no cobra cuota).</summary>
    SetAmount = 1,

    /// <summary>Sube o baja la cuota propia un porcentaje, con el redondeo de la línea.</summary>
    ChangePercent = 2,

    /// <summary>Quita la cuota propia: desde ahí la cuenta sigue la cuota de la línea y sus versiones nuevas.</summary>
    FollowLine = 3,

    /// <summary>Deja la cuota como está: sólo cambia el canal de pago.</summary>
    KeepAmount = 4,
}

/// <summary>De dónde salen las cuentas (o los asociados) de una corrida masiva de aportes.</summary>
public enum ContributionBulkSource
{
    /// <summary>De los filtros de la corrida.</summary>
    Filters = 1,

    /// <summary>De un plano subido al borrador.</summary>
    File = 2,
}
