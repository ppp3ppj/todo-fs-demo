module Domain

open System

type TodoId = TodoId of int

type TodoStatus =
    | Pending
    | InProgress of startedAt: DateTime
    | Done of completedAt: DateTime
    | Cancelled of reason: string

type Todo =
    { Id: TodoId
      Title: string
      Due: DateTime
      Status: TodoStatus }

let maxTitleLength = 100

/// The title rule shared by create, edit and the inline validation on the page.
/// Returns the trimmed title.
let validateTitle (title: string) : Result<string, string> =
    if String.IsNullOrWhiteSpace title then Error "Title is required"
    elif title.Trim().Length > maxTitleLength then
        Error $"Title must be at most {maxTitleLength} characters"
    else Ok(title.Trim())

let create id title due =
    validateTitle title
    |> Result.map (fun title -> { Id = id; Title = title; Due = due; Status = Pending })

/// Changes the title and due date. Only open tasks (pending or in progress) can be edited.
let edit title due todo =
    match todo.Status with
    | Pending | InProgress _ -> validateTitle title |> Result.map (fun title -> { todo with Title = title; Due = due })
    | Done _ -> Error "Cannot edit a finished task"
    | Cancelled _ -> Error "Cannot edit a cancelled task"

let start now todo =
    match todo.Status with
    | Pending -> Ok { todo with Status = InProgress now }
    | InProgress _ -> Error "Already started"
    | Done _ -> Error "Already done"
    | Cancelled _ -> Error "Cannot start a cancelled task"

let complete now todo =
    match todo.Status with
    | InProgress _ -> Ok { todo with Status = Done now }
    | Pending -> Error "Start the task first"
    | Done _ -> Error "Already done"
    | Cancelled _ -> Error "Cannot complete a cancelled task"

let cancel reason todo =
    if String.IsNullOrWhiteSpace reason then Error "Reason is required"
    else
        match todo.Status with
        | Done _ -> Error "Cannot cancel a finished task"
        | Cancelled _ -> Error "Already cancelled"
        | Pending | InProgress _ -> Ok { todo with Status = Cancelled reason }