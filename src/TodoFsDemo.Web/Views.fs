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

/// yyyy-MM-dd: also the value format of <input type="date">.
let dateText (d: DateTime) = d.ToString("yyyy-MM-dd")
let private dateTimeText (d: DateTime) = d.ToString("yyyy-MM-dd HH:mm")

/// What the user typed in a todo form (raw text, before validation).
type FormValues = { TitleText: string; DueText: string }

/// Messages shown next to the fields (None = the field is fine).
type FormErrors = { TitleError: string option; DueError: string option }

let noErrors = { TitleError = None; DueError = None }

/// One form field with htmx inline validation (https://htmx.org/examples/inline-validation/).
/// The wrapper div is the htmx target, so a validate request replaces the whole field
/// (input + message) with the server's answer. The input id is unique per form
/// (`scope` = "add" or "edit-<id>"): htmx keeps focus and caret only for elements with an id.
let private field
    (scope: string)
    (name: string)
    (inputType: string)
    (labelText: string)
    (trigger: string)
    (wrapperClass: string)
    (extra: XmlAttribute list)
    (value: string)
    (error: string option)
    : XmlNode =
    let inputId = $"{scope}-{name}"
    let errorId = $"{inputId}-error"

    div [ _class $"flex flex-col gap-1 {wrapperClass}"; _hxTarget "this"; _hxSwap "outerHTML" ] [
        yield label [ _for inputId; _class "text-sm font-medium" ] [ str labelText ]
        yield
            input [
                yield _id inputId
                yield _name name
                yield _type inputType
                yield _value value
                yield _class (if error.IsSome then "input w-full input-error" else "input w-full")
                yield attr "hx-post" $"/todos/validate/{name}?scope={scope}"
                yield attr "hx-trigger" trigger
                yield! extra
                if error.IsSome then
                    yield attr "aria-invalid" "true"
                    yield attr "aria-describedby" errorId
            ]
        match error with
        | Some message -> yield p [ _id errorId; _class "text-sm text-error"; attr "role" "alert" ] [ str message ]
        | None -> ()
    ]

let titleField (scope: string) (value: string) (error: string option) =
    field
        scope "title" "text" "Title" "change, keyup delay:300ms changed" "flex-1"
        [ _placeholder "What needs doing?"; attr "autocomplete" "off" ]
        value
        error

let dueField (scope: string) (value: string) (error: string option) =
    field scope "due" "date" "Due date" "change" "sm:w-48" [] value error

// `htmx-swapping:` is set on a row while it is being deleted (see the Delete button's
// `swap:1s`): the row fades out first, like htmx's "delete row" example.
// duration-1000 must match the swap delay.
let private rowClass =
    "rounded-box border border-base-300 bg-base-200 p-4 "
    + "transition-opacity duration-1000 ease-out htmx-swapping:pointer-events-none htmx-swapping:opacity-0"

let private formRowClass = "flex flex-col gap-3 sm:flex-row sm:items-start"

/// The add form. A refused submit re-renders it with the typed values and messages
/// (see App.createTodo); a created todo replaces it with a fresh one (`addFormOob`).
let private addFormWith (extra: XmlAttribute list) (values: FormValues) (errors: FormErrors) : XmlNode =
    form [
        yield _id "add-form"
        yield _class formRowClass
        yield _hxPost "/todos"
        yield _hxTarget "#todo-list"
        yield _hxSwap "beforeend"
        // Send the filter bar's fields too, so the server knows whether a filter is on.
        yield attr "hx-include" "#filter-form"
        yield! extra
    ] [
        titleField "add" values.TitleText errors.TitleError
        dueField "add" values.DueText errors.DueError
        // sm:mt-6 lines the button up with the inputs (the labels sit above them).
        button [ _type "submit"; _class "btn btn-primary sm:mt-6 htmx-request:opacity-70" ] [
            icon "ri-add-line"
            str "Add"
        ]
    ]

let addForm (values: FormValues) (errors: FormErrors) = addFormWith [] values errors

/// An empty add form (date = today) to send along with a new row: `hx-swap-oob`
/// makes htmx swap it in place of the current #add-form, outside the normal target.
let freshAddFormOob (today: DateTime) =
    addFormWith [ attr "hx-swap-oob" "true" ] { TitleText = ""; DueText = dateText today } noErrors

/// The form values that start an edit: the todo's current title and due date.
let editValues (todo: Todo) : FormValues =
    { TitleText = todo.Title; DueText = dateText todo.Due }

