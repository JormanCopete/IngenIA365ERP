using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 012, T001 y T018 (decisiones-transversales T10, T47, T6, §2.18), FR-083: todo trabajo de fondo
/// que opera sobre datos de una cooperativa lo hace por <c>IEjecutorEnCooperativa</c> —que resuelve
/// la cooperativa, su base y el actor «Proceso de integración»— y escribe sólo por comandos: nunca
/// llama a <c>SaveChangesAsync</c> por su cuenta. Sin eso la auditoría del proceso cae en la base
/// global o sin actor.
///
/// <para>
/// Tres reglas (T018): (1) todo tipo que herede <c>BackgroundService</c> en <c>src/</c> está declarado,
/// o en <see cref="TrabajosDeFondo"/> o en <see cref="ExcepcionesSinCooperativa"/> con su motivo —uno
/// nuevo obliga a decidir—; (2) el que depende de <c>ISender</c>, <c>ITenantDirectory</c> o
/// <c>IApplicationDbContext</c> recibe <c>IEjecutorEnCooperativa</c> y no guarda por su cuenta salvo que
/// esté en <see cref="GuardanPorSuCuenta"/> con su motivo; (3) <c>AddHostedService</c> sólo aparece en
/// <c>API/Program.cs</c> (el DbMigrator no arranca trabajos), salvo el registro de las excepciones
/// existentes. La fase 16 (US7, T448) endurece la regla de guardado para los despachadores de I2.
/// </para>
/// </summary>
public class NingunTrabajoDeFondoOperaSinCooperativa
{
    /// <summary>Trabajos de fondo que operan por cooperativa, como ruta relativa a la raíz.</summary>
    private static readonly string[] TrabajosDeFondo =
    [
        Path.Combine("src", "Presentation", "IngenIA365ERP.API", "Integration", "ProgramadorDeTareas.cs"),
        // Feature 012, I2 (T527, T448): el despachador de mensajes.
        Path.Combine("src", "Presentation", "IngenIA365ERP.API", "Integration", "DespachadorDeMensajes.cs"),
        Path.Combine("src", "Infrastructure", "IngenIA365ERP.Audit", "Services", "AuditOutboxForwarder.cs"),
        Path.Combine("src", "Infrastructure", "IngenIA365ERP.Storage", "Services", "NotificationEmailDispatcher.cs"),
        // Feature 012, I4 (T731, T672): el procesador de documentos electrónicos. Pasa por IEjecutorEnCooperativa, escribe sólo con
        // EmitElectronicDocumentCommand y lo arranca sólo API/Program.cs (Procesador_de_documentos_electronicos_arranca_solo_desde_Program).
        Path.Combine("src", "Infrastructure", "IngenIA365ERP.ElectronicInvoicing", "Processor", "ProcesadorDeDocumentosElectronicos.cs"),
        // Feature 010 (US6): la cola de la nómina electrónica; escribe sólo con ProcessElectronicPayrollCommand.
        Path.Combine("src", "Infrastructure", "IngenIA365ERP.ElectronicInvoicing", "Processor", "ProcesadorDeNominaElectronica.cs"),
        // Feature 013 (T0226, T0144): el procesador de Cartera; su pasada (PasadaDeCartera) corre todo por IEjecutorEnCooperativa.
        Path.Combine("src", "Presentation", "IngenIA365ERP.API", "Integration", "ProcesadorDeCartera.cs"),
        // Feature 033, I2 (T020): el barrido de las transacciones entrantes; lee y procesa cada una por IEjecutorEnCooperativa con
        // ProcessInboundTransactionCommand.
        Path.Combine("src", "Presentation", "IngenIA365ERP.API", "Integration", "BarridoDeEntradas.cs"),
    ];

