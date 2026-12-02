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

let titles (result: Result<Todo list, string>) =
    match result with
    | Ok todos -> todos |> List.map _.Title
    | Error e -> failwith e

[<Fact>]
let ``search finds titles containing the text, in insertion order`` () =
    use conn = freshDb ()

    for title in [ "Buy milk"; "Write slides"; "Milk the cow"; "Call mum" ] do
        TodoRepository.insert conn (newTodo title) |> ignore

    test <@ titles (TodoRepository.search conn "milk" None None []) = [ "Buy milk"; "Milk the cow" ] @>
    test <@ titles (TodoRepository.search conn "zzz" None None []) = [] @>
    // No filters at all returns everything.
    test <@ titles (TodoRepository.search conn "" None None []) = [ "Buy milk"; "Write slides"; "Milk the cow"; "Call mum" ] @>

[<Fact>]
let ``search treats percent and underscore as plain characters`` () =
    use conn = freshDb ()

    for title in [ "100% done"; "plain"; "a_b"; "axb" ] do
        TodoRepository.insert conn (newTodo title) |> ignore

    test <@ titles (TodoRepository.search conn "%" None None []) = [ "100% done" ] @>
    test <@ titles (TodoRepository.search conn "a_b" None None []) = [ "a_b" ] @>

[<Fact>]
let ``search works with Thai text`` () =
    use conn = freshDb ()

    for title in [ "ซื้อนม"; "เขียนสไลด์" ] do
        TodoRepository.insert conn (newTodo title) |> ignore

    test <@ titles (TodoRepository.search conn "นม" None None []) = [ "ซื้อนม" ] @>

[<Fact>]
let ``search filters by due date range, both ends inclusive`` () =
    use conn = freshDb ()

    for title, day in [ "A", 1; "B", 5; "C", 10 ] do
        TodoRepository.insert conn { newTodo title with Due = DateTime(2026, 12, day) } |> ignore

    let dec day = Some(DateTime(2026, 12, day))
    let range from until = titles (TodoRepository.search conn "" from until [])

    test <@ range (dec 2) (dec 7) = [ "B" ] @>
    test <@ range (dec 5) None = [ "B"; "C" ] @>
    test <@ range None (dec 5) = [ "A"; "B" ] @>
    test <@ range (dec 1) (dec 1) = [ "A" ] @>
    test <@ range (dec 6) (dec 4) = [] @>
    test <@ range None None = [ "A"; "B"; "C" ] @>

[<Fact>]
let ``search combines the title text with the date range`` () =
    use conn = freshDb ()

    for title, day in [ "Buy milk", 1; "Buy bread", 5; "Milk the cow", 10 ] do
        TodoRepository.insert conn { newTodo title with Due = DateTime(2026, 12, day) } |> ignore

    test <@ titles (TodoRepository.search conn "milk" (Some(DateTime(2026, 12, 2))) None []) = [ "Milk the cow" ] @>
    test <@ titles (TodoRepository.search conn "buy" None (Some(DateTime(2026, 12, 5))) []) = [ "Buy milk"; "Buy bread" ] @>

[<Fact>]
let ``search filters by one or several statuses`` () =
    use conn = freshDb ()

    let withStatus title status =
        TodoRepository.insert conn { newTodo title with Status = status } |> ignore

    withStatus "Plan" Pending
    withStatus "Build" (InProgress now)
    withStatus "Ship" (Done now)
    withStatus "Drop" (Cancelled "no longer needed")

    let byStatus statuses = titles (TodoRepository.search conn "" None None statuses)

    test <@ byStatus [ "done" ] = [ "Ship" ] @>
    test <@ byStatus [ "pending"; "in_progress" ] = [ "Plan"; "Build" ] @>
    test <@ byStatus [ "cancelled" ] = [ "Drop" ] @>
    test <@ byStatus [] = [ "Plan"; "Build"; "Ship"; "Drop" ] @>
    test <@ byStatus [ "bogus" ] = [] @>

[<Fact>]
let ``search combines status with the title text and the date range`` () =
    use conn = freshDb ()

    TodoRepository.insert conn { newTodo "Buy milk" with Due = DateTime(2026, 12, 1); Status = Done now } |> ignore
    TodoRepository.insert conn { newTodo "Buy bread" with Due = DateTime(2026, 12, 8) } |> ignore
    TodoRepository.insert conn { newTodo "Milk run" with Due = DateTime(2026, 12, 9) } |> ignore

    let pending = [ "pending" ]
    test <@ titles (TodoRepository.search conn "milk" None None pending) = [ "Milk run" ] @>
    test <@ titles (TodoRepository.search conn "" (Some(DateTime(2026, 12, 5))) None pending) = [ "Buy bread"; "Milk run" ] @>
    test <@ titles (TodoRepository.search conn "buy" None None pending) = [ "Buy bread" ] @>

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
