using FluentValidation;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Deposits.Accounts.GmfExemption;
using IngenIA365ERP.Application.Lending.Deposits.Activation;
using IngenIA365ERP.Application.Lending.Deposits.Ledger;
using IngenIA365ERP.Application.Lending.Deposits.Lines;
using IngenIA365ERP.Application.Lending.Origination;
using IngenIA365ERP.Application.Lending.Segregation;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Lending.Configuration;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Deposits;
using IngenIA365ERP.Domain.Lending.Segregation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Deposits.Accounts;

/// <summary>
/// Abre una cuenta de captación o de aportes (feature 014, US2, T073; api.md §4, <c>POST /api/lending/accounts</c>, <c>Lending.Accounts.Open</c>, con
/// clave; data-model §3.1, §3.2; FR-006, FR-018, FR-019, FR-030 a FR-036):
/// <list type="number">
/// <item>la línea en alcance, de captación o de aportes, activa y con condiciones vigentes hoy; un CDAT se constituye por su ruta y el contractual (K9, US7)
/// sella su contrato en la misma transacción (<c>Contractual.AperturaDeContractual</c>); la naturaleza activada en la Cartera (<c>Lending.Savings.NotActivated</c>, <c>Lending.Contributions.NotActivated</c>) y la entrega
/// desplegada; la oficina en el alcance y entre las que ofrecen la línea;</item>
/// <item>el titular del maestro, no fallecido, con los datos mínimos de conocimiento (<c>Lending.Savings.MemberDataIncomplete</c>), asociado vigente si
/// la línea, el perfil o la naturaleza (aportes) lo exigen (<c>Lending.Savings.MembersOnly</c>, «vincular primero»); la clase autorizada por el perfil
/// regulatorio; una sola cuenta de aportes viva por persona y un ahorro permanente vivo por persona y línea;</item>
/// <item>la titularidad (<see cref="TitularidadDeCuentas"/>: cotitulares, manejo, firmantes, representante de menores y personas jurídicas,
/// beneficiarios que suman 100 % y la autorización de datos del titular y los cotitulares); la declaración de origen de fondos si el depósito de
/// apertura de la línea alcanza el umbral de efectivo; la marca de exención del GMF con la política vigente (<c>Lending.Gmf.AlreadyMarked</c>);</item>
/// <item>en una transacción: el cerrojo de <c>LND_Setup</c> y de las personas, las listas restrictivas del titular y los cotitulares (una coincidencia
/// deja la cuenta <b>en apertura</b>, retenida para el oficial de cumplimiento, y responde el aviso <c>Lending.Screening.Blocked</c>), la cuenta con
/// sus partes, sus beneficiarios, su control y su marca, la intervención <c>Radicar</c> (quien abre no aprueba la apertura) y el número por
/// <see cref="NumeradorDeCartera"/> <b>al final</b> del orden de cerrojos.</item>
/// </list>
/// Nace <c>Active</c>, o <c>Opening</c> si la retienen las listas o si la línea exige un depósito de apertura (que llega por el contrato de cuentas). (nuevo)
/// </summary>
public sealed record OpenMemberAccountCommand(OpenAccountInput Input) : IRequest<Result<MemberAccountDto>>, IOperacionIdempotente, IConOficina
{
    public Guid OperationKey { get; init; }

    public Guid? BranchPublicId => Input?.OfficePublicId;
}

public sealed class OpenMemberAccountCommandValidator : AbstractValidator<OpenMemberAccountCommand>
{
    public OpenMemberAccountCommandValidator()
    {
        RuleFor(x => x.Input).NotNull();
        RuleFor(x => x.Input.LinePublicId).NotEmpty().WithMessage("Elija la línea.").When(x => x.Input is not null);
        RuleFor(x => x.Input.HolderPersonPublicId).NotEmpty().WithMessage("Elija el titular.").When(x => x.Input is not null);
        RuleFor(x => x.Input.OfficePublicId).NotEmpty().WithMessage("Elija la oficina.").When(x => x.Input is not null);
        RuleFor(x => x.Input).SetValidator(new ValidadorDeTitularidad()).When(x => x.Input is not null);
    }

