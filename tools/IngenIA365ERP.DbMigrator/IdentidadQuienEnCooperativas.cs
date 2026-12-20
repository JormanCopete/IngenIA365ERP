using System.Data.Common;
using System.Globalization;
using System.Text;
using IngenIA365ERP.Application.Common.Identidad;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace IngenIA365ERP.DbMigrator;

/// <summary>
/// Tarea <c>identidad-quien</c> (decisión del dueño del 2026-12-20): lleva a la <b>clave</b> del usuario —su correo; sin correo, su usuario del
/// documento— el nombre y apellido que unos cuarenta sitios guardaban en las columnas de «quién» (creado por, registró, anuló, el cajero…) hasta
/// esa fecha. Por eso el auxiliar por usuario partía a cada persona en dos.
/// <list type="bullet">
///   <item><b>Sin <c>--aplicar</c> sólo informa</b>: por cooperativa, tabla y columna, cuántas filas cambiaría y a qué clave, y qué nombres no
///         resuelve. No escribe nada.</item>
///   <item>Con <c>--aplicar</c>, una transacción por base: si algo falla en una, esa base queda como estaba.</item>
///   <item>Sólo cambia un texto que es <b>exactamente</b> el nombre y apellido de <b>un solo</b> usuario de esa cooperativa (sin distinguir mayúsculas).
///         Un nombre que comparten dos usuarios queda en el informe, sin tocar.</item>
///   <item>No toca la cadena sellada de auditoría (<c>COR_AuditOutbox</c>, sus anclas y cabezas: cambiarla rompe los sellos), los respaldos
///         <c>zz_</c> ni los textos que se digitan a mano (quién subió y autorizó un lote en el banco). Tampoco «Proceso de integración», «soporte…»
///         ni nada que no sea el nombre de un usuario. La auditoría en Mongo no se toca.</item>
///   <item>No mueve <c>UpdatedAt</c> ni pasa por el interceptor: es un <c>UPDATE</c> directo de la columna. Idempotente: correrla otra vez no cambia
///         nada.</item>
/// </list>
/// </summary>
internal static class IdentidadQuienEnCooperativas
{
    /// <summary>Tablas que no se tocan: la cadena sellada de auditoría.</summary>
    private static readonly HashSet<string> TablasExcluidas = new(StringComparer.OrdinalIgnoreCase)
    {
        "COR_AuditOutbox", "COR_AuditAnchors", "COR_AuditChainHeads",
    };

    /// <summary>Columnas que se digitan a mano (quién del banco), aunque se llamen como las de «quién».</summary>
    private static readonly HashSet<string> ColumnasDigitadas = new(StringComparer.OrdinalIgnoreCase)
    {
        "TES_PaymentBatches.UploadedAtBankBy", "TES_PaymentBatches.AuthorizedAtBankBy",
        "TES_PaymentFiles.UploadedAtBankBy", "TES_PaymentFiles.AuthorizedAtBankBy",
    };

    private static readonly string[] ColumnasPorNombre = ["CashierName", "ActorName", "OriginUserName"];

    private sealed record Columna(string Tabla, string Nombre, int? Largo);

