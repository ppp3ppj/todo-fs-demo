module Views

open System
open Giraffe.ViewEngine
open Giraffe.ViewEngine.Htmx
open Domain
open Components

// Icons for the theme toggle; swap-off shows when unchecked, swap-on when checked.
let private lightIcon = iconWith "ri-sun-line" "swap-off size-8"
let private darkIcon = iconWith "ri-moon-line" "swap-on size-8"

/// daisyUI theme-controller using the swap component. The hidden checkbox
/// holds the state; `data-set-theme` lets theme-change persist the choice in
/// localStorage and restore it on page load.
let themeToggle =
    label [ _class "swap swap-rotate" ] [
        input [
            _type "checkbox"
            _value "dark"
            _class "theme-controller"
            attr "data-set-theme" ""
            attr "aria-label" "Toggle dark theme"
        ]
        lightIcon
        darkIcon
    ]

let layout (content: XmlNode list) =
    html [] [
        head [] [
            title [] [ str "TodoFsDemo" ]
            link [ _rel "stylesheet"; _href "/fonts/fonts.css" ]
            link [ _rel "stylesheet"; _href "/css/app.css" ]
            script [ _src "/js/app.js" ] []
        ]
        body [] [
            div [ _class "flex justify-end p-4" ] [ themeToggle ]
            yield! content
        ]
    ]

let statusText status = 
    match status with
    | Pending -> "Pending"
    | InProgress _ -> "In Progress"
    | Done _ -> "Done"
    | Cancelled reason -> $"Cancelled: {reason}"

let actionButton (url: string) (target: string) (label: string) = 
    button [ _class "btn btn-primary"; _hxPost url; _hxTarget target; _hxSwap "outerHTML" ] [ str label ]

/// Fragment returned by the slow demo endpoint (swapped in by htmx).
let slowDemoResult (now: DateTime) =
    let time = now.ToString("HH:mm:ss")

    p [ _id "demo-result"; _class "text-success" ] [
        icon "ri-check-line"
        str $" Loaded at {time}"
    ]

/// Sample htmx button to try the topbar loading bar: the server waits 1.5 s
/// (longer than the topbar's 400 ms show delay) before answering.
/// While the request runs htmx adds `htmx-request` to the button, which the
/// `htmx-request:` variants (see assets/app.css) use to show a spinner and
/// dim the button, like Phoenix's `phx-click-loading:` variants.
let private loadingBarDemo =
    div [ _class "flex items-center gap-4 p-4" ] [
        button [
            _class "btn btn-primary htmx-request:pointer-events-none htmx-request:opacity-70"
            _hxGet "/todos/slow"
            _hxTarget "#demo-result"
            _hxSwap "outerHTML"
        ] [
            iconWith "ri-refresh-line" "size-4 htmx-request:hidden"
            iconWith "ri-loader-4-line" "size-4 hidden htmx-request:inline-block motion-safe:animate-spin"
            str "Load slow data"
        ]
        p [ _id "demo-result"; _class "text-base-content/60" ] [
            str "Click the button to see the loading bar"
        ]
    ]

let home () =
    layout [
        h1 [] [ str "Todo List" ]
        loadingBarDemo
    ]