/// A todo row in edit mode: the same two fields with inline validation, prefilled.
let todoEditRow (todo: Todo) (values: FormValues) (errors: FormErrors) : XmlNode =
    let (TodoId id) = todo.Id
    let scope = $"edit-{id}"

    li [ _id $"todo-{id}"; _class rowClass ] [
        form [ _class "flex flex-col gap-3"; attr "hx-put" $"/todos/{id}"; _hxTarget $"#todo-{id}"; _hxSwap "outerHTML" ] [
            div [ _class formRowClass ] [
                titleField scope values.TitleText errors.TitleError
                dueField scope values.DueText errors.DueError
            ]
            div [ _class "flex gap-2" ] [
                button [ _type "submit"; _class "btn btn-sm btn-primary" ] [ icon "ri-save-line"; str "Save" ]
                button [
                    _type "button"
                    _class "btn btn-sm"
                    _hxGet $"/todos/{id}"
                    _hxTarget $"#todo-{id}"
                    _hxSwap "outerHTML"
                ] [ icon "ri-close-line"; str "Cancel" ]
            ]
        ]
    ]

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

/// daisyUI modal (checkbox method) that asks before a todo is deleted. The Delete label
/// opens it; only the confirm button sends the DELETE request. The row fades out
/// while htmx waits (see rowClass), then it is removed.
let private deleteModal (todoId: int) (title: string) =
    let modalId = $"delete-{todoId}"

    [ input [ _type "checkbox"; _id modalId; _class "modal-toggle" ]
      div [ _class "modal"; attr "role" "dialog" ] [
          div [ _class "modal-box" ] [
              h3 [ _class "text-lg font-bold" ] [ str "Delete this todo?" ]
              p [ _class "mt-4 font-medium break-words" ] [ str title ]
              p [ _class "mt-1 text-sm text-base-content/60" ] [ str "This cannot be undone." ]
              div [ _class "modal-action" ] [
                  label [ _for modalId; _class "btn" ] [ str "Close" ]
                  button [
                      _type "button"
                      _class "btn btn-error"
                      attr "hx-delete" $"/todos/{todoId}"
                      _hxTarget $"#todo-{todoId}"
                      // Wait 1 s before removing the row, so it can fade out (see rowClass).
                      _hxSwap "outerHTML swap:1s"
                  ] [ str "Confirm delete" ]
              ]
          ]
          label [ _class "modal-backdrop"; _for modalId ] [ str "Close" ]
      ] ]

