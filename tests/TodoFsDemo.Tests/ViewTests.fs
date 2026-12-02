module ViewTests

open System
open Xunit
open Swensen.Unquote
open Giraffe.ViewEngine
open Domain

let at = DateTime(2026, 11, 26, 9, 30, 0)

let todoWith status =
    { Id = TodoId 7
      Title = "Write slides"
      Due = DateTime(2026, 11, 30)
      Status = status }

let render todo error =
    RenderView.AsString.htmlNode (Views.todoRow todo error)

let has (needle: string) (html: string) = html.Contains needle

[<Fact>]
let ``a pending todo can be started and cancelled, not completed`` () =
    let html = render (todoWith Pending) None
    test <@ html |> has "/todos/7/start" @>
    test <@ html |> has "/todos/7/cancel" @>
    test <@ not (html |> has "/todos/7/complete") @>

[<Fact>]
let ``an in-progress todo can be completed and cancelled, not started`` () =
    let html = render (todoWith (InProgress at)) None
    test <@ html |> has "/todos/7/complete" @>
    test <@ html |> has "/todos/7/cancel" @>
    test <@ not (html |> has "/todos/7/start") @>
    test <@ html |> has "Started 2026-11-26 09:30" @>

[<Fact>]
let ``finished and cancelled todos have no status actions`` () =
    for status in [ Done at; Cancelled "Changed my mind" ] do
        let html = render (todoWith status) None
        test <@ not (html |> has "/start") @>
        test <@ not (html |> has "/complete") @>
        test <@ not (html |> has "/cancel") @>

[<Fact>]
let ``every todo can be deleted`` () =
    for status in [ Pending; InProgress at; Done at; Cancelled "x" ] do
        test <@ render (todoWith status) None |> has "hx-delete=\"/todos/7\"" @>

[<Fact>]
let ``the cancel reason and an error message are shown`` () =
    test <@ render (todoWith (Cancelled "Changed my mind")) None |> has "Reason: Changed my mind" @>
    test <@ render (todoWith Pending) (Some "Already started") |> has "Already started" @>

[<Fact>]
let ``the row has the id the htmx swaps target`` () =
    test <@ render (todoWith Pending) None |> has "id=\"todo-7\"" @>

[<Fact>]
let ``titles are HTML-encoded`` () =
    let todo = { todoWith Pending with Title = "<script>alert(1)</script>" }
    let html = render todo None
    test <@ not (html |> has "<script>alert(1)") @>
    test <@ html |> has "&lt;script&gt;" @>