    [Fact]
    public void Procesador_de_documentos_electronicos_arranca_solo_desde_Program()
    {
        // T672 (SC-014, T47): AddElectronicInvoicing registra el procesador como singleton y nada más; el AddHostedService que lo arranca
        // está en API/Program.cs y en ningún otro archivo (el DbMigrator, en particular, nunca lo arranca).
        var root = RepoPath.FindRepoRoot();
        var arranque = new Regex(@"\bAddHostedService\b[^;]*\bProcesadorDeDocumentosElectronicos\b", RegexOptions.Compiled | RegexOptions.Singleline);
        var arrancan = RepoPath.ProductionCSharpFiles()
            .Where(f => arranque.IsMatch(FuenteSinComentarios.Leer(f)))
            .Select(f => Path.GetRelativePath(root, f))
            .ToList();

        Assert.True(arrancan.Count == 1 && string.Equals(arrancan[0], ProgramDeLaApi, StringComparison.OrdinalIgnoreCase),
            "ProcesadorDeDocumentosElectronicos se arranca sólo con AddHostedService en API/Program.cs (T47, T749). Lo arrancan:\n  "
            + string.Join("\n  ", arrancan));

        var procesador = FuenteSinComentarios.Leer(Path.Combine(root, "src", "Infrastructure", "IngenIA365ERP.ElectronicInvoicing", "Processor",
            "ProcesadorDeDocumentosElectronicos.cs"));
        Assert.Contains("IEjecutorEnCooperativa", procesador);
        Assert.Contains("EmitElectronicDocumentCommand", procesador);
    }

    /// <summary>
    /// Feature 013, US4 (T0480; T5, C59): el procesador de Cartera se arranca sólo desde <c>API/Program.cs</c> (el DbMigrator nunca lo
    /// arranca), su pasada corre cada cooperativa por <c>IEjecutorEnCooperativa</c> y el ciclo diario escribe sólo dentro de la tanda (la
    /// guarda de arriba lo exige del procesador; ésta, de la pasada que llama).
    /// </summary>
    [Fact]
    public void Procesador_de_Cartera_arranca_solo_desde_Program_y_su_pasada_va_por_el_ejecutor()
    {
        var root = RepoPath.FindRepoRoot();
        var arranque = new Regex(@"\bAddHostedService\b[^;]*\bProcesadorDeCartera\b", RegexOptions.Compiled | RegexOptions.Singleline);
        var arrancan = RepoPath.ProductionCSharpFiles()
            .Where(f => arranque.IsMatch(FuenteSinComentarios.Leer(f)))
            .Select(f => Path.GetRelativePath(root, f))
            .ToList();
        Assert.True(arrancan.Count == 1 && string.Equals(arrancan[0], ProgramDeLaApi, StringComparison.OrdinalIgnoreCase),
            "ProcesadorDeCartera se arranca sólo con AddHostedService en API/Program.cs (T5). Lo arrancan:\n  " + string.Join("\n  ", arrancan));

        var pasada = FuenteSinComentarios.Leer(Path.Combine(root, "src", "Core", "IngenIA365ERP.Application", "Lending", "Processes", "PasadaDeCartera.cs"));
        Assert.Contains("IEjecutorEnCooperativa", pasada);
        Assert.Contains("ConductorDeCorridasDeCartera", pasada);
        Assert.DoesNotContain("SaveChangesAsync", pasada);
    }

    /// <summary>
    /// Servicios alojados existentes que no operan por cooperativa, por nombre de tipo y con su motivo.
    /// Pueden heredar <c>BackgroundService</c> sin el ejecutor y registrarse fuera de <c>Program.cs</c>.
    /// </summary>
    private static readonly Dictionary<string, string> ExcepcionesSinCooperativa = new(StringComparer.Ordinal)
    {
        // Crea los índices de las colecciones de auditoría en Mongo al arrancar: no toca ninguna base
        // transaccional ni tiene actor; lo registra el propio módulo de auditoría (AddAuditServices).
        ["AuditIndexBootstrap"] = "índices de Mongo al arrancar; sin base de cooperativa",
        // Feature 023 (research R5): la mensajería. Los consumidores no tocan ninguna base: entregan cada aviso a ConsumoDeAvisos
        // (Application), que corre el manejador dentro de IEjecutorEnCooperativa con la cooperativa del aviso; el conector sólo abre la
        // conexión con el broker y el avisador sólo publica la cooperativa que guardó mensajes.
        ["ConsumidorEnProceso"] = "entrega el aviso a ConsumoDeAvisos, que usa el ejecutor por cooperativa",
        ["ConsumidorRabbitMq"] = "entrega el aviso a ConsumoDeAvisos, que usa el ejecutor por cooperativa",
        ["ConectorRabbitMq"] = "sólo abre la conexión con el broker; sin base",
        ["AvisadorDeIntegracion"] = "sólo publica avisos en la cola; sin base",
        // Migra la base administrativa y cada base de cooperativa con AutoMigrate y levanta
        // DatabaseReadiness: es la condición previa de todo trabajo por cooperativa, no uno de ellos.
        ["DatabaseInitializerHostedService"] = "migraciones al arrancar; precede a toda cooperativa",
        // Vence invitaciones en la base administrativa (AdminDbContext), que es una sola y vive fuera
        // de toda cooperativa (Principio IV).
        ["InvitationExpiryJob"] = "base administrativa, no de cooperativa",
        // Limpia tokens de restablecimiento de contraseña de la identidad central (AdminDbContext).
        ["PasswordResetTokenCleanupJob"] = "base administrativa, no de cooperativa",
        // Precalentamiento del pod (compila modelos y planes de consulta antes de pasar a ready): sólo LEE, con
        // consultas de forma conocida por un Id inexistente. No escribe, no audita y no tiene actor; abre la base de
        // la primera cooperativa activa únicamente para ejercitar el modelo de EF y el pool de conexiones.
        ["PrecalentamientoDeLaApi"] = "precalentamiento de sólo lectura; no opera datos de ninguna cooperativa",
    };

