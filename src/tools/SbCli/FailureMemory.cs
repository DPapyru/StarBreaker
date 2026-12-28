#nullable enable

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace StarBreaker.Tools.SbCli;

public sealed class MemoryEvent
{
        public long Id { get; set; }
        public string Created { get; set; } = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        public required string Head { get; set; }
        public string Args { get; set; } = "[]";
        public required string Detail { get; set; }
        public long? Failure { get; set; }
        public string Patch { get; set; } = "";
}

public sealed class MemoryDatabase(DbContextOptions<MemoryDatabase> options) : DbContext(options)
{
        public DbSet<MemoryEvent> Events => Set<MemoryEvent>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
                => modelBuilder.Entity<MemoryEvent>().HasOne<MemoryEvent>().WithMany().HasForeignKey(row => row.Failure);
}

public static class FailureMemory
{
        public static MemoryDatabase Open(string root)
        {
                string directory = Path.Combine(root, ".local", "sbcli");
                Directory.CreateDirectory(directory);
                var settings = new SqliteConnectionStringBuilder
                {
                        DataSource = Path.Combine(directory, "failures.db"),
                        Pooling = false,
                };
                var database = new MemoryDatabase(new DbContextOptionsBuilder<MemoryDatabase>().UseSqlite(settings.ToString()).Options);
                try
                {
                        database.Database.EnsureCreated();
                        return database;
                }
                catch
                {
                        database.Dispose();
                        throw;
                }
        }

        public static void Record(string root, string[] args, string detail, TextWriter stderr)
        {
                try
                {
                        using MemoryDatabase database = Open(root);
                        database.Events.Add(new MemoryEvent
                        {
                                Head = Head(root),
                                Args = JsonSerializer.Serialize(args),
                                Detail = detail.TrimEnd(),
                        });
                        database.SaveChanges();
                }
                catch (Exception ex) when (ex is IOException or SqliteException or DbUpdateException or UnauthorizedAccessException)
                {
                        stderr.WriteLine($"ERR cannot record apply failure: {ex.Message}");
                }
        }

        public static string Head(string root)
        {
                try
                {
                        return BatchGit.Run(root, "rev-parse", "--verify", "HEAD");
                }
                catch (IOException)
                {
                        return "unknown";
                }
        }

        public static int Execute(string root, ParsedCommand parsed, TextWriter stdout, TextWriter stderr)
        {
                if (parsed.Positionals.Count is 1 or 2 && parsed.Positionals[0] == CliNames.Query)
                {
                        using MemoryDatabase database = Open(root);
                        Query(database, parsed, stdout);
                        return 0;
                }

                if (parsed.Positionals is [var action, var eventKey] && action == CliNames.Show
                        && long.TryParse(eventKey, NumberStyles.None, CultureInfo.InvariantCulture, out long eventId))
                {
                        using MemoryDatabase database = Open(root);
                        string? patch = database.Events.Where(row => row.Id == eventId && row.Failure != null)
                                .Select(row => row.Patch).SingleOrDefault();
                        if (patch is null)
                                return Program.WriteCommandError(stderr, "Unknown repair id");

                        stdout.Write(patch);
                        return 0;
                }

                if (parsed.Positionals is [var operation, var key, var summary] && operation == CliNames.Resolve
                        && long.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out long id)
                        && !string.IsNullOrWhiteSpace(summary))
                {
                        return Resolve(root, id, summary, stderr);
                }

                return Program.WriteCommandError(stderr, "Usage: sb memory query [keyword] | resolve <id> <summary> | show <repair-id>");
        }

        public static void Query(MemoryDatabase database, ParsedCommand parsed, TextWriter stdout)
        {
                IQueryable<MemoryEvent> query = database.Events;
                if (parsed.Positionals.Count == 2)
                {
                        string keyword = parsed.Positionals[1].Replace("!", "!!", StringComparison.Ordinal)
                                .Replace("%", "!%", StringComparison.Ordinal).Replace("_", "!_", StringComparison.Ordinal);
                        query = query.Where(row => EF.Functions.Like(row.Detail + " " + row.Args, "%" + keyword + "%", "!"));
                }

                if (parsed.MemoryFile is string file)
                        query = query.Where(row => (row.Detail + " " + row.Args).Contains(file));

                if (parsed.MemoryHead is string head)
                        query = query.Where(row => row.Head.Substring(0, head.Length) == head);

                var results = query.OrderByDescending(row => row.Id).Take(parsed.Limit)
                        .Select(row => new { row.Id, row.Created, row.Head, row.Args, row.Detail, row.Failure });
                foreach (var row in results)
                {
                        string label = row.Failure is null ? "error" : $"fix #{row.Failure}";
                        stdout.WriteLine($"#{row.Id} {label} {row.Created} {row.Head} {row.Args} {row.Detail}");
                }
        }

        public static int Resolve(string root, long id, string summary, TextWriter stderr)
        {
                using MemoryDatabase database = Open(root);
                string? baseline = database.Events.Where(row => row.Id == id && row.Failure == null)
                        .Select(row => row.Head).SingleOrDefault();
                if (baseline is null)
                        return Program.WriteCommandError(stderr, "Unknown failure id");

                string head = BatchGit.Run(root, "rev-parse", "--verify", "HEAD");
                string patch = baseline == "unknown" ? "" : BatchGit.Run(root, "diff", "--no-ext-diff", baseline, head, "--");
                database.Events.Add(new MemoryEvent { Head = head, Detail = summary, Failure = id, Patch = patch });
                database.SaveChanges();
                return 0;
        }
}