    /// <summary>La forma de las partes y los beneficiarios (los valores los decide <c>ReglasDeTitularidad</c>).</summary>
    private sealed class ValidadorDeTitularidad : AbstractValidator<OpenAccountInput>
    {
        public ValidadorDeTitularidad()
        {
            RuleFor(x => x.HandlingMode).IsInEnum();
            RuleFor(x => x.Parties).NotNull();
            RuleForEach(x => x.Parties).SetValidator(new ValidadorDeParte());
            RuleFor(x => x.Beneficiaries).NotNull();
            RuleForEach(x => x.Beneficiaries).ChildRules(b => b.RuleFor(x => x.PersonPublicId).NotEmpty().WithMessage("Elija el beneficiario."));
        }
    }
}

/// <summary>La forma de una parte pedida. (nuevo)</summary>
public sealed class ValidadorDeParte : AbstractValidator<MemberAccountPartyInput>
{
    public ValidadorDeParte()
    {
        RuleFor(x => x.PersonPublicId).NotEmpty().WithMessage("Elija la persona.");
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.RepresentationBasis).MaximumLength(30);
    }
}

public sealed class OpenMemberAccountCommandHandler(
    IApplicationDbContext db,
    IContextoDeLineasDeCaptacion contexto,
    TitularidadDeCuentas titularidad,
    ReglasDeParametrosDeCartera parametros,
    IConsultaDeListasDeCartera listas,
    RegistroDeIntervenciones intervenciones,
    RegistroDeCuentas registro,
    NumeradorDeCartera numerador,
    ICerrojoDeCartera cerrojo,
    IAlcanceDeCartera alcance,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj,
    Contractual.AperturaDeContractual? contractual = null) : IRequestHandler<OpenMemberAccountCommand, Result<MemberAccountDto>>
{
    /// <summary>El tipo del expediente de segregación de una cuenta (US16, T163: del catálogo de la segregación de captaciones).</summary>
    public const string Expediente = SegregacionDeCaptaciones.AperturaDeCuenta;

    /// <inheritdoc cref="AperturaDeCuentas.PrefijoDe"/>
    public static string PrefijoDe(CreditLine linea) => AperturaDeCuentas.PrefijoDe(linea);

    private readonly AperturaDeCuentas _apertura = new(db, contexto, titularidad, parametros, listas, intervenciones, registro, numerador, cerrojo, alcance,
        auditoria, reloj);

    public async Task<Result<MemberAccountDto>> Handle(OpenMemberAccountCommand request, CancellationToken ct)
    {
        // US7 (T182): un ahorro contractual revisa su contrato antes de abrir (no se abre si no cabe) y lo sella dentro de la transacción de la apertura; una
        // cuenta que no es contractual no lo acepta.
        Func<MemberAccount, Task<Result>>? dentro = null;
        if (contractual is not null && (request.Input.Contractual is not null || await EsContractualAsync(request.Input.LinePublicId, ct)))
        {
            if (await contractual.RevisarAsync(request.Input, ct) is { } contrato) return Result.Failure<MemberAccountDto>(contrato);
            dentro = contractual.DentroDeLaApertura(request.Input.Contractual);
        }
        var abierta = await _apertura.AbrirAsync(request.Input, paraCdat: false, dentro, ct);
        return abierta.IsFailure
            ? Result.Failure<MemberAccountDto>(abierta.Error)
            : Result.Success(await LectorDeCuentas.DtoAsync(db, abierta.Value.Cuenta, reloj.HoyLocal, ct, abierta.Value.Avisos));
    }

    /// <summary>¿Es contractual la versión vigente de la línea pedida? (sin alcance: la apertura lo revisa después).</summary>
    private async Task<bool> EsContractualAsync(Guid linea, CancellationToken ct)
    {
        var id = await db.CreditLines.AsNoTracking().Where(l => l.PublicId == linea && !l.IsDeleted).Select(l => (int?)l.Id).FirstOrDefaultAsync(ct);
        return id is { } lineaId
               && (await LectorDeLineasDeCaptacion.VigenteDeCaptacionAsync(db, lineaId, reloj.HoyLocal, null, ct))?.DepositClass == DepositClass.Contractual;
    }
}

