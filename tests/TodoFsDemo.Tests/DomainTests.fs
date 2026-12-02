module DomainTests

open System
open Xunit
open Swensen.Unquote
open FsCheck.Xunit
open Domain

let now = DateTime(2026, 11, 26, 9, 0, 0)
let due = DateTime(2026, 11, 30)

let pending =
    { Id = TodoId 1; Title = "Write slides"; Due = due; Status = Pending }

[<Fact>]
let ``create trims the title and starts as pending`` () =
    test <@ create (TodoId 1) "  Write slides  " due = Ok pending @>

[<Fact>]
let ``create rejects an empty title`` () =
    test <@ create (TodoId 1) "   " due = Error "Title is required" @>

[<Fact>]
let ``start moves pending to in progress`` () =
    test <@ start now pending = Ok { pending with Status = InProgress now } @>

[<Fact>]
let ``cannot complete a task that was never started`` () =
    test <@ complete now pending = Error "Start the task first" @>

[<Fact>]
let ``cancel requires a reason`` () =
    test <@ cancel "  " pending = Error "Reason is required" @>

[<Fact>]
let ``create rejects a title longer than the maximum`` () =
    let tooLong = String('x', maxTitleLength + 1)
    test <@ create (TodoId 1) tooLong due = Error $"Title must be at most {maxTitleLength} characters" @>

[<Fact>]
let ``a title of exactly the maximum length is fine`` () =
    let longest = String('x', maxTitleLength)
    test <@ validateTitle $"  {longest}  " = Ok longest @>

[<Fact>]
let ``edit changes the title and due date and trims the title`` () =
    let newDue = DateTime(2026, 12, 24)
    test <@ edit "  New title  " newDue pending = Ok { pending with Title = "New title"; Due = newDue } @>

[<Fact>]
let ``edit keeps an in-progress todo in progress`` () =
    let started = { pending with Status = InProgress now }
    test <@ (edit "New title" due started |> Result.map _.Status) = Ok(InProgress now) @>

[<Fact>]
let ``edit validates the title`` () =
    test <@ edit "  " due pending = Error "Title is required" @>
    test <@ edit (String('x', maxTitleLength + 1)) due pending = Error $"Title must be at most {maxTitleLength} characters" @>

[<Fact>]
let ``finished and cancelled todos cannot be edited`` () =
    test <@ edit "New" due { pending with Status = Done now } = Error "Cannot edit a finished task" @>
    test <@ edit "New" due { pending with Status = Cancelled "no" } = Error "Cannot edit a cancelled task" @>

[<Property>]
let ``edit never changes the id or the status`` (todo: Todo) (newDue: DateTime) =
    match edit "New title" newDue todo with
    | Ok edited -> edited.Id = todo.Id && edited.Status = todo.Status
    | Error _ -> true

[<Property>]
let ``only pending tasks can be started`` (todo: Todo) =
    match todo.Status, start now todo with
    | Pending, Ok _ -> true
    | Pending, Error _ -> false
    | _, Ok _ -> false
    | _, Error _ -> true

[<Property>]
let ``a pending task can always be started and then completed``
        (todo: Todo) (startedAt: DateTime) (completedAt: DateTime) =
    let p = { todo with Status = Pending }
    let result = p |> start startedAt |> Result.bind (complete completedAt)
    result = Ok { p with Status = Done completedAt }