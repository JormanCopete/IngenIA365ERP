using System.Net;
using System.Text.Json;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Contabilidad.FacturasDeServicios;
using IngenIA365ERP.Shared.Models.Personas;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Inventario;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>
/// Feature 039 (frente D): el cliente y la lógica de la pantalla de las facturas de servicios: la lectura del XML, los impuestos por línea, la cuenta en todas
/// las líneas, lo que se manda al guardar y la confirmación. Los datos son inventados.
/// </summary>
public sealed class FacturasDeServiciosTests : PruebaDelKit
{
    private static readonly Guid Proveedor = Guid.NewGuid(), Factura = Guid.NewGuid(), Centro = Guid.NewGuid();

    private readonly ServidorDeIntegracion _servidor = new();
    private readonly NotificacionesGrabadas _avisos = new() { Advertencias = [] };
    private readonly EstadoDeLaFacturaDeServicios _estado;
    private readonly FacturasDeServiciosClient _cliente;
    private string _estadoDelDocumento = "Draft";
    private bool _elArchivoFalla, _factura = true;
    private object[] _eventos = [];

    public FacturasDeServiciosTests() : base(Registrar)
    {
        var (http, auth) = _servidor.ConSesion();
        _cliente = new FacturasDeServiciosClient(http, auth);
        _servidor.Responder = Responder;
        _estado = new EstadoDeLaFacturaDeServicios(_cliente, http, _avisos, Services.GetRequiredService<NavigationManager>(), _ => Task.CompletedTask, () => { });
    }

    /// <summary>Los permisos del maestro: los botones se ven todos.</summary>
    private static void Registrar(IServiceCollection s)
    {
        var avisos = new NotificacionesGrabadas();
        var servidor = new ServidorDeIntegracion { Responder = _ => ServidorDeIntegracion.Json(HttpStatusCode.OK, new { isGlobalMasterAdmin = true, permissions = Array.Empty<string>() }) };
        var (http, auth) = servidor.ConSesion();
        s.AddSingleton<INotificationService>(avisos);
        s.AddSingleton(new PermisosDelUsuario(http, auth, new EstadoDeAutenticacionFalso { Claims = [("active_tenant_id", "coop-1")] }, avisos));
    }

    private HttpResponseMessage Responder(HttpRequestMessage r)
    {
        var ruta = r.RequestUri!.AbsolutePath;
        object cuerpo = ruta switch
        {
            _ when ruta.EndsWith("/setup") => new
            {
                today = "2026-03-15", accountingStarted = true, postsOnConfirm = true, vatTreatment = "AddedToExpense", roundingTolerance = 1m, missing = Array.Empty<string>(),
                withholdingConcepts = Array.Empty<object>(), defaultWithholdingConceptPublicId = (Guid?)null,
            },
            _ when ruta.EndsWith("/cost-centers") || ruta.EndsWith("/branches") => new { items = new[] { new { publicId = Centro, name = "Administración" } }, totalCount = 1 },
            _ when ruta.EndsWith("/prefill") => Prellenada(),
            _ when ruta.Contains("/supplier/") => new { publicId = Proveedor, isObligatedToInvoice = _factura, isSelfWithholder = false, defaults = new { account = new { code = "53153501", name = "Telefonía", requiresCostCenter = true }, costCenterPublicId = Centro } },
            _ when ruta.EndsWith("/preview-entry") => Asiento(),
            _ when ruta.EndsWith("/propose-withholdings") => new { withholdings = Array.Empty<object>(), notes = new[] { "El proveedor es autorretenedor: no se le practica retención en la fuente." } },
            _ when ruta.EndsWith("/source-file") => 2,
            _ when ruta.EndsWith("/confirm") => Confirmada(),
            _ when ruta.EndsWith("/radian-events/emit") => new { events = new[] { new { eventCode = 30, electronicDocumentPublicId = Guid.NewGuid(), status = 0 } } },
            _ when ruta.EndsWith("/suggest-accounts") => new[] { new { index = 0, account = new { code = "53153501", name = "Telefonía", requiresCostCenter = true }, costCenterPublicId = Centro } },
            _ when r.Method == HttpMethod.Get => Detalle(),
            _ => new { publicId = Factura, entry = Asiento() },
        };
        if (ruta.EndsWith("/source-file") && _elArchivoFalla)
            return ServidorDeIntegracion.Json(HttpStatusCode.UnprocessableEntity, new { error = new { code = "Attachments.Busy", message = "El almacén no responde." } });
        return ServidorDeIntegracion.Json(r.Method == HttpMethod.Post && ruta == FacturasDeServiciosClient.Ruta ? HttpStatusCode.Created : HttpStatusCode.OK, cuerpo);
    }

