module App


open Giraffe
open Giraffe.ViewEngine

let homePage : HttpHandler =
    warbler (fun _ -> htmlView (Views.home ())) 

let webApp : HttpHandler =
    choose [
        GET >=> route "/todos" >=> homePage
    ]