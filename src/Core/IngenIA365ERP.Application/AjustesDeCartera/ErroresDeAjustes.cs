using IngenIA365ERP.Application.Common.Models;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>Los errores de las notas de ajuste de cartera (2026-12-04, feature 035). (nuevo)</summary>
public static class ErroresDeAjustes
{
    public const string CodigoInexistente = "Lending.Adjustment.NotFound";
    public const string CodigoNoBorrador = "Lending.Adjustment.NotDraft";
    public const string CodigoEstadoInvalido = "Lending.Adjustment.InvalidState";
    public const string CodigoInvalida = "Lending.Adjustment.Invalid";
    public const string CodigoSinRevisar = "Lending.Adjustment.NotReviewed";
    public const string CodigoVistaCambiada = "Lending.Adjustment.PreviewChanged";
    public const string CodigoLineasInvalidas = "Lending.Adjustment.LinesInvalid";
    public const string CodigoAumentoNoPermitido = "Lending.Adjustment.IncreaseNotAllowed";
    public const string CodigoNoCuadra = "Lending.Adjustment.Unbalanced";
    public const string CodigoAutoaprobacion = "Lending.Adjustment.SelfApproval";
    public const string CodigoSinPolitica = "Lending.Adjustment.NoApprovalRequired";
    public const string CodigoSinUsuario = "Lending.Adjustment.NoUser";
    public const string CodigoMotivoInexistente = "Lending.Adjustment.ReasonNotFound";
    public const string CodigoMotivoDuplicado = "Lending.Adjustment.ReasonDuplicate";
    public const string CodigoCuentaNoElegible = "Lending.Adjustment.AccountNotEligible";
    public const string CodigoMotivoRequerido = "Lending.Adjustment.ReasonRequired";

    public static Error Inexistente() => new(CodigoInexistente, "La nota de ajuste no existe.");

    public static Error NoBorrador(string numero) => new(CodigoNoBorrador, $"La nota {numero} ya no es un borrador: no se edita.");

    public static Error EstadoInvalido(string numero, string accion) => new(CodigoEstadoInvalido, $"La nota {numero} no está en un estado que permita {accion}.");

    public static Error SinRevisar(string numero) => new(CodigoSinRevisar,
        $"La nota {numero} no tiene una revisión sin bloqueos: revísela antes de enviarla a aprobar.");

    public static Error VistaCambiada(string numero) => new(CodigoVistaCambiada,
        $"La nota {numero} cambió desde su última revisión: revísela otra vez y vuelva a enviarla.");

    public static Error Invalida(IReadOnlyList<ProblemaDeLaNotaDto> bloqueantes) => new ErrorConDatos(CodigoInvalida,
        bloqueantes.Count == 1 ? bloqueantes[0].Message : $"La nota tiene {bloqueantes.Count} cosas por corregir: no se aplicó nada.", new { problems = bloqueantes });

    public static Error LineasInvalidas(IReadOnlyList<ErrorDeFilaDeAjuste> errores) => new ErrorConDatos(CodigoLineasInvalidas,
        errores.Count == 1 ? $"Fila {errores[0].Row}: {errores[0].Message}" : $"Hay {errores.Count} filas por corregir: no se guardó ninguna.", new { errors = errores });

    public static Error Autoaprobacion() => new(CodigoAutoaprobacion,
        "La nota la aprueba otra persona: quien la preparó, la cambió, la revisó o la envió no la aprueba (salvo que la cooperativa encienda Ajustes.UnaPersonaHaceTodo).");

    public static Error SinPolitica() => new(CodigoSinPolitica, "La política de aprobación no pidió aprobación para la nota: revise la política del sujeto «Nota de ajuste de cartera».");

    public static Error SinUsuario() => new(CodigoSinUsuario, "No se sabe quién hace la petición.");

    public static Error MotivoInexistente() => new(CodigoMotivoInexistente, "El motivo de ajuste no existe.");

    public static Error MotivoDuplicado(string codigo, string nombre) => new ErrorConDatos(CodigoMotivoDuplicado,
        $"Ya existe el motivo {codigo} ({nombre}).", new { code = codigo, name = nombre });

    public static Error CuentaNoElegible(string codigo, string motivo) => new(CodigoCuentaNoElegible, $"La cuenta {codigo} no sirve para las notas de ajuste: {motivo}");

    public static Error MotivoRequerido() => new(CodigoMotivoRequerido, "Diga el motivo.");
}

/// <summary>Un error de una fila de la grilla o del plano: la fila (1, 2, …), la columna y el mensaje. (nuevo)</summary>
public sealed record ErrorDeFilaDeAjuste(int Row, string Column, string Message);