/// One todo as a list item. Only the actions the domain allows are shown;
/// `error` is a message from a rule that refused an action (e.g. a stale page).
/// This is also the fragment the todo endpoints send back to htmx.
let todoRow (todo: Todo) (error: string option) : XmlNode =
    let (TodoId id) = todo.Id

    // Open todos (pending / in progress) can be edited and cancelled; finished ones cannot.
    let isOpen, mainAction =
        match todo.Status with
        | Pending ->
            true, [ rowAction id $"/todos/{id}/start" "btn-primary" (icon "ri-play-line") "Start" ]
        | InProgress _ ->
            true, [ rowAction id $"/todos/{id}/complete" "btn-success" (icon "ri-check-line") "Complete" ]
        | Done _ | Cancelled _ -> false, []

    let editButton =
        if isOpen then
            [ button [
                  _type "button"
                  _class "btn btn-sm btn-outline"
                  _hxGet $"/todos/{id}/edit"
                  _hxTarget $"#todo-{id}"
                  _hxSwap "outerHTML"
              ] [ icon "ri-edit-line"; str "Edit" ] ]
        else
            []

    let cancelButton =
        if isOpen then
            [ label [ _for $"cancel-{id}"; _class "btn btn-sm btn-outline btn-error" ] [
                  icon "ri-close-line"
                  str "Cancel"
              ] ]
        else
            []

    let deleteButton =
        label [ _for $"delete-{id}"; _class "btn btn-sm btn-ghost ml-auto" ] [
            icon "ri-delete-bin-line"
            str "Delete"
        ]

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

    li [ _id $"todo-{id}"; _class rowClass ] [
        yield div [ _class "flex items-start justify-between gap-4" ] [ div [] details; statusBadge todo.Status ]
        yield div [ _class "mt-3 flex flex-wrap items-center gap-2" ] [
            yield! mainAction
            yield! editButton
            yield! cancelButton
            yield deleteButton
        ]
        yield! errorLine
        yield! (if isOpen then cancelModal id else [])
        yield! deleteModal id todo.Title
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

/// Active search + due date range (https://htmx.org/examples/active-search/). The three
/// fields (title text `q`, due `from`, due `to`) are one GET form, so every request carries
/// all of them and the filters combine. The form is the htmx element:
/// - `input delay:300ms` waits until you stop typing (the `input` event of any field bubbles
///   up to the form; a date picker fires it too), so fast typing sends one request.
/// - `submit` stops Enter from reloading the page; `reset delay:50ms` makes the Clear button
///   (a reset button) reload the full list once the fields are empty.
/// - `hx-sync="this:replace"` aborts a request still in flight when a newer one starts.
/// - `hx-indicator` puts `htmx-request` on the spinner, which the `htmx-request:` variants show.
/// The statuses a todo can be filtered by: (value sent in the query, label shown).
/// The values are the ones stored in the database's `status` column.
let statusOptions : (string * string) list =
    [ "pending", "Pending"
      "in_progress", "In progress"
      "done", "Done"
      "cancelled", "Cancelled" ]

/// How many filters are set in the dropdown (each date, and the status group as one),
/// shown on the Filters button while its panel is closed.
/// Every search answer also carries one of these (`hx-swap-oob` makes htmx swap it in
/// place of the current badge, outside the normal target), so it stays up to date.
let filterBadge (activeFilters: int) : XmlNode =
    span [
        _id "filter-badge"
        _class (if activeFilters > 0 then "badge badge-primary badge-sm" else "hidden")
        attr "hx-swap-oob" "true"
    ] [ str (string activeFilters) ]

/// The layout: the search box is always visible; the due date range lives in a daisyUI
/// dropdown (a <details> element, so no JavaScript) behind a "Filters" button. The dropdown
/// is inside the form, so its fields are sent with every request too.
let private filterBar =
    form [
        _id "filter-form"
        _class "flex items-center gap-2"
        _hxGet "/todos/search"
        // `todos-changed` is sent by the server (HX-Trigger-After-Swap) after a todo was added,
        // edited, started, completed or cancelled while a filter is on: the list is searched
        // again, so a todo that no longer matches (or a new one that does not) leaves the list.
        attr "hx-trigger" "input delay:300ms, submit, reset delay:50ms, todos-changed from:body"
        _hxTarget "#todo-list"
        _hxSwap "innerHTML"
        attr "hx-sync" "this:replace"
        attr "hx-indicator" "#search-spinner"
    ] [
        label [ _class "input flex-1" ] [
            icon "ri-search-line"
            input [
                _type "search"
                _name "q"
                _class "grow"
                _placeholder "Search todos"
                attr "aria-label" "Search todos"
                attr "autocomplete" "off"
            ]
            span [ _id "search-spinner"; _class "hidden htmx-request:inline-block" ] [
                iconWith "ri-loader-4-line" "size-4 motion-safe:animate-spin"
            ]
        ]
        tag "details" [ _class "dropdown dropdown-end" ] [
            tag "summary" [ _class "btn" ] [
                icon "ri-filter-3-line"
                str "Filters"
                filterBadge 0
            ]
            div [
                _class "dropdown-content z-10 mt-2 flex w-72 flex-col gap-3 rounded-box border border-base-300 bg-base-100 p-4 shadow-lg"
            ] [
                p [ _class "text-sm font-medium" ] [ str "Due date" ]
                label [ _class "input w-full" ] [
                    span [ _class "label" ] [ str "From" ]
                    input [ _type "date"; _name "from"; attr "aria-label" "Due from" ]
                ]
                label [ _class "input w-full" ] [
                    span [ _class "label" ] [ str "To" ]
                    input [ _type "date"; _name "to"; attr "aria-label" "Due until" ]
                ]
                p [ _class "text-sm font-medium" ] [ str "Status" ]
                // Several can be ticked; none ticked means "any status".
                div [ _class "grid grid-cols-2 gap-2" ] [
                    for value, text in statusOptions ->
                        label [ _class "flex cursor-pointer items-center gap-2 text-sm" ] [
                            input [ _type "checkbox"; _name "status"; _value value; _class "checkbox checkbox-sm" ]
                            str text
                        ]
                ]
                button [ _type "reset"; _class "btn btn-ghost btn-sm self-end" ] [
                    icon "ri-close-line"
                    str "Clear"
                ]
            ]
        ]
    ]

/// Shown in the list when the filters find nothing; `description` says which filters
/// were used (for example `"milk", due from 2026-12-01`).
let noMatches (description: string) : XmlNode =
    li [ _class "px-1 text-base-content/60" ] [ str $"No todos match {description}." ]

/// The /todos page: add form (date defaults to `today`), the list, and the
/// loading-bar demo at the bottom.
let todosPage (todos: Todo list) (today: DateTime) =
    layout [
        main [ _class "mx-auto flex max-w-2xl flex-col gap-6 p-4" ] [
            h1 [ _class "text-3xl font-bold" ] [ str "Todo List" ]
            addForm { TitleText = ""; DueText = dateText today } noErrors
            filterBar
            // `peer` + `peer-empty:` shows the hint only while the list has no items.
            // `hx-include` is inherited: every row button/form also sends the filter bar's fields
            // (q, from, to, status), which is how the server knows a filter is on.
            ul [ _id "todo-list"; _class "peer flex flex-col gap-3"; attr "hx-include" "#filter-form" ] [
                for todo in todos -> todoRow todo None
            ]
            p [ _class "hidden text-base-content/60 peer-empty:block" ] [ str "No todos yet. Add one above." ]
            div [ _class "divider" ] [ str "Loading bar demo" ]
            loadingBarDemo
        ]
    ]
