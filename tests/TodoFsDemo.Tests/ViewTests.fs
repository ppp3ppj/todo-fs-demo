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
let ``the page has one filter form: search text plus a due date range`` () =
    let html = RenderView.AsString.htmlNode (Views.todosPage [] (DateTime(2026, 12, 2)))
    test <@ html |> has "id=\"filter-form\"" @>
    test <@ html |> has "hx-get=\"/todos/search\"" @>
    test <@ html |> has "hx-trigger=\"input delay:300ms, submit, reset delay:50ms\"" @>
    test <@ html |> has "hx-target=\"#todo-list\"" @>
    test <@ html |> has "hx-sync=\"this:replace\"" @>
    test <@ html |> has "id=\"search-spinner\"" @>
    // The three fields the server reads, and a reset button to clear them.
    test <@ html |> has "name=\"q\"" @>
    test <@ html |> has "name=\"from\"" @>
    test <@ html |> has "name=\"to\"" @>
    test <@ html |> has "type=\"reset\"" @>

[<Fact>]
let ``the date range sits in a Filters dropdown inside the form`` () =
    let html = RenderView.AsString.htmlNode (Views.todosPage [] (DateTime(2026, 12, 2)))
    // The page has two forms (add, filter): find the end of the filter form.
    let formEnd = html.IndexOf("</form>", html.IndexOf "id=\"filter-form\"")
    test <@ html |> has "<details class=\"dropdown dropdown-end\">" @>
    test <@ html |> has "Filters" @>
    // The dropdown (and so the date fields) must be inside the filter form to be sent with it.
    test <@ html.IndexOf "name=\"from\"" < formEnd @>

[<Fact>]
let ``the dropdown offers one checkbox per status, with the stored values`` () =
    let html = RenderView.AsString.htmlNode (Views.todosPage [] (DateTime(2026, 12, 2)))

    for value in [ "pending"; "in_progress"; "done"; "cancelled" ] do
        test <@ html |> has $"name=\"status\" value=\"{value}\"" @>

    test <@ html |> has "type=\"checkbox\"" @>
    test <@ Views.statusOptions |> List.map fst = [ "pending"; "in_progress"; "done"; "cancelled" ] @>

[<Fact>]
let ``changes re-run the filter and send the filter fields with them`` () =
    let html = RenderView.AsString.htmlNode (Views.todosPage [] (DateTime(2026, 12, 2)))
    // The filter form searches again when the server says a todo changed...
    test <@ html |> has "todos-changed from:body" @>
    // ...and the list (rows) and the add form send the filter fields along with their requests.
    test <@ (html.Split "hx-include=\"#filter-form\"").Length - 1 = 2 @>

[<Fact>]
let ``the filter badge shows the number of active filters`` () =
    let off = RenderView.AsString.htmlNode (Views.filterBadge 0)
    let on = RenderView.AsString.htmlNode (Views.filterBadge 2)
    test <@ off |> has "hidden" && not (off |> has "badge-primary") @>
    test <@ on |> has "badge-primary" && on |> has ">2<" @>
    test <@ on |> has "id=\"filter-badge\"" && on |> has "hx-swap-oob=\"true\"" @>

[<Fact>]
let ``the no-match row shows the encoded search text`` () =
    let html = RenderView.AsString.htmlNode (Views.noMatches "<b>x</b>")
    test <@ html |> has "No todos match" @>
    test <@ html |> has "&lt;b&gt;" @>
    test <@ not (html |> has "<b>x") @>

[<Fact>]
let ``only open todos have an Edit button`` () =
    for status in [ Pending; InProgress at ] do
        test <@ render (todoWith status) None |> has "hx-get=\"/todos/7/edit\"" @>

    for status in [ Done at; Cancelled "x" ] do
        test <@ not (render (todoWith status) None |> has "/todos/7/edit") @>

let renderEdit values errors =
    RenderView.AsString.htmlNode (Views.todoEditRow (todoWith Pending) values errors)

[<Fact>]
let ``the edit row is a form prefilled with the current values`` () =
    let html = renderEdit (Views.editValues (todoWith Pending)) Views.noErrors
    test <@ html |> has "id=\"todo-7\"" @>
    test <@ html |> has "hx-put=\"/todos/7\"" @>
    test <@ html |> has "value=\"Write slides\"" @>
    test <@ html |> has "value=\"2026-11-30\"" @>
    test <@ html |> has "hx-get=\"/todos/7\"" @>
    test <@ html |> has "Save" @>

[<Fact>]
let ``fields validate inline against their form's scope`` () =
    let html = renderEdit (Views.editValues (todoWith Pending)) Views.noErrors
    test <@ html |> has "hx-post=\"/todos/validate/title?scope=edit-7\"" @>
    test <@ html |> has "hx-post=\"/todos/validate/due?scope=edit-7\"" @>
    test <@ html |> has "id=\"edit-7-title\"" @>
    test <@ html |> has "keyup delay:300ms changed" @>

[<Fact>]
let ``a field with an error shows the message and the error style`` () =
    let html = RenderView.AsString.htmlNode (Views.titleField "add" "" (Some "Title is required"))
    test <@ html |> has "Title is required" @>
    test <@ html |> has "input-error" @>
    test <@ html |> has "aria-invalid=\"true\"" @>

[<Fact>]
let ``a valid field shows no message`` () =
    let html = RenderView.AsString.htmlNode (Views.dueField "add" "2026-12-24" None)
    test <@ not (html |> has "role=\"alert\"") @>
    test <@ not (html |> has "input-error") @>

[<Fact>]
let ``the add form starts with the given date and no title`` () =
    let values: Views.FormValues = { TitleText = ""; DueText = Views.dateText (DateTime(2026, 12, 2)) }
    let html = RenderView.AsString.htmlNode (Views.addForm values Views.noErrors)

    test <@ html |> has "id=\"add-form\"" @>
    test <@ html |> has "value=\"2026-12-02\"" @>
    test <@ html |> has "hx-post=\"/todos\"" @>

[<Fact>]
let ``the fresh add form for a created todo is an out-of-band swap`` () =
    let html = RenderView.AsString.htmlNode (Views.freshAddFormOob (DateTime(2026, 12, 2)))
    test <@ html |> has "hx-swap-oob=\"true\"" @>
    test <@ html |> has "id=\"add-form\"" @>

[<Fact>]
let ``every todo can be deleted`` () =
    for status in [ Pending; InProgress at; Done at; Cancelled "x" ] do
        test <@ render (todoWith status) None |> has "hx-delete=\"/todos/7\"" @>

[<Fact>]
let ``delete asks for confirmation in a modal, not the browser dialog`` () =
    for status in [ Pending; InProgress at; Done at; Cancelled "x" ] do
        let html = render (todoWith status) None
        test <@ html |> has "for=\"delete-7\"" @>
        test <@ html |> has "id=\"delete-7\"" && html |> has "modal-toggle" @>
        test <@ html |> has "Confirm delete" @>
        test <@ not (html |> has "hx-confirm") @>

[<Fact>]
let ``deleting waits for the row to fade out`` () =
    let html = render (todoWith Pending) None
    test <@ html |> has "hx-swap=\"outerHTML swap:1s\"" @>
    test <@ html |> has "duration-1000" @>
    test <@ html |> has "htmx-swapping:opacity-0" @>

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
