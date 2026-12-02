/// Stores Todos in SQLite with Dapper. Plain SQL, parameters only (no string-built SQL).
/// Every function takes an open connection, so tests can pass an in-memory one.
module TodoRepository

open System
open System.Data
open System.Globalization
open Dapper
open Domain

/// One row of the `todos` table. Plain types only, so Dapper can fill it.
/// The `TodoStatus` union is flattened into `status` plus a detail column.
[<CLIMutable>]
type private TodoRow =
    { Id: int64
      Title: string
      Due: string
      Status: string
      StartedAt: string
      CompletedAt: string
      CancelReason: string }

let private selectColumns =
    "id AS Id, title AS Title, due AS Due, status AS Status, "
    + "started_at AS StartedAt, completed_at AS CompletedAt, cancel_reason AS CancelReason"

// "o" is the round-trip ISO-8601 format: it keeps the DateTime exactly (including its Kind).
let private toIso (d: DateTime) = d.ToString("o", CultureInfo.InvariantCulture)

let private parseDate field (text: string) =
    match DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) with
    | true, d -> Ok d
    | _ -> Error $"Invalid {field} in database: '{text}'"

/// status, started_at, completed_at, cancel_reason
let private statusColumns (status: TodoStatus) : string * string * string * string =
    match status with
    | Pending -> "pending", null, null, null
    | InProgress at -> "in_progress", toIso at, null, null
    | Done at -> "done", null, toIso at, null
    | Cancelled reason -> "cancelled", null, null, reason

let private toDomain (row: TodoRow) : Result<Todo, string> =
    let status =
        match row.Status with
        | "pending" -> Ok Pending
        | "in_progress" -> parseDate "started_at" row.StartedAt |> Result.map InProgress
        | "done" -> parseDate "completed_at" row.CompletedAt |> Result.map Done
        | "cancelled" when not (isNull row.CancelReason) -> Ok(Cancelled row.CancelReason)
        | other -> Error $"Invalid status in database: '{other}'"

    parseDate "due" row.Due
    |> Result.bind (fun due ->
        status
        |> Result.map (fun s ->
            // The annotation is needed: TodoRow has the same field names as Todo.
            ({ Id = TodoId(int row.Id)
               Title = row.Title
               Due = due
               Status = s }: Todo)))

/// Turns a list of results into a result of a list (the first error wins).
let private collect (results: Result<'a, 'e> seq) : Result<'a list, 'e> =
    let folder next state =
        state |> Result.bind (fun items -> next |> Result.map (fun item -> item :: items))

    Seq.foldBack folder results (Ok [])

/// Inserts a todo and returns it with the id SQLite assigned. The Id of the
/// value you pass in is ignored (pass `TodoId 0`).
let insert (conn: IDbConnection) (todo: Todo) : Todo =
    let status, startedAt, completedAt, cancelReason = statusColumns todo.Status

    let id =
        conn.ExecuteScalar<int64>(
            """INSERT INTO todos (title, due, status, started_at, completed_at, cancel_reason)
               VALUES (@Title, @Due, @Status, @StartedAt, @CompletedAt, @CancelReason)
               RETURNING id""",
            {| Title = todo.Title
               Due = toIso todo.Due
               Status = status
               StartedAt = startedAt
               CompletedAt = completedAt
               CancelReason = cancelReason |}
        )

    { todo with Id = TodoId(int id) }

/// `Ok None` = no such todo. `Error` = the row exists but holds bad data.
let tryGet (conn: IDbConnection) (TodoId id) : Result<Todo option, string> =
    conn.Query<TodoRow>($"SELECT {selectColumns} FROM todos WHERE id = @Id", {| Id = id |})
    |> Seq.tryHead
    |> function
        | None -> Ok None
        | Some row -> toDomain row |> Result.map Some

/// All todos, oldest first (by id).
let listAll (conn: IDbConnection) : Result<Todo list, string> =
    conn.Query<TodoRow>($"SELECT {selectColumns} FROM todos ORDER BY id")
    |> Seq.map toDomain
    |> collect

/// Saves the title, due date and status of an existing todo. False if it does not exist.
let update (conn: IDbConnection) (todo: Todo) : bool =
    let (TodoId id) = todo.Id
    let status, startedAt, completedAt, cancelReason = statusColumns todo.Status

    let changed =
        conn.Execute(
            """UPDATE todos
               SET title = @Title, due = @Due, status = @Status,
                   started_at = @StartedAt, completed_at = @CompletedAt, cancel_reason = @CancelReason
               WHERE id = @Id""",
            {| Id = id
               Title = todo.Title
               Due = toIso todo.Due
               Status = status
               StartedAt = startedAt
               CompletedAt = completedAt
               CancelReason = cancelReason |}
        )

    changed = 1

/// Deletes a todo. False if it does not exist.
let delete (conn: IDbConnection) (TodoId id) : bool =
    conn.Execute("DELETE FROM todos WHERE id = @Id", {| Id = id |}) = 1