    /// <summary>
    /// Trabajos por cooperativa que todavía guardan con <c>SaveChangesAsync</c> propio, con su motivo.
    /// </summary>
    private static readonly Dictionary<string, string> GuardanPorSuCuenta = new(StringComparer.Ordinal)
    {
        // T048: el estado técnico del correo de una notificación (intentos, enviado, error) se guarda
        // directo; un comando dejaría un evento de auditoría cada 15 s por cooperativa. Corre dentro de
        // IEjecutorEnCooperativa, así que la base y el actor son los de la cooperativa.
        ["NotificationEmailDispatcher.cs"] = "estado técnico del correo; un comando auditaría cada pasada",
    };

    private static readonly Regex HeredaDeBackgroundService = new(
        @"\bclass\s+(?<nombre>\w+)\b[^{;]*?:\s*[^{;]*?\bBackgroundService\b", RegexOptions.Compiled);

    private static readonly Regex AgregaServicioAlojado = new(
        @"\bAddHostedService\s*(<\s*(?<tipo>[\w.]+)\s*>)?\s*\((?<args>[^;]*)", RegexOptions.Compiled);

    private static readonly string[] DependenciasDeCooperativa = ["ISender", "ITenantDirectory", "IApplicationDbContext"];

    private static readonly string ProgramDeLaApi = Path.Combine("src", "Presentation", "IngenIA365ERP.API", "Program.cs");

    [Fact]
    public void Cada_trabajo_de_fondo_pasa_por_el_ejecutor_y_no_guarda_por_su_cuenta()
    {
        var root = RepoPath.FindRepoRoot();
        var infractores = new List<string>();

        foreach (var relativo in TrabajosDeFondo)
        {
            var archivo = Path.Combine(root, relativo);
            Assert.True(File.Exists(archivo), $"No existe {relativo}: si el trabajo se movió, actualizá TrabajosDeFondo.");
            var texto = FuenteSinComentarios.Leer(archivo);

            if (!texto.Contains("IEjecutorEnCooperativa", StringComparison.Ordinal))
                infractores.Add($"{relativo}: no recibe IEjecutorEnCooperativa");
            if (texto.Contains("SaveChangesAsync", StringComparison.Ordinal)
                && !GuardanPorSuCuenta.ContainsKey(Path.GetFileName(relativo)))
                infractores.Add($"{relativo}: llama a SaveChangesAsync (escribe sólo por comandos)");
        }

        Assert.True(infractores.Count == 0,
            "Trabajos de fondo que operan sin cooperativa resuelta (FR-083, T10, T47):\n  " + string.Join("\n  ", infractores));
    }

    [Fact]
    public void Todo_BackgroundService_esta_declarado_y_el_que_toca_una_cooperativa_usa_el_ejecutor()
    {
        var root = RepoPath.FindRepoRoot();
        var declarados = TrabajosDeFondo.Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.Ordinal);
        var infractores = new List<string>();
        var encontrados = new HashSet<string>(StringComparer.Ordinal);

