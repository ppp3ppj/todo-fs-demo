module Views

open Giraffe.ViewEngine
open Giraffe.ViewEngine.Htmx
open Domain

let layout (content: XmlNode list) =
    html [] [
        head [] [
            title [] [ str "TodoFsDemo" ]
            link [ _rel "stylesheet"; _href "/css/app.css" ]
            script [ _src "/js/app.js" ] []
        ]
        body [] content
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
