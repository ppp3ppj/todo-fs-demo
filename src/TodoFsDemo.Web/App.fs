module App


open System
open System.Threading.Tasks
open Giraffe
open Giraffe.ViewEngine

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
        GET >=> route "/todos/slow" >=> slowDemo
    ]