    public static async Task<int> EjecutarAsync(IServiceProvider sp, string? soloBase, bool aplicar, string? salida)
    {
        var adminDb = sp.GetRequiredService<AdminDbContext>();
        var fabrica = sp.GetRequiredService<ITenantDbContextFactory>();
        var activas = await adminDb.Tenants.AsNoTracking().Where(t => t.IsActive)
            .Select(t => new { t.Name, t.DatabaseName, t.SchemaName, t.ConnectionString }).ToListAsync();

        var informe = new StringBuilder("cooperativa,tabla,columna,texto,clave,filas,estado\n");
        int total = 0, fallidas = 0;
        foreach (var c in activas)
        {
            var nombreDeBase = c.DatabaseName ?? c.SchemaName;
            if (string.IsNullOrWhiteSpace(nombreDeBase) || nombreDeBase.Equals("dbo", StringComparison.OrdinalIgnoreCase)) continue;
            if (soloBase is not null && !nombreDeBase.Equals(soloBase, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                await using var ambito = fabrica.Abrir(nombreDeBase, c.ConnectionString);
                total += await CooperativaAsync(c.Name, (DbContext)ambito.Db, aplicar, informe);
            }
            catch (Exception ex)
            {
                fallidas++;
                Log.Error(ex, "  {Cooperativa}: falló; su base quedó como estaba. Se sigue con las demás.", c.Name);
            }
        }

        var archivo = salida ?? Path.Combine(Directory.GetCurrentDirectory(), "identidad-quien.csv");
        await File.WriteAllTextAsync(archivo, informe.ToString(), Encoding.UTF8);
        Log.Information("identidad-quien: {Filas} fila(s) {Que} (informe: {Archivo}).", total, aplicar ? "corregidas" : "por corregir — sin escribir; use --aplicar", archivo);
        return fallidas > 0 ? 3 : 0;
    }

    private static async Task<int> CooperativaAsync(string cooperativa, DbContext db, bool aplicar, StringBuilder informe)
    {
        var pg = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        string Q(string id) => pg ? $"\"{id}\"" : $"[{id}]";

        // Nombre y apellido → clave, sólo si el nombre es de un solo usuario.
        var usuarios = await db.Set<Domain.Entities.Security.User>().AsNoTracking().IgnoreQueryFilters()
            .Select(u => new { u.Email, u.CentralUserPublicEmail, u.Username, Nombre = u.Person != null ? u.Person.FirstName : null, Apellido = u.Person != null ? u.Person.LastName : null })
            .ToListAsync();
        var porNombre = usuarios
            .Select(u => (Nombre: ClavesDeUsuario.NombreYApellido(u.Nombre, u.Apellido).ToUpperInvariant(), Clave: ClavesDeUsuario.Clave(u.Email ?? u.CentralUserPublicEmail, u.Username)))
            .Where(x => x.Nombre.Length > 0 && x.Clave.Length > 0)
            .GroupBy(x => x.Nombre).ToList();
        var ambiguos = porNombre.Where(g => g.Select(x => x.Clave.ToLowerInvariant()).Distinct().Count() > 1).Select(g => g.Key).ToHashSet();
        var mapa = porNombre.Where(g => !ambiguos.Contains(g.Key)).ToDictionary(g => g.Key, g => g.First().Clave);
        if (mapa.Count == 0 && ambiguos.Count == 0) return 0;

        var columnas = await ColumnasAsync(db, pg);
        var conexion = db.Database.GetDbConnection();
        if (conexion.State != System.Data.ConnectionState.Open) await conexion.OpenAsync();
        await using var tx = aplicar ? await conexion.BeginTransactionAsync() : null;
        var filas = 0;
        var nombres = mapa.Keys.Concat(ambiguos).ToList();
        var lista = string.Join(", ", nombres.Select(Literal));

        foreach (var col in columnas)
        {
            var expr = $"UPPER(LTRIM(RTRIM({Q(col.Nombre)})))";
            var conteo = await LeerAsync(conexion, tx,
                $"SELECT {expr}, COUNT(*) FROM dbo.{Q(col.Tabla)} WHERE {expr} IN ({lista}) GROUP BY {expr}");
            foreach (var (texto, cuantas) in conteo)
            {
                string estado; string clave = string.Empty;
                if (ambiguos.Contains(texto)) estado = "nombre de dos usuarios: no se toca";
                else if (col.Largo is { } largo && largo > 0 && mapa[texto].Length > largo) { clave = mapa[texto]; estado = $"la clave no cabe en {largo}: no se toca"; }
                else
                {
                    clave = mapa[texto];
                    estado = aplicar ? "corregida" : "por corregir";
                    filas += cuantas;
                    if (aplicar)
                    {
                        await using var cmd = conexion.CreateCommand();
                        cmd.Transaction = tx;
                        cmd.CommandText = $"UPDATE dbo.{Q(col.Tabla)} SET {Q(col.Nombre)} = {Literal(clave)} WHERE {expr} = {Literal(texto)}";
                        cmd.CommandTimeout = 600;
                        await cmd.ExecuteNonQueryAsync();
                    }
                }
                informe.Append(CultureInfo.InvariantCulture, $"{Csv(cooperativa)},{col.Tabla},{col.Nombre},{Csv(texto)},{Csv(clave)},{cuantas},{Csv(estado)}\n");
            }
        }
        if (tx is not null) await tx.CommitAsync();
        Log.Information("  {Cooperativa}: {Filas} fila(s) {Que}.", cooperativa, filas, aplicar ? "corregidas" : "por corregir");
        return filas;
    }

    /// <summary>Las columnas de texto de «quién» de la base (terminan en By o ByName, o son el cajero, el actor o el usuario de origen).</summary>
    private static async Task<List<Columna>> ColumnasAsync(DbContext db, bool pg)
    {
        var tipos = pg ? "'character varying','text'" : "'nvarchar','varchar'";
        var por = string.Join(", ", ColumnasPorNombre.Select(Literal));
        var conexion = db.Database.GetDbConnection();
        if (conexion.State != System.Data.ConnectionState.Open) await conexion.OpenAsync();
        await using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            SELECT table_name, column_name, character_maximum_length FROM information_schema.columns
            WHERE table_schema = 'dbo' AND data_type IN ({tipos})
              AND (column_name LIKE '%By' OR column_name LIKE '%ByName' OR column_name IN ({por}))
            """;
        var lista = new List<Columna>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var tabla = r.GetString(0);
            var nombre = r.GetString(1);
            if (TablasExcluidas.Contains(tabla) || tabla.StartsWith("zz_", StringComparison.OrdinalIgnoreCase) || ColumnasDigitadas.Contains($"{tabla}.{nombre}")) continue;
            lista.Add(new Columna(tabla, nombre, r.IsDBNull(2) ? null : Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture)));
        }
        return lista;
    }

    private static async Task<List<(string Texto, int Filas)>> LeerAsync(DbConnection conexion, DbTransaction? tx, string sql)
    {
        await using var cmd = conexion.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.CommandTimeout = 600;
        var lista = new List<(string, int)>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) lista.Add((r.GetString(0), Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture)));
        return lista;
    }

    private static string Literal(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string Csv(string? s) => s is null ? string.Empty : s.Contains(',') || s.Contains('"') ? $"\"{s.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : s;
}
