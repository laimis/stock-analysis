namespace web

open System
open System.Threading.Tasks
open System.Text.Json.Serialization
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Diagnostics
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.HttpOverrides
open Microsoft.AspNetCore.StaticFiles
open Microsoft.Extensions.Configuration
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.Logging
open Microsoft.Extensions.Primitives
open Hangfire
open web.Utils

type Program() =
    static member Main(args: string[]) =
        let builder = WebApplication.CreateBuilder(args)
        
        let configuration = builder.Configuration
        
        use loggerFactory = LoggerFactory.Create(fun loggingBuilder -> loggingBuilder.AddConsole() |> ignore)
        let logger = loggerFactory.CreateLogger(typeof<Program>.FullName)
        
        AuthHelper.Configure(configuration, builder.Services)
        DataProtection.configureDataProtection builder.Services configuration
        
        web.Jobs.addJobs configuration builder.Services logger
        
        builder.Services
            .AddControllers(fun o ->
                o.InputFormatters.Add(TextPlainInputFormatter())
            )
            .AddJsonOptions(fun o ->
                for type' in typeof<Program>.Assembly.GetTypes() do
                    if type'.IsSubclassOf(typeof<JsonConverter>) && not type'.IsAbstract then
                        let converter = Activator.CreateInstance(type') :?> JsonConverter
                        o.JsonSerializerOptions.Converters.Add(converter)
            ) |> ignore
        
        builder.Services.Configure<ForwardedHeadersOptions>(fun (options: ForwardedHeadersOptions) ->
            options.ForwardedHeaders <-
                ForwardedHeaders.XForwardedFor |||
                ForwardedHeaders.XForwardedProto
            
            options.KnownIPNetworks.Clear()
            options.KnownProxies.Clear()
        ) |> ignore
        
        builder.Services.AddHealthChecks()
            .AddCheck<HealthCheck>("storage based health check")
            |> ignore
        
        di.DIHelper.registerServices configuration builder.Services logger
        builder.Services.AddSingleton<CookieEvents>() |> ignore
        
        builder.Services.AddHttpContextAccessor() |> ignore
        builder.Services
            .AddMcpServer(fun options ->
                options.ServerInfo <-
                    ModelContextProtocol.Protocol.Implementation(
                        Name = "Nightingale Trading",
                        Title = "Nightingale Trading",
                        Version = "1.0.0",
                        Description = "Read-only access to your stock and option positions, transactions, account summary and price history",
                        WebsiteUrl = "https://app.nightingaletrading.com"
                    )
                options.ServerInstructions <- web.Mcp.McpInstructions.Text
            )
            .WithHttpTransport()
            .WithTools<web.Mcp.McpTools>()
        |> ignore
        
        let app = builder.Build()
        
        if app.Environment.IsDevelopment() then
            app.UseDeveloperExceptionPage() |> ignore
        else
            app.UseForwardedHeaders() |> ignore
            
            app.UseExceptionHandler(fun exceptionHandlerApp ->
                // Get a logger instance to record unhandled exceptions
                let logger = exceptionHandlerApp.ApplicationServices.GetRequiredService<ILogger<Program>>()
                
                exceptionHandlerApp.Run(fun context -> task {
                    context.Response.StatusCode <- StatusCodes.Status500InternalServerError
                    context.Response.ContentType <- "text/plain"

                    let feature = context.Features.Get<IExceptionHandlerFeature>()

                    match feature with
                    | null ->
                        logger.LogError("Unhandled exception occurred, but no exception feature was available.")
                    | _ when isNull feature.Error ->
                        logger.LogError("Unhandled exception occurred, but no exception detail was available.")
                    | _ ->
                        logger.LogError(feature.Error, "Unhandled exception occurred while processing the request.")

                    do! context.Response.WriteAsync("An unexpected error occurred. Please try again later.")
                })
            ) |> ignore
            
            app.UseHsts() |> ignore
        
        let staticFileExtensionProvider = FileExtensionContentTypeProvider()
        staticFileExtensionProvider.Mappings.[".avif"] <- "image/avif"
        
        let staticFileOptions = StaticFileOptions()
        staticFileOptions.ContentTypeProvider <- staticFileExtensionProvider
        staticFileOptions.OnPrepareResponse <- fun ctx ->
            if ctx.File.Name = "index.html" then
                ctx.Context.Response.Headers.["Cache-Control"] <- StringValues("no-cache, no-store")
                ctx.Context.Response.Headers.["Expires"] <- StringValues("-1")
        
        app.UseStaticFiles(staticFileOptions) |> ignore
        
        // consent page can't be shown inside of another site
        app.Use(Func<HttpContext, RequestDelegate, Task>(fun context next ->
            if context.Request.Path.StartsWithSegments(PathString "/oauth") then
                context.Response.Headers.XFrameOptions <- StringValues "DENY"
            next.Invoke context
        )) |> ignore
        
        app.UseRouting() |> ignore
        
        app.UseAuthentication() |> ignore
        app.UseAuthorization() |> ignore
        
        app.MapHealthChecks("/health") |> ignore
        app.MapMcp(web.McpAuth.Path).RequireAuthorization(web.McpAuth.PolicyName) |> ignore
        // streaming over GET is not supported, without this it would return index.html
        app.MapGet(web.McpAuth.Path, Func<IResult>(fun () -> Results.StatusCode StatusCodes.Status405MethodNotAllowed))
            .RequireAuthorization(web.McpAuth.PolicyName) |> ignore
        app.MapControllerRoute("default", "api/{controller=Home}/{action=Index}/{id?}") |> ignore
        app.MapHangfireDashboard("/hangfire", DashboardOptions(Authorization = [| MyAuthorizationFilter() |])) |> ignore
        app.MapFallbackToFile("index.html") |> ignore
        
        let appLogger = app.Services.GetRequiredService<ILogger<Program>>()
        web.Jobs.configureJobs app appLogger
        
        app.Run()

module Main =
    [<EntryPoint>]
    let main args =
        Program.Main(args)
        0
