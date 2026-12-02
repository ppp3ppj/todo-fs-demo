module Views

open Giraffe.ViewEngine
open Giraffe.ViewEngine.Htmx
open Domain

let private sunIcon =
    """<svg aria-label="sun" xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24"><g stroke-linejoin="round" stroke-linecap="round" stroke-width="2" fill="none" stroke="currentColor"><circle cx="12" cy="12" r="4"></circle><path d="M12 2v2"></path><path d="M12 20v2"></path><path d="m4.93 4.93 1.41 1.41"></path><path d="m17.66 17.66 1.41 1.41"></path><path d="M2 12h2"></path><path d="M20 12h2"></path><path d="m6.34 17.66-1.41 1.41"></path><path d="m19.07 4.93-1.41 1.41"></path></g></svg>"""

let private moonIcon =
    """<svg aria-label="moon" xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24"><g stroke-linejoin="round" stroke-linecap="round" stroke-width="2" fill="none" stroke="currentColor"><path d="M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9Z"></path></g></svg>"""

/// daisyUI theme-controller toggle. `data-set-theme` lets theme-change
/// persist the choice in localStorage and restore it on page load.
let themeToggle =
    label [ _class "toggle text-base-content" ] [
        input [
            _type "checkbox"
            _value "dark"
            _class "theme-controller"
            attr "data-set-theme" ""
            attr "aria-label" "Toggle dark theme"
        ]
        rawText sunIcon
        rawText moonIcon
    ]

let layout (content: XmlNode list) =
    html [] [
        head [] [
            title [] [ str "TodoFsDemo" ]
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
    button [ _hxPost url; _hxTarget target; _hxSwap "outerHTML" ] [ str label ]

let home () =
    layout [
        h1 [] [ str "Todo List" ]
    ]
