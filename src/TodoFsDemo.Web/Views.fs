module Views

open Giraffe.ViewEngine
open Giraffe.ViewEngine.Htmx
open Domain

let layout (content: XmlNode list) =
    html [] [
        head [] [
            title [] [ str "TodoFsDemo" ]
            script [
                _src "https://cdn.jsdelivr.net/npm/htmx.org@2.0.11/dist/htmx.min.js"
                _integrity "sha384-2OatzQy1H+Zd/IIrjr1TcuDGqLXeHhbooAyJY1KdQMKnr4LZ22k31GBLdYKHmVjg"
                _crossorigin "anonymous"
            ] []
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
