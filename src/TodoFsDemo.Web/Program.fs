open System
open Microsoft.AspNetCore.Builder
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Hosting
open Giraffe
open Serilog
open Serilog.Events

/// Log level for the per-request line: errors and 5xx as Error,
/// 4xx (e.g. 404 Not Found) as Warning, everything else as Information.
let private requestLogLevel =
    Func<Microsoft.AspNetCore.Http.HttpContext, float, exn, LogEventLevel>(fun ctx _ ex ->
        if not (isNull ex) || ctx.Response.StatusCode >= 500 then LogEventLevel.Error
        elif ctx.Response.StatusCode >= 400 then LogEventLevel.Warning
        else LogEventLevel.Information)

[<EntryPoint>]
let main args =
    // Bootstrap logger: logs startup failures before appsettings.json is loaded.
    Log.Logger <- LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger()

    try
        try
            let builder = WebApplication.CreateBuilder(args)

            // Serilog replaces the default logging; sinks and levels come from
            // the "Serilog" section of appsettings.json.
            builder.Host.UseSerilog(fun ctx services cfg ->
                cfg
                    .ReadFrom.Configuration(ctx.Configuration)
                    .ReadFrom.Services(services)
                    .Enrich.FromLogContext()
                |> ignore)
            |> ignore

            builder.Services.AddGiraffe() |> ignore
            let app = builder.Build()

            app.UseStaticFiles() |> ignore
            // After static files, so css/js requests are not logged.
            app.UseSerilogRequestLogging(fun opts -> opts.GetLevel <- requestLogLevel) |> ignore
            app.UseGiraffeErrorHandler App.errorHandler |> ignore
            app.UseGiraffe App.webApp

            app.Run()
            0
        with ex ->
            Log.Fatal(ex, "Host terminated unexpectedly")
            1
    finally
        Log.CloseAndFlush()
