module App

open System
open System.Globalization
open System.Text.RegularExpressions
open System.Threading.Tasks
open Giraffe
open Giraffe.ViewEngine
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.Logging
open Microsoft.Data.Sqlite
open Domain

/// Logs any unhandled exception together with the request method and path,
/// and answers with a generic 500 (details stay in the log, not the browser).
let errorHandler (ex: exn) (logger: ILogger) : HttpHandler =
    fun next ctx ->
        logger.LogError(
            ex,
            "Unhandled exception while handling {Method} {Path}",
            ctx.Request.Method,
            ctx.Request.Path
        )

        (clearResponse >=> setStatusCode 500 >=> text "Something went wrong.") next ctx

// ---- Helpers ------------------------------------------------------------

/// Runs `f` with a connection that is closed again afterwards.
let private withDb (ctx: HttpContext) (f: SqliteConnection -> 'a) : 'a =
    use conn = Db.openConnection (ctx.GetService<Db.Settings>().ConnectionString)
    f conn

/// The repository only returns an Error when a row holds bad data: that is a bug
/// or a hand-edited database, so let it become a logged 500.
let private orFail (result: Result<'a, string>) : 'a =
    match result with
    | Ok value -> value
    | Error message -> failwith message

/// HTML fragment (no <html> wrapper) for htmx to swap in.
let private fragment (node: XmlNode) : HttpHandler =
    htmlString (RenderView.AsString.htmlNode node)

let private notFound : HttpHandler =
    setStatusCode 404 >=> text "Todo not found"

let private readForm (ctx: HttpContext) : Task<IFormCollection> =
    task {
        if ctx.Request.HasFormContentType then
            return! ctx.Request.ReadFormAsync()
        else
            return FormCollection.Empty :> IFormCollection
    }

/// Several HTML fragments in one answer (htmx swaps the ones marked hx-swap-oob separately).
let private fragments (nodes: XmlNode list) : HttpHandler =
    htmlString (RenderView.AsString.htmlNodes nodes)

/// <input type="date"> posts yyyy-MM-dd.
let private parseDue (text: string) : Result<DateTime, string> =
    if String.IsNullOrWhiteSpace text then
        Error "Due date is required"
    else
        match DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None) with
        | true, date -> Ok date
        | _ -> Error "Enter a valid date"

let private errorOf (result: Result<'a, string>) : string option =
    match result with
    | Ok _ -> None
    | Error message -> Some message

/// Validates the submitted title and due date together. On failure returns what the
/// user typed plus a message per bad field, so the form can be shown again.
let private validateForm (form: IFormCollection) : Result<string * DateTime, Views.FormValues * Views.FormErrors> =
    let titleText = form["title"].ToString()
    let dueText = form["due"].ToString()

    match validateTitle titleText, parseDue dueText with
    | Ok title, Ok due -> Ok(title, due)
    | titleResult, dueResult ->
        Error(
            { Views.TitleText = titleText; Views.DueText = dueText },
            { Views.TitleError = errorOf titleResult; Views.DueError = errorOf dueResult }
        )

/// The `scope` query value names the form a field belongs to ("add" or "edit-5"); it
/// ends up in element ids, so only letters, digits and dashes are accepted.
let private fieldScope (ctx: HttpContext) : string =
    match ctx.TryGetQueryStringValue "scope" with
    | Some scope when Regex.IsMatch(scope, "^[A-Za-z0-9-]{1,40}$") -> scope
    | _ -> "add"

// ---- Handlers -----------------------------------------------------------

let todosPage : HttpHandler =
    fun next ctx ->
        let todos = withDb ctx (fun conn -> TodoRepository.listAll conn |> orFail)
        htmlView (Views.todosPage todos DateTime.Today) next ctx

/// A date from the filter bar: an empty or invalid value just means "no filter".
let private filterDate (text: string) : DateTime option =
    match parseDue text with
    | Ok date -> Some date
    | Error _ -> None

/// The statuses ticked in the filter bar. Only known values are kept (the list is also
/// what the checkboxes offer), and duplicates are dropped.
let private filterStatuses (values: seq<string>) : string list =
    let known = Views.statusOptions |> List.map fst

    values
    |> Seq.toList
    |> List.filter (fun value -> List.contains value known)
    |> List.distinct

/// True when a filter of the filter bar was on when the request was sent. The filter form's
/// fields travel with every todo request (`hx-include` in Views), so a handler can tell.
let private filtersActive (form: IFormCollection) : bool =
    form["q"].ToString().Trim() <> ""
    || (filterDate (form["from"].ToString())).IsSome
    || (filterDate (form["to"].ToString())).IsSome
    || not (List.isEmpty (filterStatuses (form["status"] :> seq<string>)))

/// Wraps the answer to a successful change: if a filter is on, it also tells the filter bar
/// (`HX-Trigger-After-Swap`, after the row was swapped) to search again, so the list matches
/// the filter again. Without a filter nothing extra is sent and the list is not reloaded.
let private refreshFilter (form: IFormCollection) (answer: HttpHandler) : HttpHandler =
    if filtersActive form then
        setHttpHeader "HX-Trigger-After-Swap" "todos-changed" >=> answer
    else
        answer

/// What the filters were, for the "no todos match ..." line.
let private describeFilters
    (term: string)
    (dueFrom: DateTime option)
    (dueTo: DateTime option)
    (statuses: string list)
    : string =
    [ if term <> "" then
          yield $"\"{term}\""
      match dueFrom with
      | Some date -> yield $"due from {Views.dateText date}"
      | None -> ()
      match dueTo with
      | Some date -> yield $"due until {Views.dateText date}"
      | None -> ()
      if not (List.isEmpty statuses) then
          let labels =
              Views.statusOptions
              |> List.filter (fun (value, _) -> List.contains value statuses)
              |> List.map snd

          yield "status " + String.concat " or " labels ]
    |> String.concat ", "

/// GET /todos/search?q=...&from=...&to=...: the rows matching the title text and the due
/// date range (every filter is optional; none at all returns every todo), for htmx to swap
/// into #todo-list. When the filters find nothing it answers with a hint row.
let searchTodos : HttpHandler =
    fun next ctx ->
        let query name =
            ctx.TryGetQueryStringValue name |> Option.defaultValue ""

        // Slicing is forgiving: a short string stays as it is.
        let term = (query "q").Trim().[..99]
        let dueFrom = filterDate (query "from")
        let dueTo = filterDate (query "to")
        let statuses = filterStatuses (ctx.Request.Query["status"] :> seq<string>)

        let todos =
            withDb ctx (fun conn -> TodoRepository.search conn term dueFrom dueTo statuses |> orFail)

        let anyFilter = term <> "" || dueFrom.IsSome || dueTo.IsSome || not (List.isEmpty statuses)

        let rows =
            match todos with
            | [] when anyFilter -> [ Views.noMatches (describeFilters term dueFrom dueTo statuses) ]
            | _ -> todos |> List.map (fun todo -> Views.todoRow todo None)

        // The badge on the Filters button (out-of-band) shows how many filters of the dropdown
        // are on (each date, and the status group as one), so an active filter is visible
        // even while the dropdown is closed.
        let activeFilters =
            [ dueFrom.IsSome; dueTo.IsSome; not (List.isEmpty statuses) ]
            |> List.filter id
            |> List.length

        fragments (rows @ [ Views.filterBadge activeFilters ]) next ctx

/// POST /todos/validate/title: inline validation, answers with the title field.
let validateTitleField : HttpHandler =
    fun next ctx ->
        task {
            let! form = readForm ctx
            let value = form["title"].ToString()
            return! fragment (Views.titleField (fieldScope ctx) value (errorOf (validateTitle value))) next ctx
        }

/// POST /todos/validate/due: inline validation, answers with the due date field.
let validateDueField : HttpHandler =
    fun next ctx ->
        task {
            let! form = readForm ctx
            let value = form["due"].ToString()
            return! fragment (Views.dueField (fieldScope ctx) value (errorOf (parseDue value))) next ctx
        }

/// POST /todos: answers with the new row plus a fresh add form (empty title, date =
/// today), or re-renders the add form with the typed values and the messages.
let createTodo : HttpHandler =
    fun next ctx ->
        task {
            let! form = readForm ctx

            match validateForm form with
            | Ok(title, due) ->
                let stored =
                    withDb ctx (fun conn ->
                        TodoRepository.insert conn (create (TodoId 0) title due |> orFail))

                let answer = fragments [ Views.todoRow stored None; Views.freshAddFormOob DateTime.Today ]
                return! refreshFilter form answer next ctx
            | Error(values, errors) ->
                let refuse =
                    setHttpHeader "HX-Retarget" "#add-form"
                    >=> setHttpHeader "HX-Reswap" "outerHTML"
                    >=> fragment (Views.addForm values errors)

                return! refuse next ctx
        }

/// Start / complete / cancel: load the todo, apply a domain rule, save, and answer
/// with the updated row. A refused rule answers with the unchanged row plus the message.
let private transition (change: IFormCollection -> Todo -> Result<Todo, string>) (id: int) : HttpHandler =
    fun next ctx ->
        task {
            let! form = readForm ctx

            let outcome =
                withDb ctx (fun conn ->
                    match TodoRepository.tryGet conn (TodoId id) |> orFail with
                    | None -> None
                    | Some todo ->
                        match change form todo with
                        | Ok changed ->
                            TodoRepository.update conn changed |> ignore
                            Some(changed, None)
                        | Error message -> Some(todo, Some message))

            match outcome with
            | None -> return! notFound next ctx
            | Some(todo, None) -> return! refreshFilter form (fragment (Views.todoRow todo None)) next ctx
            | Some(todo, error) -> return! fragment (Views.todoRow todo error) next ctx
        }

/// Loads a todo and answers with the fragment `view` builds for it (404 if it is gone).
let private withTodo (view: Todo -> XmlNode) (id: int) : HttpHandler =
    fun next ctx ->
        match withDb ctx (fun conn -> TodoRepository.tryGet conn (TodoId id) |> orFail) with
        | None -> notFound next ctx
        | Some todo -> fragment (view todo) next ctx

/// GET /todos/{id}: the normal row (what the Cancel button of the edit form goes back to).
let private showRow : int -> HttpHandler = withTodo (fun todo -> Views.todoRow todo None)

/// GET /todos/{id}/edit: the row as an edit form. Asking the domain to "edit" the todo
/// to its own values tells whether it may be edited, so the rule lives in one place.
let private editRow : int -> HttpHandler =
    withTodo (fun todo ->
        match edit todo.Title todo.Due todo with
        | Ok _ -> Views.todoEditRow todo (Views.editValues todo) Views.noErrors
        | Error message -> Views.todoRow todo (Some message))

/// PUT /todos/{id}: saves an edit. Bad input shows the edit form again with messages;
/// a rule refusing the edit (e.g. a stale page of a finished todo) shows the row with the message.
let private updateTodo (id: int) : HttpHandler =
    fun next ctx ->
        task {
            let! form = readForm ctx

            // The row to show, and whether the edit was saved.
            let outcome =
                withDb ctx (fun conn ->
                    match TodoRepository.tryGet conn (TodoId id) |> orFail with
                    | None -> None
                    | Some todo ->
                        match validateForm form with
                        | Error(values, errors) -> Some(Views.todoEditRow todo values errors, false)
                        | Ok(title, due) ->
                            match edit title due todo with
                            | Ok changed ->
                                TodoRepository.update conn changed |> ignore
                                Some(Views.todoRow changed None, true)
                            | Error message -> Some(Views.todoRow todo (Some message), false))

            match outcome with
            | None -> return! notFound next ctx
            | Some(row, true) -> return! refreshFilter form (fragment row) next ctx
            | Some(row, false) -> return! fragment row next ctx
        }

/// DELETE /todos/{id}: an empty 200 makes htmx replace the row with nothing.
let private deleteTodo (id: int) : HttpHandler =
    fun next ctx ->
        if withDb ctx (fun conn -> TodoRepository.delete conn (TodoId id)) then
            htmlString "" next ctx
        else
            notFound next ctx

/// Demo endpoint for the topbar loading bar: waits 1.5 s, then returns an
/// HTML fragment (no <html> wrapper) for htmx to swap in.
let slowDemo : HttpHandler =
    fun next ctx ->
        task {
            do! Task.Delay 1500
            return! fragment (Views.slowDemoResult DateTime.Now) next ctx
        }

let webApp : HttpHandler =
    choose [
        GET >=> route "/todos" >=> todosPage
        GET >=> route "/todos/search" >=> searchTodos
        POST >=> route "/todos" >=> createTodo
        POST >=> route "/todos/validate/title" >=> validateTitleField
        POST >=> route "/todos/validate/due" >=> validateDueField
        GET >=> route "/todos/slow" >=> slowDemo
        GET >=> routef "/todos/%i/edit" editRow
        GET >=> routef "/todos/%i" showRow
        PUT >=> routef "/todos/%i" updateTodo
        POST >=> routef "/todos/%i/start" (transition (fun _ todo -> start DateTime.Now todo))
        POST >=> routef "/todos/%i/complete" (transition (fun _ todo -> complete DateTime.Now todo))
        POST >=> routef "/todos/%i/cancel" (transition (fun form todo -> cancel (form["reason"].ToString()) todo))
        DELETE >=> routef "/todos/%i" deleteTodo
    ]
