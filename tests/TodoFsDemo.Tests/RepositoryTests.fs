module RepositoryTests

open System
open Xunit
open Dapper
open Microsoft.Data.Sqlite
open Swensen.Unquote
open FsCheck
open FsCheck.Xunit
open Domain

let now = DateTime(2026, 11, 26, 9, 0, 0)
let due = DateTime(2026, 11, 30)

/// A fresh in-memory database with all migrations applied. Dispose it to discard it.
let freshDb () =
    let conn = Db.openConnection "Data Source=:memory:"
    Db.migrate conn |> ignore
    conn

let newTodo title =
    match create (TodoId 0) title due with
    | Ok todo -> todo
    | Error e -> failwith e

[<Fact>]
let ``insert assigns real ids`` () =
    use conn = freshDb ()
    let a = TodoRepository.insert conn (newTodo "A")
    let b = TodoRepository.insert conn (newTodo "B")
    test <@ a.Id = TodoId 1 && b.Id = TodoId 2 @>
    test <@ { a with Id = TodoId 0 } = newTodo "A" @>

[<Fact>]
let ``tryGet returns None for a missing todo`` () =
    use conn = freshDb ()
    test <@ TodoRepository.tryGet conn (TodoId 42) = Ok None @>

[<Fact>]
let ``listAll returns todos in insertion order`` () =
    use conn = freshDb ()
    let a = TodoRepository.insert conn (newTodo "A")
    let b = TodoRepository.insert conn (newTodo "B")
    test <@ TodoRepository.listAll conn = Ok [ a; b ] @>

[<Fact>]
let ``update saves a status change`` () =
    use conn = freshDb ()
    let stored = TodoRepository.insert conn (newTodo "A")

    let started =
        match start now stored with
        | Ok t -> t
        | Error e -> failwith e

    test <@ TodoRepository.update conn started @>
    test <@ TodoRepository.tryGet conn stored.Id = Ok(Some started) @>
    test <@ started.Status = InProgress now @>

[<Fact>]
let ``update and delete report a missing todo`` () =
    use conn = freshDb ()
    let ghost = { newTodo "A" with Id = TodoId 99 }
    test <@ not (TodoRepository.update conn ghost) @>
    test <@ not (TodoRepository.delete conn ghost.Id) @>

[<Fact>]
let ``delete removes the todo`` () =
    use conn = freshDb ()
    let stored = TodoRepository.insert conn (newTodo "A")
    test <@ TodoRepository.delete conn stored.Id @>
    test <@ TodoRepository.tryGet conn stored.Id = Ok None @>

[<Fact>]
let ``migrate applies once and is a no-op the second time`` () =
    use conn = Db.openConnection "Data Source=:memory:"
    let first = Db.migrate conn
    let second = Db.migrate conn
    test <@ first = Db.latestVersion () && second = 0 @>
    test <@ conn.ExecuteScalar<int64>("PRAGMA user_version") = int64 (Db.latestVersion ()) @>

[<Fact>]
let ``the database rejects a status that does not match its detail column`` () =
    use conn = freshDb ()

    let insertRaw status startedAt =
        conn.Execute(
            "INSERT INTO todos (title, due, status, started_at) VALUES ('x', '2026-11-30', @Status, @StartedAt)",
            {| Status = status; StartedAt = startedAt |}
        )

    // 'in_progress' without started_at, and an unknown status, are both refused.
    Assert.Throws<SqliteException>(fun () -> insertRaw "in_progress" null |> ignore) |> ignore
    Assert.Throws<SqliteException>(fun () -> insertRaw "bogus" null |> ignore) |> ignore

[<Property>]
let ``any todo survives a database roundtrip``
    (title: NonEmptyString, dueDate: DateTime, kind: byte, at: DateTime, reason: NonEmptyString)
    =
    use conn = freshDb ()

    let status =
        match int kind % 4 with
        | 0 -> Pending
        | 1 -> InProgress at
        | 2 -> Done at
        | _ -> Cancelled reason.Get

    let todo =
        { Id = TodoId 0
          Title = title.Get
          Due = dueDate
          Status = status }

    let stored = TodoRepository.insert conn todo
    TodoRepository.tryGet conn stored.Id = Ok(Some stored)
