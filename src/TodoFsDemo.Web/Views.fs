module Views

open Giraffe.ViewEngine
open Giraffe.ViewEngine.Htmx
open Domain

// Remix Icon glyphs for the theme toggle (font loaded from /vendor/remixicon).
let private lightIcon =
    i [ _class "ri-sun-line swap-off text-3xl"
        attr "role" "img"
        attr "aria-label" "light" ] []

let private darkIcon =
    i [ _class "ri-moon-line swap-on text-3xl"
        attr "role" "img"
        attr "aria-label" "dark" ] []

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
            link [ _rel "stylesheet"; _href "/css/app.css" ]
            link [ _rel "stylesheet"; _href "/vendor/remixicon/remixicon.css" ]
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
    button [ _hxPost url; _hxTarget target; _hxSwap "outerHTML" ] [ str label ]

let home () =
    layout [
        h1 [] [ str "Todo List" ]
    ]