    private object Confirmada()
    {
        _estadoDelDocumento = "Confirmed";
        return new { publicId = Factura, displayNumber = "TEL1001", voucherPublicId = Guid.NewGuid(), voucher = "CG-1", posted = true, notices = Array.Empty<string>() };
    }

    private static object Asiento() => new
    {
        subtotal = 1_221.05m, taxTotal = 280.84m, total = 1_501.89m, roundingDifference = 0m, withholdingTotal = 0m, amountDue = 1_501.89m, totalDebit = 1_501.89m, totalCredit = 1_501.89m,
        postsOnConfirm = true, lines = Array.Empty<object>(), issues = Array.Empty<object>(), canConfirm = true,
    };

    private static object Prellenada() => new
    {
        input = new
        {
            kind = 1, source = 2, supplierPublicId = Proveedor, prefix = "TEL", number = "1001", cufe = new string('A', 96), issueDate = "2026-03-10", postingDate = "2026-03-10", dueDate = "2026-03-14",
            isCredit = true, supplierIsSelfWithholder = true, description = "Datos", groupEntryLines = false, headerDiscount = 0m, headerCharge = 0m, prepaid = 0m, total = 1_501.89m,
            lines = new[]
            {
                new
                {
                    description = "Datos", quantity = 1m, unitPrice = 1_221.05m, discount = 0m, netAmount = 1_221.05m, accountCode = "53153501", costCenterPublicId = Centro,
                    taxes = new[] { new { dianTaxCode = "01", rate = 0.19m, amount = 232m }, new { dianTaxCode = "04", rate = 0.04m, amount = 48.84m } },
                },
            },
            withholdings = Array.Empty<object>(),
        },
        supplier = new
        {
            publicId = Proveedor, taxId = "900000101", checkDigit = "1", name = "Telefonía de Muestra S.A.S.", isCompany = true, isSelfWithholder = true, isLargeContributor = false,
            isVatWithholdingAgent = false, isSimpleTaxRegime = false, chargesVat = true,
        },
        accounts = new[] { new { code = "53153501", name = "Telefonía", requiresCostCenter = true } },
        warnings = Array.Empty<string>(), alreadyRegistered = (string?)null, hasPdf = true,
    };

    private object Detalle() => new
    {
        publicId = Factura, kind = "Invoice", status = _estadoDelDocumento, source = "Xml", supplierPublicId = Proveedor, supplierTaxId = "900000101", supplierName = "Telefonía de Muestra S.A.S.",
        prefix = "TEL", number = "1001", displayNumber = "TEL1001", issueDate = "2026-03-10", postingDate = "2026-03-10", dueDate = "2026-03-14", isCredit = true, description = "Datos",
        declaredTotal = 1_501.89m, total = 1_501.89m, registeredBy = "contabilidad@demo.test",
        lines = new[]
        {
            new
            {
                lineNumber = 1, description = "Datos", quantity = 1m, unitPrice = 1_221.05m, discount = 0m, netAmount = 1_221.05m, account = new { code = "53153501", name = "Telefonía", requiresCostCenter = true },
                costCenterPublicId = Centro, taxes = new[] { new { dianTaxCode = "01", name = "IVA", rate = 0.19m, @base = 1_221.05m, amount = 232m, treatment = "AddedToExpense" } },
            },
        },
        notes = Array.Empty<object>(), withholdings = Array.Empty<object>(), radianEvents = _eventos,
    };

    private async Task LeerAsync() => await _estado.LeerAsync("factura.zip", new MemoryStream([1, 2, 3]));

    private JsonElement Cuerpo(string metodo) => JsonDocument.Parse(_servidor.Vistas.Last(v => v.Metodo == metodo && v.Ruta.StartsWith(FacturasDeServiciosClient.Ruta) && v.Clave is not null && v.Cuerpo is not null).Cuerpo!).RootElement;

    [Fact]
    public void La_lista_manda_solo_los_filtros_puestos() =>
        FacturasDeServiciosClient.RutaDeLaLista(new FiltroDeFacturasDeServicios(" TEL ", "Confirmed", 1, new DateOnly(2026, 3, 1), null, true, 2, 25))
            .Should().Be("/api/accounting/service-invoices?text=TEL&status=Confirmed&kind=1&from=2026-03-01&onlyUnposted=true&page=2&pageSize=25");