        foreach (var archivo in RepoPath.ProductionCSharpFiles())
        {
            var texto = FuenteSinComentarios.Leer(archivo);
            foreach (Match m in HeredaDeBackgroundService.Matches(texto))
            {
                var nombre = m.Groups["nombre"].Value;
                var relativo = Path.GetRelativePath(root, archivo);
                encontrados.Add(nombre);

                if (ExcepcionesSinCooperativa.ContainsKey(nombre)) continue;
                if (!declarados.Contains(nombre))
                {
                    infractores.Add($"{relativo}: {nombre} hereda BackgroundService y no está en TrabajosDeFondo ni en las excepciones");
                    continue;
                }
                var dependeDeCooperativa = DependenciasDeCooperativa.Any(d => Regex.IsMatch(texto, $@"\b{d}\b"));
                if (dependeDeCooperativa && !texto.Contains("IEjecutorEnCooperativa", StringComparison.Ordinal))
                    infractores.Add($"{relativo}: {nombre} toca datos de cooperativa sin IEjecutorEnCooperativa");
            }
        }

        // La lista explícita no puede quedar desfasada del recorrido: si el patrón dejara de reconocer
        // un trabajo declarado, la regla no estaría mirando nada.
        foreach (var declarado in declarados.Where(d => !encontrados.Contains(d)))
            infractores.Add($"{declarado}: está en TrabajosDeFondo pero el recorrido no lo reconoce como BackgroundService");

