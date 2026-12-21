#nullable enable

using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace StarBreaker.Tools.SbCli;

public static class FailureMemory
{
        public static SqliteConnection Open(string root)
        {
                string directory = Path.Combine(root, ".local", "sbcli");
                Directory.CreateDirectory(directory);
                var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                        DataSource = Path.Combine(directory, "failures.db"),
                        Pooling = false,
                }.ToString());
                try
                {
                        connection.Open();
                        using SqliteCommand init = connection.CreateCommand();
                        init.CommandText = """
                                CREATE TABLE IF NOT EXISTS events(
                                    id INTEGER PRIMARY KEY, created TEXT DEFAULT CURRENT_TIMESTAMP,
                                    head TEXT NOT NULL, args TEXT NOT NULL, detail TEXT NOT NULL,
                                    failure INTEGER REFERENCES events(id), patch TEXT NOT NULL DEFAULT ''
                                );
                                """;
                        init.ExecuteNonQuery();
                        return connection;
                }
                catch
                {
                        connection.Dispose();
                        throw;
                }
        }

        public static void Record(string root, string[] args, string detail, TextWriter stderr)
        {
                try
                {
                        using SqliteConnection connection = Open(root);
                        using SqliteCommand insert = connection.CreateCommand();
                        insert.CommandText = "INSERT INTO events(head,args,detail) VALUES($head,$args,$detail)";
                        insert.Parameters.AddWithValue("$head", Head(root));
                        insert.Parameters.AddWithValue("$args", JsonSerializer.Serialize(args));
                        insert.Parameters.AddWithValue("$detail", detail.TrimEnd());
                        insert.ExecuteNonQuery();
                }
                catch (Exception ex) when (ex is IOException or SqliteException or UnauthorizedAccessException)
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
                if (parsed.Positionals is ["query"] or ["query", _])
                {
                        using SqliteConnection connection = Open(root);
                        Query(connection, parsed, stdout);
                        return 0;
                }

                if (parsed.Positionals is ["show", var eventKey]
                        && long.TryParse(eventKey, NumberStyles.None, CultureInfo.InvariantCulture, out long eventId))
                {
                        using SqliteConnection connection = Open(root);
                        using SqliteCommand command = connection.CreateCommand();
                        command.CommandText = "SELECT patch FROM events WHERE id=$id AND failure IS NOT NULL";
                        command.Parameters.AddWithValue("$id", eventId);
                        if (command.ExecuteScalar() is not string patch)
                                return Program.WriteCommandError(stderr, "Unknown repair id");

                        stdout.Write(patch);
                        return 0;
                }

                if (parsed.Positionals is ["resolve", var key, var summary]
                        && long.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out long id)
                        && !string.IsNullOrWhiteSpace(summary))
                {
                        return Resolve(root, id, summary, stderr);
                }

                return Program.WriteCommandError(stderr, "Usage: sb memory query [keyword] | resolve <id> <summary> | show <repair-id>");
        }

        public static void Query(SqliteConnection connection, ParsedCommand parsed, TextWriter stdout)
        {
                using SqliteCommand query = connection.CreateCommand();
                query.CommandText = """
                        SELECT id,created,head,args,detail,failure FROM events
                        WHERE instr(lower(detail || ' ' || args),lower($keyword)) > 0
                          AND instr(detail || ' ' || args,$file) > 0
                          AND instr(head,$head) = 1
                        ORDER BY id DESC LIMIT $limit
                        """;
                query.Parameters.AddWithValue("$keyword", parsed.Positionals.Count == 2 ? parsed.Positionals[1] : "");
                query.Parameters.AddWithValue("$file", parsed.MemoryFile ?? "");
                query.Parameters.AddWithValue("$head", parsed.MemoryHead ?? "");
                query.Parameters.AddWithValue("$limit", parsed.Limit);
                using SqliteDataReader rows = query.ExecuteReader();
                while (rows.Read())
                {
                        string label = rows.IsDBNull(5) ? "error" : $"fix #{rows[5]}";
                        stdout.WriteLine($"#{rows[0]} {label} {rows[1]} {rows[2]} {rows[3]} {rows[4]}");
                }
        }

        public static int Resolve(string root, long id, string summary, TextWriter stderr)
        {
                using SqliteConnection connection = Open(root);
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "SELECT head FROM events WHERE id=$id AND failure IS NULL";
                command.Parameters.AddWithValue("$id", id);
                if (command.ExecuteScalar() is not string baseline)
                        return Program.WriteCommandError(stderr, "Unknown failure id");

                string head = BatchGit.Run(root, "rev-parse", "--verify", "HEAD");
                string patch = baseline == "unknown" ? "" : BatchGit.Run(root, "diff", "--no-ext-diff", baseline, head, "--");
                command.CommandText = "INSERT INTO events(head,args,detail,failure,patch) VALUES($head,'[]',$summary,$id,$patch)";
                command.Parameters.AddWithValue("$head", head);
                command.Parameters.AddWithValue("$summary", summary);
                command.Parameters.AddWithValue("$patch", patch);
                command.ExecuteNonQuery();
                return 0;
        }
}