    [Fact]
    public async Task Leer_el_xml_trae_proveedor_lineas_impuestos_y_cuentas_sin_guardar_nada()
    {
        await _estado.AbrirAsync(null);

        await LeerAsync();

        _estado.Proveedor!.PublicId.Should().Be(Proveedor);
        _estado.Autorretenedor.Should().BeTrue();
        (_estado.Numero, _estado.Vence, _estado.ACredito, _estado.Total).Should().Be(("1001", new DateOnly(2026, 3, 14), true, 1_501.89m));
        var l = _estado.Lineas.Should().ContainSingle().Which;
        (l.Cuenta!.Code, l.CentroPublicId, l.IvaPorcentaje, l.IvaValor, l.ConsumoValor).Should().Be(("53153501", Centro, 19m, 232m, 48.84m));
        _estado.NotasDeRetencion.Should().ContainSingle().Which.Should().Contain("autorretenedor");
        _servidor.Vistas.Should().OnlyContain(v => v.Clave == null, "leer y proponer no guardan");
        _servidor.Vistas.Should().OnlyContain(v => v.Authorization == null);
    }

    [Fact]
    public async Task Guardar_manda_la_factura_y_despues_su_archivo_y_confirmar_no_guarda_otra_vez()
    {
        await _estado.AbrirAsync(null);
        await LeerAsync();

        (await _estado.GuardarAsync()).Should().BeTrue();

        var enviada = Cuerpo("POST");
        enviada.GetProperty("source").GetInt32().Should().Be(2);
        enviada.GetProperty("lines")[0].GetProperty("taxes")[0].GetProperty("rate").GetDecimal().Should().Be(0.19m);
        _servidor.Vistas.Should().ContainSingle(v => v.Ruta.EndsWith("/source-file"));
        _estado.Archivo.Should().BeNull("ya quedó como soporte");
        _estado.HayCambios.Should().BeFalse();
        _servidor.Vistas.Clear();

        await _estado.ConfirmarAsync();

        _servidor.Vistas.Where(v => v.Clave is not null).Should().ContainSingle().Which.Ruta.Should().EndWith("/confirm");
        _estado.Confirmada.Should().BeTrue();
        _estado.Editable.Should().BeFalse();
    }

    [Fact]
    public async Task Si_el_archivo_no_sube_el_borrador_queda_y_el_archivo_se_reintenta_al_guardar()
    {
        _elArchivoFalla = true;
        await _estado.AbrirAsync(null);
        await LeerAsync();

        (await _estado.GuardarAsync()).Should().BeTrue();
        _estado.Archivo.Should().NotBeNull();
        _avisos.Advertencias.Should().Contain(a => a.Contains("no se pudo dejar como soporte"));

        _elArchivoFalla = false;
        (await _estado.GuardarAsync()).Should().BeTrue();
        _estado.Archivo.Should().BeNull();
    }

    [Fact]
    public async Task Sin_proveedor_o_sin_descripcion_no_se_manda_nada()
    {
        await _estado.AbrirAsync(null);
        await _estado.AgregarLinea();
        _servidor.Vistas.Clear();

        (await _estado.GuardarAsync()).Should().BeFalse();
        await _estado.CambiarProveedorAsync(new() { PublicId = Proveedor, FullName = "Telefonía de Muestra S.A.S." });
        _estado.Numero = "5";
        (await _estado.GuardarAsync()).Should().BeFalse();

        _servidor.Vistas.Should().OnlyContain(v => v.Metodo == "GET", "sólo se consultó al proveedor");
        _avisos.Advertencias.Should().Contain("Elija el proveedor.").And.Contain("Escriba la descripción de la línea 1.");
    }

    [Fact]
    public async Task Con_un_valor_escrito_que_no_se_entendio_no_se_guarda_ni_se_confirma()
    {
        await _estado.AbrirAsync(null);
        await LeerAsync();
        _estado.FaltaCorregir = () => Task.FromResult(true);

        (await _estado.GuardarAsync()).Should().BeFalse();
        await _estado.ConfirmarAsync();

        _servidor.Vistas.Should().NotContain(v => v.Clave != null, "guardaría el valor anterior");
    }

