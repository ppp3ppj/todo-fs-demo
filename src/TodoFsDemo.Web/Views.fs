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

// ---- Todos --------------------------------------------------------------

let private dateText (d: DateTime) = d.ToString("yyyy-MM-dd")
let private dateTimeText (d: DateTime) = d.ToString("yyyy-MM-dd HH:mm")

/// daisyUI badge (color + label) for a status.
let private statusBadge (status: TodoStatus) =
    let cls, label =
        match status with
        | Pending -> "badge-ghost", "Pending"
        | InProgress _ -> "badge-info", "In progress"
        | Done _ -> "badge-success", "Done"
        | Cancelled _ -> "badge-error", "Cancelled"

    span [ _class $"badge {cls}" ] [ str label ]

/// The extra line under the title: when it started/finished, or why it was cancelled.
let private statusDetail (status: TodoStatus) =
    match status with
    | Pending -> None
    | InProgress at -> Some $"Started {dateTimeText at}"
    | Done at -> Some $"Completed {dateTimeText at}"
    | Cancelled reason -> Some $"Reason: {reason}"

/// A small button that POSTs to `url` and replaces the todo row with the answer.
let private rowAction (todoId: int) (url: string) (cls: string) (iconNode: XmlNode) (text: string) =
    button [
        _type "button"
        _class $"btn btn-sm {cls} htmx-request:pointer-events-none htmx-request:opacity-70"
        _hxPost url
        _hxTarget $"#todo-{todoId}"
        _hxSwap "outerHTML"
    ] [ iconNode; str text ]

/// daisyUI modal (checkbox method, no JavaScript): the Cancel label ticks the
/// hidden checkbox, which opens the dialog. The form asks for the required reason.
let private cancelModal (todoId: int) =
    let modalId = $"cancel-{todoId}"

    [ input [ _type "checkbox"; _id modalId; _class "modal-toggle" ]
      div [ _class "modal"; attr "role" "dialog" ] [
          div [ _class "modal-box" ] [
              h3 [ _class "text-lg font-bold" ] [ str "Cancel this todo?" ]
              form [
                  _class "mt-4 flex flex-col gap-4"
                  _hxPost $"/todos/{todoId}/cancel"
                  _hxTarget $"#todo-{todoId}"
                  _hxSwap "outerHTML"
              ] [
                  input [
                      _type "text"
                      _name "reason"
                      _class "input w-full"
                      _placeholder "Reason (required)"
                      _required
                      attr "autocomplete" "off"
                  ]
                  div [ _class "modal-action" ] [
                      label [ _for modalId; _class "btn" ] [ str "Close" ]
                      button [ _type "submit"; _class "btn btn-error" ] [ str "Confirm cancel" ]
                  ]
              ]
          ]
          label [ _class "modal-backdrop"; _for modalId ] [ str "Close" ]
      ] ]

/// One todo as a list item. Only the actions the domain allows are shown;
/// `error` is a message from a rule that refused an action (e.g. a stale page).
/// This is also the fragment the todo endpoints send back to htmx.
let todoRow (todo: Todo) (error: string option) : XmlNode =
    let (TodoId id) = todo.Id

    let canCancel, mainAction =
        match todo.Status with
        | Pending ->
            true, [ rowAction id $"/todos/{id}/start" "btn-primary" (icon "ri-play-line") "Start" ]
        | InProgress _ ->
            true, [ rowAction id $"/todos/{id}/complete" "btn-success" (icon "ri-check-line") "Complete" ]
        | Done _ | Cancelled _ -> false, []

    let cancelButton =
        if canCancel then
            [ label [ _for $"cancel-{id}"; _class "btn btn-sm btn-outline btn-error" ] [
                  icon "ri-close-line"
                  str "Cancel"
              ] ]
        else
            []

    let deleteButton =
        button [
            _type "button"
            _class "btn btn-sm btn-ghost ml-auto"
            attr "hx-delete" $"/todos/{id}"
            attr "hx-confirm" "Delete this todo?"
            _hxTarget $"#todo-{id}"
            _hxSwap "outerHTML"
            attr "aria-label" "Delete"
        ] [ icon "ri-delete-bin-line"; str "Delete" ]

    let details =
        [ yield p [ _class "font-medium break-words" ] [ str todo.Title ]
          yield p [ _class "text-sm text-base-content/60" ] [ str $"Due {dateText todo.Due}" ]
          match statusDetail todo.Status with
          | Some detail -> yield p [ _class "text-sm text-base-content/60" ] [ str detail ]
          | None -> () ]

    let errorLine =
        match error with
        | Some message -> [ p [ _class "mt-2 text-sm text-error"; attr "role" "alert" ] [ str message ] ]
        | None -> []

    li [ _id $"todo-{id}"; _class "rounded-box border border-base-300 bg-base-200 p-4" ] [
        yield div [ _class "flex items-start justify-between gap-4" ] [ div [] details; statusBadge todo.Status ]
        yield div [ _class "mt-3 flex flex-wrap items-center gap-2" ] [
            yield! mainAction
            yield! cancelButton
            yield deleteButton
        ]
        yield! errorLine
        yield! (if canCancel then cancelModal id else [])
    ]

/// Add form. A refused todo (e.g. empty title) comes back with `HX-Retarget`
/// into #add-error; a created one is appended to #todo-list and the form is reset.
let private addForm =
    div [] [
        form [
            _class "flex flex-col gap-2 sm:flex-row"
            _hxPost "/todos"
            _hxTarget "#todo-list"
            _hxSwap "beforeend"
            attr
                "hx-on::after-request"
                "if (!event.detail.xhr.getResponseHeader('HX-Retarget')) { this.reset(); document.getElementById('add-error').textContent = '' }"
        ] [
            input [
                _type "text"
                _name "title"
                _class "input w-full"
                _placeholder "What needs doing?"
                attr "autocomplete" "off"
            ]
            input [ _type "date"; _name "due"; _class "input"; attr "aria-label" "Due date" ]
            button [ _type "submit"; _class "btn btn-primary htmx-request:opacity-70" ] [
                icon "ri-add-line"
                str "Add"
            ]
        ]
        p [ _id "add-error"; _class "mt-2 text-sm text-error"; attr "role" "alert" ] []
    ]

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
    div [ _class "flex items-center gap-4" ] [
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

/// The /todos page: add form, the list, and the loading-bar demo at the bottom.
let todosPage (todos: Todo list) =
    layout [
        main [ _class "mx-auto flex max-w-2xl flex-col gap-6 p-4" ] [
            h1 [ _class "text-3xl font-bold" ] [ str "Todo List" ]
            addForm
            // `peer` + `peer-empty:` shows the hint only while the list has no items.
            ul [ _id "todo-list"; _class "peer flex flex-col gap-3" ] [
                for todo in todos -> todoRow todo None
            ]
            p [ _class "hidden text-base-content/60 peer-empty:block" ] [ str "No todos yet. Add one above." ]
            div [ _class "divider" ] [ str "Loading bar demo" ]
            loadingBarDemo
        ]
    ]
