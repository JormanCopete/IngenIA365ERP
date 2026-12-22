using System.Globalization;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Domain.Adjustments;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Adjustments;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Lending.Parameters;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>Lo que dijo la revisión: la vista para la pantalla, si bloquea y la huella del contenido revisado. (nuevo)</summary>
public sealed record ResultadoDeRevision(RevisionDeLaNotaDto Revision, bool Bloquea, string Huella)
{
    public IReadOnlyList<ProblemaDeLaNotaDto> Bloqueantes => Revision.Problems.Where(p => p.Blocking).ToList();
}

/// <summary>
/// <b>La revisión de una nota de ajuste de cartera</b> (feature 035, FR-011 a FR-016): todo lo que se puede saber antes de aplicar, sin escribir nada en la
/// petición. El encabezado (fecha valor, motivo, descripción, soporte), la forma de cada línea, sus productos, las facturas pendientes, los saldos a favor y
/// anticipos disponibles, lo que la nota sube (<c>Ajustes.AumentarSaldos</c>), las cuentas contables (habilitadas para Ajustes de cartera y, si no son la del
/// motivo, con <c>Lending.Adjustments.FreeAccount</c>), el cuadre de cada asociado (D4: no se pasa valor entre asociados, salvo con «Ajustes.CrucesEntrePersonas»: entonces el de la nota), el puente en la matriz de Recaudo, el
/// comprobante (validado por el contrato contable), los avisos de saldos volteados o sobregirados (<see cref="RevisionDeSaldosDeLaNota"/>, al revisar) y, si
/// nada de eso bloquea, el <b>ensayo</b> de los recibos y saldos en un ámbito aparte que se revierte. Lo usan la
/// revisión, el envío y la aplicación (ésta sin los permisos de quien aprueba: los de la cuenta libre y la fecha anterior los mira la revisión de quien preparó).
/// (nuevo)
/// </summary>
public sealed class ReglasDeLaNotaDeAjuste(
    IAjustesEnRecaudo recaudo,
    ComprobanteDeLaNota comprobante,
    AccountingPoster poster,
    AplicacionDeNotaDeAjuste aplicacion,
    RevisionDeSaldosDeLaNota saldosQueDeja,
    ILectorDeParametros lector,
    IPermissionChecker permisos,
    IDateTimeService reloj)
{
    public const string PermisoCuentaLibre = "Lending.Adjustments.FreeAccount";
    public const string PermisoFechaAnterior = "Lending.Adjustments.Backdate";
    public const string CodigoSinTipoDeComprobante = "Lending.Adjustment.VoucherTypeMissing";
    public const string CodigoRegla = "Lending.Adjustment.Rule";

    private const int MaximoDeLineasPorDefecto = 1000;
    private static readonly CultureInfo Co = FormatoDelProducto.Cultura;

    public static Error SinTipoDeComprobante() => new(CodigoSinTipoDeComprobante,
        "Falta el tipo de comprobante de las notas de ajuste: cree en Contabilidad un tipo de uso «Módulo» y módulo «Ajustes de cartera» y póngalo en el parámetro "
        + "de Cartera «Ajustes.TipoDeComprobante».");

    /// <summary>
    /// Revisa la nota cargada. Con <paramref name="permisosDelActor"/> mira también los permisos de quien revisa (cuenta libre, fecha anterior); con
    /// <paramref name="ensayar"/>, si nada bloquea antes, ensaya los recibos y saldos.
    /// </summary>
    public async Task<ResultadoDeRevision> RevisarAsync(CargaDeLaNota carga, bool permisosDelActor, bool ensayar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(carga);
        var nota = carga.Nota;
        var lineas = carga.Lineas;
        var hoy = reloj.HoyLocal;
        var problemas = new List<ProblemaDeLaNotaDto>();
        void Bloquea(int? linea, string campo, string mensaje, string codigo = CodigoRegla) => problemas.Add(new ProblemaDeLaNotaDto(linea, campo, codigo, mensaje));
        void Avisa(int? linea, string campo, string mensaje, string codigo = CodigoRegla) =>
            problemas.Add(new ProblemaDeLaNotaDto(linea, campo, codigo, mensaje, Blocking: false));

        // ------------------------------------------------------------------------------------------------ encabezado --
        if (string.IsNullOrWhiteSpace(nota.Description)) Bloquea(null, "description", "Diga en qué consiste la nota (la descripción).");
        if (carga.OficinaPublicId == Guid.Empty) Bloquea(null, "branch", "La oficina de la nota no existe.");
        if (nota.ValueDate > hoy) Bloquea(null, "valueDate", $"La fecha valor ({nota.ValueDate:yyyy-MM-dd}) no puede ser posterior a hoy.");
        else if (nota.ValueDate < hoy && permisosDelActor && !await permisos.HasPermissionAsync(PermisoFechaAnterior, ct))
            Bloquea(null, "valueDate", $"Para fechar la nota antes de hoy ({nota.ValueDate:yyyy-MM-dd}) se necesita el permiso «Fecha valor anterior en notas de ajuste».");
        if (nota.ReasonId is not null && carga.Motivo is not { IsActive: true, IsDeleted: false })
            Bloquea(null, "reason", "El motivo de la nota ya no está activo: elija otro.");

        // ----------------------------------------------------------------------------------------------------- líneas --
        if (lineas.Count == 0) Bloquea(null, "lines", "La nota no tiene líneas.");
        var maximo = await EnteroAsync(ParametrosDeCartera.AjustesMaximoDeLineas, nota.ValueDate, ct) ?? MaximoDeLineasPorDefecto;
        if (lineas.Count > maximo) Bloquea(null, "lines", $"La nota tiene {lineas.Count} líneas y el máximo es {maximo} («Ajustes.MaximoDeLineas»): pártala en varias.");

        if (AplicacionDeNotaDeAjuste.Toca(carga) && await recaudo.SinConfigurarAsync(ct) is { } sinConfigurar) Bloquea(null, "receipts", sinConfigurar);

        var cuentaLibre = !permisosDelActor || await permisos.HasPermissionAsync(PermisoCuentaLibre, ct);
        bool? cualquierCuenta = null;
        var saldos = new Dictionary<int, SaldosEnRecaudo>();
        async Task<SaldosEnRecaudo> SaldosDe(int persona)
        {
            if (saldos.TryGetValue(persona, out var leidos)) return leidos;
            var publico = carga.Persona(persona).PublicId;
            leidos = publico == Guid.Empty ? new SaldosEnRecaudo(0m, [], []) : await recaudo.SaldosAsync(publico, ct);
            saldos[persona] = leidos;
            return leidos;
        }
        var aumentos = new Dictionary<int, AumentoDeSaldo>();
        async Task<bool> PuedeSubir(AumentoDeSaldo que, int lineaDeCredito)
        {
            if (!aumentos.TryGetValue(lineaDeCredito, out var permitidos))
            {
                var leido = await lector.LeerAsync(ParametrosDeCartera.Modulo, ParametrosDeCartera.AjustesAumentarSaldos, nota.ValueDate,
                    lineaDeCredito == 0 ? ParameterScopeKind.None : ParameterScopeKind.CreditLine, lineaDeCredito, ct);
                permitidos = leido.IsSuccess ? AumentosDeSaldo.Leer(leido.Value.Texto) : AumentoDeSaldo.Ninguno;
                aumentos[lineaDeCredito] = permitidos;
            }
            return permitidos.HasFlag(que);
        }
        var bajas = new Dictionary<int, BajaDeCuenta>();
        async Task<bool> PuedeBajar(BajaDeCuenta que, int lineaDeCredito)
        {
            if (!bajas.TryGetValue(lineaDeCredito, out var permitidas))
            {
                var leido = await lector.LeerAsync(ParametrosDeCartera.Modulo, ParametrosDeCartera.AjustesBajarCuentas, nota.ValueDate,
                    ParameterScopeKind.CreditLine, lineaDeCredito, ct);
                permitidas = leido.IsSuccess ? BajasDeCuenta.Leer(leido.Value.Texto) : BajaDeCuenta.Ninguna;
                bajas[lineaDeCredito] = permitidas;
            }
            return permitidas.HasFlag(que);
        }
        void NoSube(AdjustmentNoteLine l, AumentoDeSaldo que) => Bloquea(l.Ordinal, "operation",
            $"La nota no puede subir «{AumentosDeSaldo.Texto(que)}»: el parámetro «Ajustes.AumentarSaldos» no lo incluye.",
            ErroresDeAjustes.CodigoAumentoNoPermitido);

        foreach (var l in lineas)
        {
            var persona = carga.Persona(l.PersonId);
            if (persona.PublicId == Guid.Empty) Bloquea(l.Ordinal, "person", "La persona de la línea no existe.");
            if (!ContenidoDeLaNota.Admite(l.Kind, l.Operation))
            {
                Bloquea(l.Ordinal, "operation", $"«{ContenidoDeLaNota.NombreDeClase(l.Kind)}» no admite la operación «{l.Operation}».");
                continue;
            }
            if (l.Amount <= 0m) Bloquea(l.Ordinal, "amount", "El valor tiene que ser mayor que cero.");
            else if (decimal.Round(l.Amount, 2) != l.Amount) Bloquea(l.Ordinal, "amount", "El valor admite a lo sumo dos decimales.");

            switch (l.Kind)
            {
                case AdjustmentLineKind.Loan:
                    if (l.ProductPublicId is not { } credito || !carga.Creditos.TryGetValue(credito, out var c))
                        Bloquea(l.Ordinal, "product", "El crédito no existe.");
                    else if (c.DebtorPersonId != l.PersonId) Bloquea(l.Ordinal, "product", $"El crédito {c.Number} no es de {persona.Name}.");
                    break;
                case AdjustmentLineKind.Account:
                    if (l.ProductPublicId is not { } cuenta || !carga.Cuentas.TryGetValue(cuenta, out var a))
                        Bloquea(l.Ordinal, "product", "La cuenta no existe.");
                    else if (a.HolderPersonId != l.PersonId) Bloquea(l.Ordinal, "product", $"La cuenta {a.Number} no es de {persona.Name}.");
                    else if (l.Operation == AdjustmentOperation.Withdraw)
                    {
                        // 2026-12-10: bajar una cuenta, sólo si «Ajustes.BajarCuentas» lo deja para su línea; las reglas de aportes las aplica Captaciones.
                        var que = a.Nature == LineNature.Contribution ? BajaDeCuenta.Aportes : BajaDeCuenta.Ahorros;
                        if (!await PuedeBajar(que, a.CreditLineId))
                            Bloquea(l.Ordinal, "operation",
                                $"La nota no puede bajar la cuenta {a.Number}: el parámetro «Ajustes.BajarCuentas» no incluye «{BajasDeCuenta.Texto(que)}».",
                                IAjustesEnCuentas.CodigoNoPermitida);
                    }
                    else
                    {
                        var que = a.Nature == LineNature.Contribution ? AumentoDeSaldo.Aportes : AumentoDeSaldo.Ahorros;
                        if (!await PuedeSubir(que, a.CreditLineId)) NoSube(l, que);
                    }
                    break;
                case AdjustmentLineKind.Invoice:
                    if (string.IsNullOrWhiteSpace(l.ProductNumber)) Bloquea(l.Ordinal, "product", "Diga el número de la factura.");
                    break;
                case AdjustmentLineKind.MiscConcept:
                    if (l.MiscConceptId is not { } mc || !carga.Conceptos.TryGetValue(mc, out var concepto)) Bloquea(l.Ordinal, "concept", "El concepto no existe.");
                    else if (!concepto.IsActive) Bloquea(l.Ordinal, "concept", $"El concepto {concepto.Code} está inactivo.");
                    else if (!concepto.IsIncome) Bloquea(l.Ordinal, "concept", $"El concepto {concepto.Code} es de egreso: la nota abona sólo conceptos de ingreso.");
                    else if (concepto.IsAdvance)
                        Bloquea(l.Ordinal, "concept", $"El concepto {concepto.Code} es de anticipo: use la clase «Anticipo de concepto» con «Crear».");
                    break;
                case AdjustmentLineKind.CreditBalance:
                    if (l.Operation == AdjustmentOperation.Create && !await PuedeSubir(AumentoDeSaldo.SaldoAFavor, 0)) NoSube(l, AumentoDeSaldo.SaldoAFavor);
                    break;
                case AdjustmentLineKind.Advance:
                    if (l.MiscConceptId is not { } ma || !carga.Conceptos.TryGetValue(ma, out var anticipo)) Bloquea(l.Ordinal, "concept", "El concepto del anticipo no existe.");
                    else if (!anticipo.IsAdvance) Bloquea(l.Ordinal, "concept", $"El concepto {anticipo.Code} no es de anticipo.");
                    else if (l.Operation == AdjustmentOperation.Create && !await PuedeSubir(AumentoDeSaldo.Anticipos, 0)) NoSube(l, AumentoDeSaldo.Anticipos);
                    break;
                case AdjustmentLineKind.LedgerAccount:
                    if (l.AccountId is not { } id || !carga.CuentasContables.TryGetValue(id, out var cc))
                    {
                        Bloquea(l.Ordinal, "account", "La cuenta contable no existe.");
                        break;
                    }
                    // 2026-12-20: con «Ajustes.CualquierCuentaDelPlan» en «Sí» basta que sea de movimiento (y no borrada).
                    cualquierCuenta ??= await CuentaDeAjuste.CualquierCuentaDelPlanAsync(lector, nota.ValueDate, ct);
                    if (cc.IsDeleted)
                    {
                        Bloquea(l.Ordinal, "account", $"La cuenta {cc.Code} fue eliminada del plan de cuentas.");
                        break;
                    }
                    switch (CuentaDeAjuste.Rechazo(cc.IsActive, cc.IsMovement, cc.EnabledModules, cualquierCuenta.Value))
                    {
                        case RechazoDeCuentaDeAjuste.Inactiva:
                            Bloquea(l.Ordinal, "account", $"La cuenta {cc.Code} está inactiva.");
                            break;
                        case RechazoDeCuentaDeAjuste.NoDeMovimiento:
                            Bloquea(l.Ordinal, "account", $"La cuenta {cc.Code} no recibe movimiento: elija una auxiliar.");
                            break;
                        case RechazoDeCuentaDeAjuste.NoHabilitada:
                            Bloquea(l.Ordinal, "account", $"La cuenta {cc.Code} no está habilitada para «Ajustes de cartera» en el plan de cuentas.");
                            break;
                    }
                    if (!cuentaLibre && carga.Motivo?.ProposedAccountId != id)
                        Bloquea(l.Ordinal, "account", carga.Motivo?.ProposedAccountId is null
                            ? $"El motivo no propone cuenta: usar la cuenta {cc.Code} exige el permiso «Cuenta libre en notas de ajuste»."
                            : $"El motivo propone otra cuenta: usar la cuenta {cc.Code} exige el permiso «Cuenta libre en notas de ajuste».");
                    break;
            }
        }

        // Disponibles y pendientes, sumados por persona (una persona puede usar el mismo saldo en varias líneas).
        foreach (var grupo in lineas.GroupBy(l => l.PersonId))
        {
            var persona = carga.Persona(grupo.Key);
            var facturas = grupo.Where(l => l.Kind == AdjustmentLineKind.Invoice && !string.IsNullOrWhiteSpace(l.ProductNumber)).ToList();
            var usaSaldo = grupo.Where(l => l.Kind == AdjustmentLineKind.CreditBalance && l.Operation == AdjustmentOperation.Use).ToList();
            var usaAnticipo = grupo.Where(l => l.Kind == AdjustmentLineKind.Advance && l.Operation == AdjustmentOperation.Use && l.MiscConceptId is not null).ToList();
            if (facturas.Count + usaSaldo.Count + usaAnticipo.Count > 0)
            {
                var disponibles = await SaldosDe(grupo.Key);
                foreach (var f in facturas.GroupBy(l => l.ProductNumber!.Trim(), StringComparer.OrdinalIgnoreCase))
                {
                    var pendiente = disponibles.Invoices.FirstOrDefault(x => string.Equals(x.InvoiceNumber, f.Key, StringComparison.OrdinalIgnoreCase));
                    if (pendiente is null) Bloquea(f.First().Ordinal, "product", $"La factura {f.Key} no está pendiente para {persona.Name}.");
                    else if (f.Sum(l => l.Amount) > pendiente.Pending)
                        Bloquea(f.First().Ordinal, "amount", string.Create(Co, $"La factura {f.Key} tiene {pendiente.Pending:C0} pendientes y la nota abona {f.Sum(l => l.Amount):C0}."));
                }
                if (usaSaldo.Count > 0 && usaSaldo.Sum(l => l.Amount) > disponibles.CreditBalance)
                    Bloquea(usaSaldo[0].Ordinal, "amount",
                        string.Create(Co, $"{persona.Name} tiene {disponibles.CreditBalance:C0} de saldo a favor y la nota usa {usaSaldo.Sum(l => l.Amount):C0}."));
                foreach (var g in usaAnticipo.GroupBy(l => l.MiscConceptId!.Value))
                {
                    var concepto = carga.Conceptos.GetValueOrDefault(g.Key);
                    var disponible = concepto is null ? 0m : disponibles.Advances.Where(x => x.MiscConceptPublicId == concepto.PublicId).Sum(x => x.Balance);
                    if (g.Sum(l => l.Amount) > disponible)
                        Bloquea(g.First().Ordinal, "amount",
                            string.Create(Co, $"El anticipo de {concepto?.Name ?? "?"} de {persona.Name} tiene {disponible:C0} y la nota usa {g.Sum(l => l.Amount):C0}."));
                }
            }

            // Crear y usar el mismo saldo en una nota no tiene sentido y haría depender el resultado del orden: se rechaza.
            var saldoAFavor = grupo.Where(l => l.Kind == AdjustmentLineKind.CreditBalance).ToList();
            if (saldoAFavor.Any(l => l.Operation == AdjustmentOperation.Create) && saldoAFavor.Any(l => l.Operation == AdjustmentOperation.Use))
                Bloquea(saldoAFavor[0].Ordinal, "operation", $"{persona.Name}: la nota crea y usa saldo a favor a la vez; deje sólo la diferencia.");
            foreach (var g in grupo.Where(l => l.Kind == AdjustmentLineKind.Advance && l.MiscConceptId is not null).GroupBy(l => l.MiscConceptId))
                if (g.Any(l => l.Operation == AdjustmentOperation.Create) && g.Any(l => l.Operation == AdjustmentOperation.Use))
                    Bloquea(g.First().Ordinal, "operation", $"{persona.Name}: la nota crea y usa el mismo anticipo a la vez; deje sólo la diferencia.");
        }

        // ----------------------------------------------------------------------------------------------------- cuadre --
        // 2026-12-18 (pedido del dueño): con «Ajustes.CrucesEntrePersonas» en «Sí» basta que cuadre la nota; lo que no cuadra por persona sólo se avisa.
        var cruces = await lector.LeerComoAsync<bool>(ParametrosDeCartera.Modulo, ParametrosDeCartera.AjustesCrucesEntrePersonas, nota.ValueDate, ct: ct);
        var cruzar = cruces.IsSuccess && cruces.Value;
        var cuadres = new List<CuadreDePersonaDto>();
        foreach (var grupo in lineas.GroupBy(l => l.PersonId).OrderBy(g => g.Min(l => l.Ordinal)))
        {
            var persona = carga.Persona(grupo.Key);
            var debitos = grupo.Where(ContenidoDeLaNota.EsDebito).Sum(l => l.Amount);
            var creditos = grupo.Where(l => !ContenidoDeLaNota.EsDebito(l)).Sum(l => l.Amount);
            cuadres.Add(new CuadreDePersonaDto(persona.PublicId, persona.Document, persona.Name, debitos, creditos, debitos - creditos));
            if (debitos == creditos) continue;
            if (cruzar)
                Avisa(grupo.Min(l => l.Ordinal), "balance", string.Create(Co,
                    $"{persona.Name}: los débitos suman {debitos:C2} y los créditos {creditos:C2}; la diferencia de {Math.Abs(debitos - creditos):C2} cuadra con líneas de otras personas («Ajustes.CrucesEntrePersonas»)."));
            else
                Bloquea(grupo.Min(l => l.Ordinal), "balance", string.Create(Co,
                    $"{persona.Name}: los débitos suman {debitos:C2} y los créditos {creditos:C2}. Cada asociado cuadra en la nota: no se pasa valor entre asociados («Ajustes.CrucesEntrePersonas» en «No»)."),
                    ErroresDeAjustes.CodigoNoCuadra);
        }
        if (cruzar)
        {
            var debitosDeLaNota = lineas.Where(ContenidoDeLaNota.EsDebito).Sum(l => l.Amount);
            var creditosDeLaNota = lineas.Where(l => !ContenidoDeLaNota.EsDebito(l)).Sum(l => l.Amount);
            if (debitosDeLaNota != creditosDeLaNota)
                Bloquea(null, "balance", string.Create(Co,
                    $"La nota no cuadra: los débitos suman {debitosDeLaNota:C2} y los créditos {creditosDeLaNota:C2}."), ErroresDeAjustes.CodigoNoCuadra);
        }

        // ------------------------------------------------------------------------------------------------------ soporte --
        var totalDebitos = lineas.Where(ContenidoDeLaNota.EsDebito).Sum(l => l.Amount);
        var totalCreditos = lineas.Where(l => !ContenidoDeLaNota.EsDebito(l)).Sum(l => l.Amount);
        // 2026-12-08 (entrega D, D-D4): con «Ajustes.ExigeSoporte» en «No» el monto no lo exige y sólo se avisa; el motivo que lo exige, sí.
        var exigePorMonto = await SiNoAsync(ParametrosDeCartera.AjustesExigeSoporte, nota.ValueDate, porDefecto: true, ct);
        var soporteDesde = await DecimalAsync(ParametrosDeCartera.AjustesSoporteDesdeMonto, nota.ValueDate, ct) ?? 0m;
        if (nota.SupportAttachmentPublicId is null)
        {
            if (carga.Motivo?.RequiresSupport == true) Bloquea(null, "support", $"El motivo {carga.Motivo.Code} exige soporte: adjúntelo a la nota.");
            else if (exigePorMonto && totalCreditos >= soporteDesde)
                Bloquea(null, "support", string.Create(Co, $"Las notas desde {soporteDesde:C0} («Ajustes.SoporteDesdeMonto») llevan soporte: adjúntelo a la nota."));
            else if (lineas.Count > 0) Avisa(null, "support", "La nota va sin soporte adjunto.");
        }

        // ------------------------------------------------------------------------------------------- puente y comprobante --
        var conRecibo = lineas.Any(ContenidoDeLaNota.VaEnElRecibo);
        var conSaldo = lineas.Any(l => ContenidoDeLaNota.MueveSaldo(l.Kind));
        var conBajas = lineas.Any(ContenidoDeLaNota.EsBaja);
        var conContables = lineas.Any(l => l.Kind == AdjustmentLineKind.LedgerAccount);
        var conComprobante = ContenidoDeLaNota.LlevaComprobantePropio(lineas);
        if (carga.OficinaPublicId != Guid.Empty && (conRecibo || conSaldo || conBajas))
        {
            var puente = await comprobante.PuenteAsync(carga, ct);
            if ((conRecibo || conContables || conBajas && !conSaldo) && puente.FalloDelRecibo is { } r) Bloquea(null, "bridge", r.Message, r.Code);
            if (conSaldo && puente.FalloDelSaldo is { } s) Bloquea(null, "bridge", s.Message, s.Code);
            if (conSaldo && (conRecibo || conContables) && puente is { CuentaDelRecibo: { } a, CuentaDelSaldo: { } b } && a != b)
                Bloquea(null, "bridge", $"El puente de ajustes resuelve a {a} en el recibo y a {b} en el saldo a favor: en la matriz de Recaudo deben ser la misma cuenta.");
            // 2026-12-10: la baja de una cuenta la contabiliza Cartera contra «recaudo por aplicar» del recaudador «Adjustment»: tiene que ser la cuenta del
            // puente de ajustes, o el puente no queda en cero.
            if (conBajas)
            {
                var delPuente = puente.CuentaDelRecibo ?? puente.CuentaDelSaldo;
                foreach (var baja in await comprobante.PuenteDeLasBajasAsync(carga, ct))
                {
                    if (baja.Fallo is { } f) Bloquea(baja.Ordinal, "bridge", f.Message, f.Code);
                    else if (baja.Cuenta is null)
                        Bloquea(baja.Ordinal, "bridge", "La matriz de Cartera no dice la cuenta de «Recaudo por aplicar» del recaudador «Nota de ajuste»: créela con la "
                            + "cuenta del puente de ajustes.");
                    else if (delPuente is not null && baja.Cuenta != delPuente)
                        Bloquea(baja.Ordinal, "bridge", $"La baja de la cuenta va en Cartera contra {baja.Cuenta} («Recaudo por aplicar», recaudador «Nota de ajuste») y el "
                            + $"puente de ajustes es {delPuente}: en la matriz de Cartera deben ser la misma cuenta.");
                }
            }
        }

        IReadOnlyList<LineaDeComprobanteDto> vista = [];
        string? tipo = null;
        // 2026-12-08 (entrega D): con un solo comprobante, también una nota sin líneas contables lo necesita (sus recibos y saldos van en él).
        var unSolo = await UnSoloComprobanteAsync(lector, nota.ValueDate, ct);
        if (unSolo && !conComprobante && AplicacionDeNotaDeAjuste.Toca(carga))
        {
            tipo = await TipoDeComprobanteAsync(lector, nota.ValueDate, ct);
            if (tipo is null) Bloquea(null, "voucher", SinTipoDeComprobante().Message, CodigoSinTipoDeComprobante);
        }
        if (conComprobante && carga.OficinaPublicId != Guid.Empty)
        {
            tipo = await TipoDeComprobanteAsync(lector, nota.ValueDate, ct);
            if (tipo is null) Bloquea(null, "voucher", SinTipoDeComprobante().Message, CodigoSinTipoDeComprobante);
            else
            {
                var armado = await comprobante.ArmarAsync(carga, tipo, ct);
                if (armado.IsFailure) Bloquea(null, "voucher", armado.Error.Message, armado.Error.Code);
                else if (armado.Value is { } previsto)
                {
                    vista = previsto.Vista;
                    var validacion = await poster.ValidarAsync(previsto.Solicitud, ct);
                    foreach (var e in validacion.Errores)
                        Bloquea(OrdinalDe(previsto, e.LineNumber), Campo(e.Field), $"Comprobante: {e.Message}", e.Code);
                    foreach (var e in validacion.Avisos)
                        Avisa(OrdinalDe(previsto, e.LineNumber), Campo(e.Field), $"Comprobante: {e.Message}", e.Code);
                }
            }
        }

        // ----------------------------------------------------------------------------------------- saldos que deja --
        // 2026-12-09 (entrega E): avisos, nunca bloqueos, de saldos volteados o sobregirados; sólo al revisar (el envío y la aprobación sólo miran la huella).
        if (ensayar && lineas.Count > 0) problemas.AddRange(await saldosQueDeja.AvisosAsync(carga, ct));

        // ------------------------------------------------------------------------------------------------------ ensayo --
        var simulada = false;
        if (ensayar && problemas.All(p => !p.Blocking) && AplicacionDeNotaDeAjuste.Toca(carga))
        {
            var ensayo = await aplicacion.EnsayarAsync(nota.PublicId, tipo, unSolo, ct);
            if (ensayo is not null)
            {
                simulada = true;
                problemas.AddRange(ensayo.Problemas);
                // Con un solo comprobante, la vista es el comprobante entero que saldría (las líneas de la nota y las de sus recibos y saldos).
                if (ensayo.Comprobante is { Count: > 0 } completo) vista = completo;
            }
        }

        var recibos = AplicacionDeNotaDeAjuste.PersonasEnOrden(carga)
            .Select(p => (Persona: p, Partes: AplicacionDeNotaDeAjuste.PartesDelRecibo(carga, p.Id)))
            .Where(x => x.Partes.Count > 0)
            .Select(x => new ReciboPrevistoDto(x.Persona.PublicId, x.Persona.Name, x.Partes.Sum(p => p.Amount), x.Partes.Count))
            .ToList();
        var huella = ContenidoDeLaNota.Huella(nota, lineas);
        var bloquea = problemas.Any(p => p.Blocking);
        var revision = new RevisionDeLaNotaDto(!bloquea, problemas.OrderBy(p => p.Line ?? 0).ToList(), cuadres, recibos, vista, tipo, totalDebitos,
            totalCreditos, lineas.Count, bloquea ? null : huella, simulada);
        return new ResultadoDeRevision(revision, bloquea, huella);
    }

    /// <summary>El tipo de comprobante de las notas (<c>Ajustes.TipoDeComprobante</c>) a la fecha, en mayúsculas; nulo si no está puesto.</summary>
    public static async Task<string?> TipoDeComprobanteAsync(ILectorDeParametros lector, DateOnly fecha, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lector);
        var leido = await lector.LeerAsync(ParametrosDeCartera.Modulo, ParametrosDeCartera.AjustesTipoDeComprobante, fecha, ct: ct);
        return leido.IsSuccess && !string.IsNullOrWhiteSpace(leido.Value.Texto) ? leido.Value.Texto.Trim().ToUpperInvariant() : null;
    }

    private static int? OrdinalDe(ComprobantePrevisto previsto, int numeroDeLinea) =>
        numeroDeLinea >= 1 && numeroDeLinea <= previsto.Ordinales.Count ? previsto.Ordinales[numeroDeLinea - 1] : null;

    private static string Campo(string? campo) => string.IsNullOrWhiteSpace(campo) ? "voucher" : char.ToLowerInvariant(campo[0]) + campo[1..];

    private async Task<bool> SiNoAsync(string clave, DateOnly fecha, bool porDefecto, CancellationToken ct)
    {
        var leido = await lector.LeerComoAsync<bool>(ParametrosDeCartera.Modulo, clave, fecha, ct: ct);
        return leido.IsSuccess ? leido.Value : porDefecto;
    }

    /// <summary>¿La nota va en un solo comprobante a la fecha (<c>Ajustes.UnSoloComprobante</c>)? Sin el parámetro, no.</summary>
    public static async Task<bool> UnSoloComprobanteAsync(ILectorDeParametros lector, DateOnly fecha, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lector);
        var leido = await lector.LeerComoAsync<bool>(ParametrosDeCartera.Modulo, ParametrosDeCartera.AjustesUnSoloComprobante, fecha, ct: ct);
        return leido.IsSuccess && leido.Value;
    }

    private async Task<int?> EnteroAsync(string clave, DateOnly fecha, CancellationToken ct) =>
        await DecimalAsync(clave, fecha, ct) is { } d ? (int)d : null;

    private async Task<decimal?> DecimalAsync(string clave, DateOnly fecha, CancellationToken ct)
    {
        var leido = await lector.LeerAsync(ParametrosDeCartera.Modulo, clave, fecha, ct: ct);
        if (leido.IsFailure) return null;
        return leido.Value.Valor switch
        {
            decimal d => d,
            int i => i,
            long n => n,
            _ => decimal.TryParse(leido.Value.Texto, NumberStyles.Number, CultureInfo.InvariantCulture, out var x) ? x : null,
        };
    }
}