    [Fact]
    public async Task La_misma_cuenta_pasa_a_todas_las_lineas_con_su_centro()
    {
        await _estado.AbrirAsync(null);
        await LeerAsync();
        _estado.Lineas.Add(new LineaDeServicioEnPantalla { Descripcion = "Voz" });

        await _estado.UsarLaMismaCuentaAsync();

        _estado.Lineas.Should().OnlyContain(l => l.Cuenta!.Code == "53153501" && l.CentroPublicId == Centro);
    }

    [Fact]
    public async Task La_nota_credito_parte_de_la_factura_sin_su_numero()
    {
        _estadoDelDocumento = "Confirmed";
        await _estado.AbrirAsync(null, Factura);

        var p = _estado.Pedido();

        (p.Kind, p.CorrectsPublicId, p.Number, p.SupplierPublicId).Should().Be((ClasesDeFacturaDeServicios.NotaCredito, Factura, null, Proveedor));
        p.Lines.Should().ContainSingle();
        _estado.Editable.Should().BeTrue();
    }

    [Theory]
    [InlineData(true, ClasesDeFacturaDeServicios.Factura)]
    [InlineData(false, ClasesDeFacturaDeServicios.DocumentoSoporte)]
    public async Task La_ficha_del_proveedor_decide_si_va_su_factura_o_un_documento_soporte(bool factura, int clase)
    {
        _factura = factura;
        await _estado.AbrirAsync(null);
        (_estado.Numero, _estado.DescuentoDeCabecera) = ("5", 1_000m);

        await _estado.CambiarProveedorAsync(new() { PublicId = Proveedor, FullName = "Persona de Muestra" });

        _estado.Clase.Should().Be(clase);
        (_estado.Numero, _estado.DescuentoDeCabecera).Should().Be(factura ? ("5", 1_000m) : ((string?)null, (decimal?)null), "el documento soporte lo numera la resolución y no lleva cabecera");
    }

    [Fact]
    public async Task El_documento_soporte_semanal_manda_el_dia_de_cada_linea()
    {
        _factura = false;
        await _estado.AbrirAsync(null);
        await _estado.CambiarProveedorAsync(new() { PublicId = Proveedor, FullName = "Persona de Muestra" });
        await _estado.AgregarLinea();
        (_estado.Semanal, _estado.Lineas[0].Descripcion, _estado.Lineas[0].Dia) = (true, "Aseo", new DateOnly(2026, 3, 9));

        var p = _estado.Pedido();

        (p.Kind, p.IsWeekly, p.Lines[0].ServiceDate).Should().Be((ClasesDeFacturaDeServicios.DocumentoSoporte, true, new DateOnly(2026, 3, 9)));
    }

    [Fact]
    public void Cambiar_el_precio_recalcula_el_impuesto_y_el_valor_corregido_se_respeta()
    {
        var l = new LineaDeServicioEnPantalla();
        l.CambiarPrecio(100_000m);
        l.CambiarPorcentaje(LineaDeServicioEnPantalla.Iva, 19m);
        l.IvaValor.Should().Be(19_000m);

        l.CambiarCantidad(2m);
        (l.Valor, l.IvaValor).Should().Be((200_000m, 38_000m));

        l.CambiarImpuesto(LineaDeServicioEnPantalla.Iva, 38_001m);
        l.Pedido().Taxes.Should().ContainSingle().Which.Should().Be(new ImpuestoDeServicioRequest("01", 0.19m, 38_001m, null, null));

        l.CambiarPorcentaje(LineaDeServicioEnPantalla.Iva, null);
        l.Pedido().Taxes.Should().BeEmpty();
    }

    [Fact]
    public async Task Las_lineas_se_dibujan_con_su_cuenta_y_sus_impuestos()
    {
        // Confirmada: sin los buscadores, que piden sus propios servicios.
        _estadoDelDocumento = "Confirmed";
        await _estado.AbrirAsync(Factura);

        var cut = Render<LineasDeLaFacturaDeServicios>(p => p.Add(x => x.Estado, _estado));

        var fila = cut.Find("tbody tr[data-linea]").TextContent;
        fila.Should().Contain("Datos").And.Contain("53153501 - Telefonía").And.Contain("232");
    }