        Assert.True(infractores.Count == 0,
            "Servicios de fondo sin decisión o sin ejecutor por cooperativa (FR-083, T10):\n  " + string.Join("\n  ", infractores));
    }

    [Fact]
    public void AddHostedService_solo_en_el_Program_de_la_API()
    {
        var root = RepoPath.FindRepoRoot();
        var infractores = new List<string>();
        var enProgram = 0;

        foreach (var archivo in RepoPath.ProductionCSharpFiles())
        {
            var texto = FuenteSinComentarios.Leer(archivo);
            var relativo = Path.GetRelativePath(root, archivo);
            foreach (Match m in AgregaServicioAlojado.Matches(texto))
            {
                if (string.Equals(relativo, ProgramDeLaApi, StringComparison.OrdinalIgnoreCase))
                {
                    enProgram++;
                    continue;
                }
                var tipo = m.Groups["tipo"].Success ? m.Groups["tipo"].Value.Split('.').Last() : null;
                if (tipo is not null && ExcepcionesSinCooperativa.ContainsKey(tipo)) continue;
                infractores.Add($"{relativo}: AddHostedService{(tipo is null ? "" : $"<{tipo}>")} fuera de API/Program.cs");
            }
        }

        Assert.True(enProgram > 0, "API/Program.cs no registra ningún AddHostedService: ¿cambió la forma de registrarlos?");
        Assert.True(infractores.Count == 0,
            "Los trabajos de fondo se registran sólo en API/Program.cs (T10, T47):\n  " + string.Join("\n  ", infractores));
    }

    [Fact]
    public void Ningun_trabajo_de_fondo_de_la_API_guarda_por_su_cuenta()
    {
        // T448 (I2; Principios III y X, decisiones-transversales §2.18): en la API ningún BackgroundService llama a
        // SaveChanges ni a SaveChangesAsync, sin excepciones: escribe sólo enviando comandos por ISender dentro de
        // IEjecutorEnCooperativa (en el despachador, ScheduleIntegrationBatchesCommand, StartIntegrationBatchCommand,
        // CloseIntegrationBatchCommand, RaiseAlertCommand, RegisterDeliveryResultCommand y los de consumo), para que toda
        // escritura pase por ValidationBehavior y AuditBehavior.
        var root = RepoPath.FindRepoRoot();
        var api = Path.Combine(root, "src", "Presentation", "IngenIA365ERP.API");
        var guarda = new Regex(@"\bSaveChanges(Async)?\b", RegexOptions.Compiled);
        var infractores = new List<string>();
        var trabajos = 0;

        foreach (var archivo in RepoPath.ProductionCSharpFiles().Where(f => f.StartsWith(api, StringComparison.OrdinalIgnoreCase)))
        {
            var texto = FuenteSinComentarios.Leer(archivo);
            if (!HeredaDeBackgroundService.IsMatch(texto)) continue;
            trabajos++;
            if (guarda.IsMatch(texto))
                infractores.Add($"{Path.GetRelativePath(root, archivo)}: llama a SaveChanges; envíe un comando por ISender");
        }

        Assert.True(trabajos >= 2, "La API debería tener al menos ProgramadorDeTareas y DespachadorDeMensajes como BackgroundService.");
        Assert.True(infractores.Count == 0,
            "Trabajos de fondo de la API que guardan por su cuenta (T448):\n  " + string.Join("\n  ", infractores));
    }

    [Fact]
    public void Las_excepciones_siguen_existiendo()
    {
        // Si una excepción desaparece, la lista se limpia; nada debe quedar exceptuado en silencio.
        var textos = RepoPath.ProductionCSharpFiles().Select(FuenteSinComentarios.Leer).ToList();
        foreach (var nombre in ExcepcionesSinCooperativa.Keys)
            Assert.True(textos.Any(t => Regex.IsMatch(t, $@"\bclass\s+{nombre}\b")),
                $"{nombre} ya no existe: quitálo de ExcepcionesSinCooperativa.");
        foreach (var archivo in GuardanPorSuCuenta.Keys)
            Assert.True(TrabajosDeFondo.Any(t => Path.GetFileName(t) == archivo),
                $"{archivo} está en GuardanPorSuCuenta pero no en TrabajosDeFondo.");
    }

    /// <summary>
    /// Feature 013, fase 2 (T0038): las tareas de la plataforma de Cartera no son servicios de fondo propios sino
    /// <c>ITareaProgramada</c> que corre <c>ProgramadorDeTareas</c> (por cooperativa, con <c>IEjecutorEnCooperativa</c>): la réplica de
    /// valores nacionales (<c>valores-nacionales.replicar</c>, T39) y la revisión de plazos del titular
    /// (<c>cumplimiento.plazos-del-titular</c>, T69). Se registran en <c>API/Program.cs</c> y escriben sólo por comandos.
    /// </summary>
    [Theory]
    [InlineData(typeof(IngenIA365ERP.Application.Common.NationalValues.TareaDeReplicaDeValoresNacionales), "valores-nacionales.replicar",
        "ReplicateNationalValuesCommand")]
    [InlineData(typeof(IngenIA365ERP.Application.Compliance.DataSubjectRequests.TareaDePlazosDelTitular), "cumplimiento.plazos-del-titular",
        "AlertDataSubjectRequestDeadlinesCommand")]
    public void Las_tareas_de_la_plataforma_de_Cartera_corren_por_el_programador(Type tarea, string nombre, string comando)
    {
        Assert.True(typeof(IngenIA365ERP.Application.Common.Execution.ITareaProgramada).IsAssignableFrom(tarea), $"{tarea.Name} no es ITareaProgramada.");
        var instancia = (IngenIA365ERP.Application.Common.Execution.ITareaProgramada)Activator.CreateInstance(tarea)!;
        Assert.Equal(nombre, instancia.Nombre);

        var root = RepoPath.FindRepoRoot();
        var program = FuenteSinComentarios.Leer(Path.Combine(root, ProgramDeLaApi));
        Assert.Matches($@"ITareaProgramada,\s*[\w.]*\b{tarea.Name}>", program);

        // El cuerpo de la clase: desde su declaración hasta el final del archivo (las dos son la última clase de su archivo).
        var archivo = RepoPath.ProductionCSharpFiles().Single(f => Regex.IsMatch(FuenteSinComentarios.Leer(f), $@"\bclass\s+{tarea.Name}\b"));
        var fuente = FuenteSinComentarios.Leer(archivo);
        var cuerpo = fuente[Regex.Match(fuente, $@"\bclass\s+{tarea.Name}\b").Index..];
        Assert.Contains("ISender", cuerpo, StringComparison.Ordinal);
        Assert.Contains(comando, cuerpo, StringComparison.Ordinal);
        Assert.DoesNotContain("SaveChanges", cuerpo, StringComparison.Ordinal);
        Assert.DoesNotContain("IApplicationDbContext", cuerpo, StringComparison.Ordinal);
    }
}