/// <summary>Una cuenta recién abierta y los avisos de la apertura (una coincidencia en listas que la retiene). (nuevo)</summary>
public sealed record CuentaAbierta(MemberAccount Cuenta, IReadOnlyList<MemberAccountWarningDto> Avisos);

/// <summary>
/// La apertura de una cuenta de captación o de aportes (feature 014, US2, T073; refactor de US6, T170): todo lo que hacía el comando de apertura, como servicio
/// para que el CDAT la reutilice. <c>paraCdat</c> admite la clase CDAT —que sólo se abre por su ruta—, no activa la cuenta (queda en apertura esperando el
/// fondeo) y no aplica el depósito ni el origen de fondos de la apertura (los rige el fondeo); <c>dentroDeLaTransaccion</c> corre en la misma transacción,
/// con la cuenta numerada y guardada (la propuesta del CDAT y su fondeo). (nuevo)
/// </summary>
public sealed class AperturaDeCuentas(
    IApplicationDbContext db,
    IContextoDeLineasDeCaptacion contexto,
    TitularidadDeCuentas titularidad,
    ReglasDeParametrosDeCartera parametros,
    IConsultaDeListasDeCartera listas,
    RegistroDeIntervenciones intervenciones,
    RegistroDeCuentas registro,
    NumeradorDeCartera numerador,
    ICerrojoDeCartera cerrojo,
    IAlcanceDeCartera alcance,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj)
{
    private const string Expediente = SegregacionDeCaptaciones.AperturaDeCuenta;

    public async Task<Result<CuentaAbierta>> AbrirAsync(OpenAccountInput e, bool paraCdat, Func<MemberAccount, Task<Result>>? dentroDeLaTransaccion,
        CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        if (e.OpeningDate is { } fecha && fecha != hoy) return Falla(ErroresDeCuentas.FechaDeApertura(hoy));

        // ------------------------------------------------------------------------------------------------- la línea --
        var encontrada = await LectorDeLineasDeCaptacion.LineaEnAlcanceAsync(db, alcance, auditoria, e.LinePublicId, seguir: false, ct);
        if (encontrada.IsFailure) return Falla(encontrada.Error);
        var linea = encontrada.Value;
        if (linea.Nature == LineNature.Placement) return Falla(ErroresDeCuentas.De(MemberAccount.ValidarNaturaleza(LineNature.Placement, null)!));
        var naturaleza = linea.Nature;
        if (!(await ActivacionesDeCaptacion.LeerAsync(db, ct)).RigeEn(naturaleza, hoy)) return Falla(ErroresDeCuentas.SinActivar(naturaleza));
        if (EntregaDeLineas.NoDisponible(naturaleza, contexto.Entrega) is { } sinEntrega) return Falla(sinEntrega);
        if (linea.Status != CreditLineStatus.Active) return Falla(ErroresDeCuentas.LineaNoAbre(linea.Code, linea.Status.ToString()));

        DepositLineVersion? version = null;
        DepositClass? clase = null;
        if (naturaleza == LineNature.Deposit)
        {
            version = await LectorDeLineasDeCaptacion.VigenteDeCaptacionAsync(db, linea.Id, hoy, null, ct);
            if (version is null) return Falla(ErroresDeCuentas.LineaSinVersion(linea.Code, hoy));
            clase = version.DepositClass;
            if (clase == DepositClass.TermDeposit && !paraCdat) return Falla(ErroresDeCuentas.UsarRutaDeCdat());
            if (clase != DepositClass.TermDeposit && paraCdat) return Falla(ErroresDeCuentas.De(ProblemaDeCartera.Con(Lending.Deposits.TermDeposits.ErroresDeCdat.CodigoNoEsCdat,
                "La línea elegida no es de CDAT.", "linePublicId", e.LinePublicId)));
            // El contractual sella sus condiciones al constituirse (FR-007): llega con K9 (US7).
            if (clase == DepositClass.Contractual && contexto.Entrega < EntregaDeCartera.K9)
                return Falla(new ErrorConDatos(RequisitosDeActivacionDeCaptaciones.CodigoEntregaNoDisponible,
                    "El ahorro contractual llega con la entrega K9 de la Cartera, que todavía no está desplegada.",
                    new { nature = naturaleza.ToString(), availableFrom = EntregaDeCartera.K9.ToString() }));
        }
        else if (await LectorDeLineasDeCaptacion.VigenteDeAportesAsync(db, linea.Id, hoy, null, ct) is null)
        {
            return Falla(ErroresDeCuentas.LineaSinVersion(linea.Code, hoy));
        }

        // ------------------------------------------------------------------------------------------------ la oficina --
        var oficina = await db.Branches.AsNoTracking().Where(b => b.PublicId == e.OfficePublicId && !b.IsDeleted).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct);
        var enAlcance = await alcance.AsegurarAsync(oficina, null, Error.NotFound, auditoria, "Branch", e.OfficePublicId, ct);
        if (oficina is null || enAlcance.IsFailure) return Falla(Error.NotFound);
        if (version?.LeerOficinas() is { Count: > 0 } ofrecida && !ofrecida.Contains(e.OfficePublicId)) return Falla(ErroresDeCuentas.OficinaNoAdmitida(linea.Code));

        // ------------------------------------------------------------------------------------------------- el titular --
        var titular = await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.PublicId == e.HolderPersonPublicId && !p.IsDeleted, ct);
        if (titular is null) return Falla(ErroresDeGobierno.PersonaInexistente());
        if (titular.IsDeceased) return Falla(ErroresDeCuentas.TitularFallecido(titular.PublicId));
        if (LectorDeCuentas.DatosFaltantes(titular) is { Count: > 0 } faltan) return Falla(ErroresDeCuentas.DatosIncompletos(titular.PublicId, faltan));

        var perfil = await contexto.PerfilAsync(hoy, ct);
        if (naturaleza == LineNature.Deposit
            && ReglasDeLineaDeCaptacion.ValidarClaseAutorizada(clase!.Value, perfil.AutorizaCaptar, perfil.TipoDeOrganizacion, perfil.PerfilPublicId) is { } noAutorizada)
            return Falla(ErroresDeCuentas.De(noAutorizada));
        var exigeAsociado = naturaleza == LineNature.Contribution || version!.RequiresAssociate || perfil.SoloAsociados;
        if (exigeAsociado && !(await PersonaDeOriginacion.AfiliacionAsync(db, titular, hoy, ct)).Activo)
            return Falla(ErroresDeCuentas.SoloAsociados(titular.PublicId, ReferenciasDeGobierno.Nombre(titular), titular.IsAssociate ? "Withdrawn" : "NotAssociate"));
        // 2026-11-24: varias cuentas de aportes por asociado, cada una con su número elegido (CuentasDeAportesPorAsociado).
        var variasDeAportes = naturaleza == LineNature.Contribution && await CuentasDeAportesPorAsociado.VariasAsync(parametros, hoy, ct);
        if (!string.IsNullOrWhiteSpace(e.ContributionNumber))
        {
            if (naturaleza != LineNature.Contribution) return Falla(CuentasDeAportesPorAsociado.NumeroSoloDeAportes());
            if (!variasDeAportes) return Falla(CuentasDeAportesPorAsociado.NumeroSinVarias());
            if (CuentasDeAportesPorAsociado.Normalizar(e.ContributionNumber) is { IsFailure: true } invalido) return Falla(invalido.Error);
        }
        if (await UnicaVivaAsync(naturaleza, clase, titular.Id, linea.Id, variasDeAportes, ct) is { } yaAbierta) return Falla(yaAbierta);
        // 2026-11-24: la cuota propia de la cuenta de aportes y su canal de pago (Aportes.OrigenDeLaCuota).
        if (naturaleza != LineNature.Contribution && CuotaPropiaDeAportes.TieneDatos(e.ContributionInstallment))
            return Falla(CuotaPropiaDeAportes.SoloAportes());
        if (naturaleza == LineNature.Contribution
            && CuotaPropiaDeAportes.Validar(e.ContributionInstallment, await CuotaPropiaDeAportes.DeLaCuentaAsync(parametros, hoy, ct), hoy) is { IsFailure: true } mala)
            return Falla(mala.Error);

        // ------------------------------------------------------------------------------------------------ titularidad --
        var resuelta = await titularidad.ResolverAsync(titular, naturaleza, version, e.HandlingMode, e.Parties, e.Beneficiaries, hoy, ct);
        if (resuelta.IsFailure) return Falla(resuelta.Error);
        // Decisión del dueño del 2026-10-18 (research §13 D34): la constancia de beneficiarios firmada por el titular se exige también al abrir (hasta esa
        // fecha era opcional al abrir y obligatoria sólo al cambiarlos, E47).
        if (resuelta.Value.Beneficiarios.Count > 0 && e.BeneficiaryRecordAttachmentPublicId is null)
            return Falla(new ErrorConDatos(Parties.SetMemberAccountPartiesCommandHandler.CodigoConstanciaRequerida,
                "Los beneficiarios se registran con la constancia firmada por el titular: adjúntela y vuelva a abrir la cuenta.",
                new { field = "beneficiaryRecordAttachmentPublicId" }));

        // FR-032, FR-059: el depósito de apertura que alcanza el umbral de efectivo pide la declaración de origen de fondos.
        if (!paraCdat && version is { MinOpeningAmount: > 0m } && await LectorDeCuentas.UmbralDeOrigenDeFondosAsync(parametros, hoy, ct) is { } umbral
            && version.MinOpeningAmount >= umbral && e.SourceOfFunds?.DeclarationAttachmentPublicId is null)
            return Falla(ErroresDeCuentas.OrigenDeFondos(umbral, version.MinOpeningAmount));

        if (e.MarkGmfExempt)
        {
            if (naturaleza != LineNature.Deposit)
                return Falla(ErroresDeCuentas.De(ProblemaDeCartera.Con(GmfExemptAccount.CodigoNoEsAhorro,
                    "Sólo una cuenta de ahorro se marca exenta del GMF: una cuenta de aportes no.", "markGmfExempt", true)));
            if (await LectorDeCuentas.PoliticaDeGmfAsync(parametros, hoy, ct) is var politica && politica != GmfExemptionPolicy.SingleMarkedAccount)
                return Falla(ErroresDeCuentas.PoliticaSinMarca(politica.ToString()));
        }

        var publicId = Guid.NewGuid();
        var verificada = await intervenciones.VerificarAsync(new ExpedienteDeCartera(Expediente, SegregacionDeCaptaciones.Raiz(Expediente, publicId)), AccionesDeSegregacion.Radicar, hoy, ct);
        if (verificada.IsFailure) return Falla(verificada.Error);

        try
        {
            return await AbrirEnTransaccionAsync();
        }
        catch (AperturaRevertidaException revertida)
        {
            db.DescartarCambios();
            return Falla(revertida.Error);
        }

        Task<Result<CuentaAbierta>> AbrirEnTransaccionAsync() => TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var ahora = reloj.UtcNow;
            var personas = resuelta.Value.Partes.Where(p => p.Papel is MemberAccountPartyRole.Holder or MemberAccountPartyRole.CoHolder)
                .Select(p => p.PersonaId).Distinct().Order().ToList();
            await cerrojo.TomarSetupAsync(exclusivo: false, ct);
            await cerrojo.BloquearDeudoresAsync(personas, ModoDeEspera.Esperar, ct);
            // Bajo el cerrojo de la persona: la cuenta de aportes, el permanente y la marca del GMF, que otra apertura pudo tomar mientras tanto.
            if (await UnicaVivaAsync(naturaleza, clase, titular.Id, linea.Id, variasDeAportes, ct) is { } tomada) return Falla(tomada);
            string? numeroDeAportes = null;
            if (variasDeAportes)
            {
                var numerada = await CuentasDeAportesPorAsociado.NumerarAsync(db, linea.Code, titular, e.ContributionNumber, ct);
                if (numerada.IsFailure) return Falla(numerada.Error);
                numeroDeAportes = numerada.Value;
            }
            if (e.MarkGmfExempt && await MarcaVigenteAsync(titular.Id, ct) is { } marcada) return Falla(marcada);

            // FR-032: listas restrictivas del titular y los cotitulares; una coincidencia retiene la apertura para el oficial.
            var avisos = new List<MemberAccountWarningDto>();
            var coincidencias = new List<Guid>();
            foreach (var persona in personas)
            {
                var consultada = await listas.ConsultarAsync(new PedidoDeConsultaDeListas(persona, ScreeningContext.AccountOpening), ct);
                if (!consultada.CuentaComoConsulta)
                    return Falla(new ErrorConDatos(ErroresDeOriginacion.CodigoCanalNoDisponible,
                        "La consulta de listas restrictivas no está disponible: no se puede abrir la cuenta sin ella. Intente más tarde.",
                        new { channelCode = consultada.Resultado.ChannelCode }));
                if (consultada.Bloquea) coincidencias.Add(consultada.Resultado.PublicId);
            }
            if (coincidencias.Count > 0)
            {
                var aviso = ErroresDeCuentas.ListasBloquean(coincidencias);
                avisos.AddRange(coincidencias.Select(c => new MemberAccountWarningDto(aviso.Code, aviso.Message, c)));
            }
            // Feature 039: con «Advertir», la cuenta se abre y la respuesta dice de quién falta la autorización de tratamiento de datos.
            avisos.AddRange(resuelta.Value.SinAutorizacion.Select(p => p.Aviso()));

            var cuenta = MemberAccount.Abrir(linea.Id, naturaleza, clase, titular.Id, oficina.Value, e.HandlingMode, hoy, verificada.Value.UsuarioId, ahora);
            cuenta.PublicId = publicId;
            if (naturaleza == LineNature.Contribution) CuotaPropiaDeAportes.Aplicar(cuenta, e.ContributionInstallment);
            if (!paraCdat && coincidencias.Count == 0 && version is not { MinOpeningAmount: > 0m }) cuenta.Activar(hoy, ahora);
            db.MemberAccounts.Add(cuenta);
            foreach (var fila in TitularidadDeCuentas.Filas(cuenta, resuelta.Value.Partes, hoy)) db.MemberAccountParties.Add(fila);
            foreach (var fila in TitularidadDeCuentas.FilasDeBeneficiarios(cuenta, resuelta.Value.Beneficiarios, 1, e.BeneficiaryRecordAttachmentPublicId, hoy))
                db.MemberAccountParties.Add(fila);
            registro.IniciarControl(cuenta, hoy, ahora);
            intervenciones.Registrar(verificada.Value, Expediente, publicId);
            // Al final del orden de cerrojos: el consecutivo de la línea (FR-019, FR-035); la de aportes con varias por asociado lleva el compuesto.
            if (numeroDeAportes is not null) NumeradorDeCartera.NumeroElegidoDeAportes(cuenta, numeroDeAportes);
            else await numerador.NumerarCuentaAsync(cuenta, linea.Code, PrefijoDe(linea), ct);
            await db.SaveChangesAsync(ct);
            if (resuelta.Value.SinAutorizacion.Count > 0)
                await auditoria.EmitirCuentaSinAutorizacionAsync(publicId, "Opening", resuelta.Value.SinAutorizacion.Select(p => p.PublicId).ToList(), ct);

            if (e.MarkGmfExempt)
            {
                db.GmfExemptAccounts.Add(GmfExemptAccount.Marcar(cuenta, hoy, "Marcada al abrir la cuenta, a solicitud del titular.", verificada.Value.UsuarioId));
                await db.SaveChangesAsync(ct);
            }
            if (dentroDeLaTransaccion is not null && await dentroDeLaTransaccion(cuenta) is { IsFailure: true } fallo)
            {
                // La excepción revierte la transacción explícita; el resultado la deja ver a quien llama.
                throw new AperturaRevertidaException(fallo.Error);
            }
            return Result.Success(new CuentaAbierta(cuenta, avisos));
        }, ct);
    }

    /// <summary>El prefijo del número de las cuentas de una línea: su código y un guion (el consecutivo es por línea, data-model §0.4).</summary>
    public static string PrefijoDe(CreditLine linea) => linea.Code + "-";

    /// <summary>
    /// Una cuenta de aportes viva por persona (salvo que la cooperativa admita varias, <paramref name="variasDeAportes"/>), un ahorro permanente vivo por
    /// persona y línea. US10 (T102, FR-030, FR-085): con un retiro aprobado, liquidado o por rehacer la persona sólo recibe operaciones del retiro (no abre
    /// cuentas); terminado el retiro, el reingreso abre cuentas nuevas y las canceladas conservan su historia.
    /// </summary>
    private async Task<Error?> UnicaVivaAsync(LineNature naturaleza, DepositClass? clase, int titularId, int lineaId, bool variasDeAportes, CancellationToken ct)
    {
        var retiro = await db.MembershipWithdrawals.AsNoTracking()
            .Where(w => w.PersonId == titularId && !w.IsDeleted && (w.Status == MembershipWithdrawalStatus.Approved
                        || w.Status == MembershipWithdrawalStatus.Settled || w.Status == MembershipWithdrawalStatus.ToRedo))
            .Select(w => new { w.Number, w.Status }).FirstOrDefaultAsync(ct);
        if (retiro is not null) return Withdrawals.ErroresDeRetiro.EnCurso(retiro.Number, retiro.Status);
        if (naturaleza == LineNature.Contribution)
        {
            if (variasDeAportes) return null;
            var numero = await db.MemberAccounts.AsNoTracking()
                .Where(a => a.HolderPersonId == titularId && a.Nature == LineNature.Contribution && a.Status != MemberAccountStatus.Closed && !a.IsDeleted)
                .Select(a => a.Number).FirstOrDefaultAsync(ct);
            return numero is null ? null : ErroresDeCuentas.AportesYaAbierta(numero);
        }
        if (clase != DepositClass.Permanent) return null;
        var permanente = await db.MemberAccounts.AsNoTracking()
            .Where(a => a.HolderPersonId == titularId && a.CreditLineId == lineaId && a.DepositClass == DepositClass.Permanent
                        && a.Status != MemberAccountStatus.Closed && !a.IsDeleted)
            .Select(a => a.Number).FirstOrDefaultAsync(ct);
        return permanente is null ? null : ErroresDeCuentas.PermanenteYaAbierto(permanente);
    }

    private async Task<Error?> MarcaVigenteAsync(int personaId, CancellationToken ct) => await MarcasDeGmf.VigenteAsync(db, personaId, ct) is { } vigente
        ? ErroresDeCuentas.YaMarcada(vigente.AccountPublicId, vigente.AccountNumber, vigente.ValidFrom)
        : null;

    private static Result<CuentaAbierta> Falla(Error e) => Result.Failure<CuentaAbierta>(e);
}

/// <summary>Lo que hizo fallar el trabajo dentro de la transacción de la apertura: la revierte entera. (nuevo)</summary>
public sealed class AperturaRevertidaException(Error error) : Exception(error.Message)
{
    public Error Error { get; } = error;
}