    [Fact]
    public async Task Los_eventos_radian_se_dibujan_se_emiten_y_se_anotan_por_fuera()
    {
        _estadoDelDocumento = "Confirmed";
        _eventos = [new { eventCode = 32, status = 0 }, new { eventCode = 30, status = 3, electronicDocumentPublicId = Guid.NewGuid() }];
        await _estado.AbrirAsync(Factura);

        var cut = Render<EventosDelServicio>(p => p.Add(x => x.Estado, _estado));
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Emitir acuse y recibo").And.Contain("Registrar que se emitió por fuera"));
        cut.Markup.Should().Contain("Acuse de recibo (030)").And.Contain("Recibo del servicio (032)").And.Contain("Rechazado");
        _estado.Radian.PorEmitir.Should().Equal(30, 32);

        await _estado.Radian.EmitirAsync();
        var emitido = _servidor.Vistas.Single(v => v.Ruta.EndsWith("/radian-events/emit"));
        emitido.Clave.Should().NotBeNull();
        emitido.Cuerpo.Should().Contain("[30,32]");

        _estado.Radian.Abrir(_estado.Doc!.RadianEvents[0]);
        _estado.Radian.Fecha.Should().Be(new DateOnly(2026, 3, 15), "hoy, según el servidor");
        _estado.Radian.Cude = " ";
        await _estado.Radian.RegistrarAsync();
        var anotado = JsonDocument.Parse(_servidor.Vistas.Single(v => v.Ruta.EndsWith("/radian-events")).Cuerpo!).RootElement;
        (anotado.GetProperty("eventCode").GetInt32(), anotado.GetProperty("cude").ValueKind).Should().Be((32, JsonValueKind.Null));
        _estado.Radian.Mostrar.Should().BeFalse();
    }

    [Fact]
    public async Task Un_evento_en_camino_no_se_vuelve_a_pedir_ni_se_anota_por_fuera()
    {
        _estadoDelDocumento = "Confirmed";
        _eventos = [new { eventCode = 30, status = 0, electronicDocumentPublicId = Guid.NewGuid() }];
        await _estado.AbrirAsync(Factura);

        _estado.Radian.PorEmitir.Should().BeEmpty();
        _estado.Radian.SeRegistra(_estado.Doc!.RadianEvents[0]).Should().BeFalse();
        _estado.Doc.RadianEvents[0].Estado.Should().Be("Enviado, sin respuesta");
    }

    [Fact]
    public async Task Los_valores_del_proveedor_se_guardan_y_llenan_las_lineas_sin_cuenta()
    {
        await _estado.AbrirAsync(null);
        await _estado.CambiarProveedorAsync(new() { PublicId = Proveedor, FullName = "Telefonía de Muestra S.A.S." });
        await _estado.AgregarLinea();
        _estado.Lineas[0].Descripcion = "Datos";

        await _estado.Valores.AbrirAsync();
        (_estado.Valores.Mostrar, _estado.Valores.Cuenta!.Code, _estado.Valores.Centro).Should().Be((true, "53153501", Centro));
        await _estado.Valores.GuardarAsync();

        var enviado = _servidor.Vistas.Single(v => v.Metodo == "PUT");
        enviado.Ruta.Should().EndWith($"/supplier/{Proveedor}/defaults");
        enviado.Clave.Should().NotBeNull();
        enviado.Cuerpo.Should().Contain("53153501");
        (_estado.Lineas[0].Cuenta!.Code, _estado.Lineas[0].CentroPublicId, _estado.Valores.Mostrar).Should().Be(("53153501", Centro, false));
    }

    [Fact]
    public void Los_datos_del_xml_llenan_la_persona_nueva_y_lo_que_no_cabe_se_recorta()
    {
        var m = PersonaFormularioModelo.Nuevo("900000101");
        new DatosInicialesDePersona
        {
            DigitoDeVerificacion = "7", Nombre = "Telefonía de Muestra S.A.S.", EsJuridica = true, Direccion = new string('x', 200), ResponsableDeIva = true, Autorretenedor = true, ObligadoAFacturar = true,
        }.AplicarA(m);

        (m.TaxId, m.TaxIdCheckDigit, m.BusinessName, m.EsJuridica).Should().Be(("900000101", "7", "Telefonía de Muestra S.A.S.", true));
        m.Address.Should().HaveLength(120);
        (m.IsSelfWithholder, m.IsVatResponsible, m.IsObligatedToInvoice, m.IsLargeContributor).Should().Be((true, true, true, false));
        DocumentoDePersonaEnElCliente.EsNit(m.IdType).Should().BeTrue();
    }
}
