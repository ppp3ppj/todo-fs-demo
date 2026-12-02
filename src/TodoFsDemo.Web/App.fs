module App

open System
open System.Globalization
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

/// <input type="date"> posts yyyy-MM-dd.
let private parseDue (text: string) : Result<DateTime, string> =
    match DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None) with
    | true, date -> Ok date
    | _ -> Error "Due date is required"

// ---- Handlers -----------------------------------------------------------

let todosPage : HttpHandler =
    fun next ctx ->
        let todos = withDb ctx (fun conn -> TodoRepository.listAll conn |> orFail)
        htmlView (Views.todosPage todos) next ctx

/// POST /todos: answers with the new row, or with a message for #add-error.
let createTodo : HttpHandler =
    fun next ctx ->
        task {
            let! form = readForm ctx

            // The title is checked first so its message wins when both are wrong.
            let result =
                match create (TodoId 0) (form["title"].ToString()) DateTime.MinValue, parseDue (form["due"].ToString()) with
                | Error message, _
                | _, Error message -> Error message
                | Ok todo, Ok due -> Ok { todo with Due = due }

            match result with
            | Ok todo ->
                let stored = withDb ctx (fun conn -> TodoRepository.insert conn todo)
                return! fragment (Views.todoRow stored None) next ctx
            | Error message ->
                let refuse =
                    setHttpHeader "HX-Retarget" "#add-error"
                    >=> setHttpHeader "HX-Reswap" "innerHTML"
                    >=> fragment (str message)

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
            | Some(todo, error) -> return! fragment (Views.todoRow todo error) next ctx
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
        POST >=> route "/todos" >=> createTodo
        GET >=> route "/todos/slow" >=> slowDemo
        POST >=> routef "/todos/%i/start" (transition (fun _ todo -> start DateTime.Now todo))
        POST >=> routef "/todos/%i/complete" (transition (fun _ todo -> complete DateTime.Now todo))
        POST >=> routef "/todos/%i/cancel" (transition (fun form todo -> cancel (form["reason"].ToString()) todo))
        DELETE >=> routef "/todos/%i" deleteTodo
    ]
