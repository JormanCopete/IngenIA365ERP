namespace IngenIA365ERP.Application.Identity.Profile.Preferencias;

/// <summary>
/// Preferencias de interfaz del usuario autenticado, ya resueltas para la
/// cooperativa activa: las de apariencia salen del ámbito global y las de
/// navegación del ámbito de esa cooperativa.
/// </summary>
/// <param name="Tema">claro | oscuro. <c>null</c> = seguir al sistema operativo.</param>
/// <param name="Densidad">comoda | compacta.</param>
/// <param name="Escala">normal | grande | muy-grande.</param>
/// <param name="Contraste">normal | alto.</param>
/// <param name="PaginaInicio">Ruta a la que entrar tras iniciar sesión.</param>
/// <param name="Favoritos">Rutas marcadas por el usuario, en su orden.</param>
/// <param name="Accesos">2026-11-10: los accesos directos del tablero, en su orden (vacío si no hay).</param>
/// <param name="EnterAvanza">Feature 022 (T031): si Enter pasa al siguiente campo. Sin fila guardada, encendido (Q3).</param>
/// <param name="TamanoTextoEstadoDeCuenta">2026-11-16: pequeno | normal | grande en el estado de cuenta y el detalle de la caja.</param>
/// <param name="DecimalesEstadoDeCuenta">2026-11-16: si los valores del estado de cuenta llevan centavos.</param>
/// <param name="ColumnasHojaEstadoDeCuenta">2026-12-17: las columnas del PDF y del Word del estado de cuenta (vacío = las de por defecto).</param>
/// <param name="HojaEstadoDeCuenta">2026-12-17: vertical | horizontal, la hoja del PDF y del Word del estado de cuenta.</param>
/// <param name="BalanceDePruebaPresentacion">2026-11-29: debito-credito | naturaleza, cómo muestra los saldos el balance de prueba.</param>
/// <param name="LibroAuxiliarTamanoDeLetra">2026-12-21: pequena | normal | grande | muy-grande, la letra de las tablas del libro auxiliar.</param>
/// <param name="VistaDelComprobante">2026-12-21: columnas, detalle y tamaños de la ventana del comprobante contable.</param>
/// <param name="PresentacionContable">2026-12-21: unidad, acumulado y comparación de los informes contables.</param>
/// <param name="ImpresionReciboCaja">2026-11-23: preguntar | tirilla | carta, cómo imprime la caja el recibo al confirmarlo.</param>
/// <param name="VentanasNuevas">Feature 036 (T400): las ventanas que este usuario ve con la versión nueva en esta cooperativa (códigos de
/// <c>Domain.Platform.VentanasNuevas</c>). Campo nuevo: un cliente viejo lo ignora y su ausencia vale «ninguna».</param>
public sealed record PreferenciasUsuarioDto(
    string? Tema,
    string? Densidad,
    string? Escala,
    string? Contraste,
    string? PaginaInicio,
    IReadOnlyList<string> Favoritos,
    bool EnterAvanza = true,
    IReadOnlyList<AccesoDirectoDto>? Accesos = null,
    IReadOnlyList<string>? ColumnasEstadoDeCuenta = null,
    IReadOnlyList<string>? ColumnasLibroAuxiliar = null,
    bool LibroAuxiliarSoloMovimiento = false,
    string TamanoTextoEstadoDeCuenta = "normal",
    bool DecimalesEstadoDeCuenta = false,
    IReadOnlyList<string>? ColumnasHojaEstadoDeCuenta = null,
    string HojaEstadoDeCuenta = "vertical",
    string ImpresionReciboCaja = "preguntar",
    string BalanceDePruebaPresentacion = "debito-credito",
    IReadOnlyList<string>? ColumnasComprobantes = null,
    IReadOnlyList<string>? VentanasNuevas = null,
    IReadOnlyList<VistaGuardadaDto>? VistasAuxiliarPorUsuario = null,
    bool LibroAuxiliarMovimientosPorCuenta = false,
    string LibroAuxiliarTamanoDeLetra = "normal",
    VistaDelComprobanteDto? VistaDelComprobante = null,
    PresentacionContableDto? PresentacionContable = null);

/// <summary>2026-12-21: cómo lee el usuario los informes contables (valores de <c>UnidadDeInforme</c> y <c>ComparacionDeInforme</c>).</summary>
public sealed record PresentacionContableDto(string Unidad, bool Acumulado, string Comparar, string CompararEstados);

/// <summary>2026-12-21: cómo ve el usuario la ventana del comprobante contable. Sin columnas = automático.</summary>
public sealed record VistaDelComprobanteDto(IReadOnlyList<string> Columnas, string Detalle, string AnchoDeCampos, string TamanoDeLetra, string TamanoDeBotones);

/// <summary>Feature 037: una vista guardada de un informe: su nombre y los filtros y agrupamientos en forma de dirección (sin fechas).</summary>
public sealed record VistaGuardadaDto(string Nombre, string Consulta);

/// <summary>Un acceso directo del tablero: la ruta de la opción y, si el usuario los eligió, su nombre, ícono y color.</summary>
public sealed record AccesoDirectoDto(string Ruta, string? Nombre = null, string? Icono = null, string? Color = null);
