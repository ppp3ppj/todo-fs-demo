/// SQLite plumbing: opening connections and applying the SQL migrations.
module Db

open System
open System.IO
open System.Reflection
open Microsoft.Data.Sqlite
open Dapper

/// Registered as a singleton in DI (see Program.fs) so handlers can open connections.
type Settings = { ConnectionString: string }

/// A connection string like "Data Source=data/todo.db" -> "data/todo.db".
let dataSource (connectionString: string) =
    SqliteConnectionStringBuilder(connectionString).DataSource

/// Opens a connection and applies the per-connection settings.
let openConnection (connectionString: string) : SqliteConnection =
    let conn = new SqliteConnection(connectionString)
    conn.Open()
    // SQLite settings that apply per connection, not per database file.
    conn.Execute("PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;") |> ignore
    conn

type private Migration = { Number: int; Name: string; Sql: string }

/// Reads the embedded Migrations/NNN_name.sql files, ordered by number.
let private loadMigrations () : Migration array =
    let asm = Assembly.GetExecutingAssembly()

    let migrations =
        asm.GetManifestResourceNames()
        |> Array.filter (fun name -> name.EndsWith ".sql")
        |> Array.map (fun name ->
            let underscore = name.IndexOf '_'

            let number =
                match Int32.TryParse(if underscore > 0 then name.Substring(0, underscore) else name) with
                | true, n -> n
                | _ -> failwith $"Migration '{name}' must be named NNN_description.sql, e.g. 001_create_todos.sql"

            use stream = asm.GetManifestResourceStream name
            use reader = new StreamReader(stream)
            { Number = number; Name = name; Sql = reader.ReadToEnd() })
        |> Array.sortBy _.Number

    match migrations |> Array.countBy _.Number |> Array.tryFind (fun (_, count) -> count > 1) with
    | Some(number, _) -> failwith $"More than one migration has the number {number}"
    | None -> migrations

/// The newest migration number (what `PRAGMA user_version` is after a full migrate).
let latestVersion () =
    loadMigrations () |> Array.map _.Number |> Array.fold max 0

/// Applies every migration newer than the database's `user_version`, each in its own
/// transaction, and returns how many were applied. Running it again applies nothing.
let migrate (conn: SqliteConnection) : int =
    let current = conn.ExecuteScalar<int64>("PRAGMA user_version") |> int
    let pending = loadMigrations () |> Array.filter (fun m -> m.Number > current)

    for m in pending do
        use tx = conn.BeginTransaction()
        conn.Execute(m.Sql, transaction = tx) |> ignore
        conn.Execute($"PRAGMA user_version = {m.Number}", transaction = tx) |> ignore
        tx.Commit()

    pending.Length

/// Startup: creates the database folder, turns on WAL and applies migrations.
/// Returns the number of migrations applied.
let initialize (connectionString: string) : int =
    let source = dataSource connectionString

    if source <> "" && source <> ":memory:" then
        match Path.GetDirectoryName(Path.GetFullPath source) with
        | null | "" -> ()
        | dir -> Directory.CreateDirectory dir |> ignore

    use conn = openConnection connectionString
    // WAL lets readers and the writer work at the same time; it is stored in the file.
    conn.ExecuteScalar<string>("PRAGMA journal_mode = WAL;") |> ignore
    migrate conn
