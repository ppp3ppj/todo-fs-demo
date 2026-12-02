module App


open System
open System.Threading.Tasks
open Giraffe
open Giraffe.ViewEngine
open Microsoft.Extensions.Logging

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

let homePage : HttpHandler =
    warbler (fun _ -> htmlView (Views.home ()))

/// Demo endpoint for the topbar loading bar: waits 1.5 s, then returns an
/// HTML fragment (no <html> wrapper) for htmx to swap in.
let slowDemo : HttpHandler =
    fun next ctx ->
        task {
            do! Task.Delay 1500
            let fragment = Views.slowDemoResult DateTime.Now
            return! htmlString (RenderView.AsString.htmlNode fragment) next ctx
        }

let webApp : HttpHandler =
    choose [
        GET >=> route "/todos" >=> homePage
        GET >=> route "/todos/slow" >=> slowDemo    ]