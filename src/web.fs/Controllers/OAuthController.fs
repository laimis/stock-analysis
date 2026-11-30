namespace web.Controllers

open System.Threading.Tasks
open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open Microsoft.IdentityModel.Tokens
open core.fs.OAuth
open web
open web.Utils

[<CLIMutable>]
type ClientRegistrationRequest =
    {
        client_name: string
        redirect_uris: string array
    }

/// Lets MCP clients get access tokens on behalf of the user
[<ApiController>]
[<Route("api/[controller]")>]
type OAuthController(handler: OAuthHandler, signingKey: SymmetricSecurityKey) =
    inherit ControllerBase()

    member private this.OAuthError(error: string) =
        this.BadRequest {| error = error |} :> ActionResult

    member private this.TokenResponse(result: Result<IssuedGrant, string>) =
        match result with
        | Error error -> this.OAuthError error
        | Ok grant ->
            this.Ok {|
                access_token = McpAuth.issueAccessToken signingKey grant.UserId
                token_type = "Bearer"
                expires_in = int McpAuth.accessTokenLifetime.TotalSeconds
                refresh_token = grant.RefreshToken
                scope = McpAuth.Scope
            |}

    /// clients ask for it with or without the path of the MCP endpoint
    [<HttpGet("/.well-known/oauth-protected-resource/{path?}")>]
    member this.ProtectedResourceMetadata() =
        let baseUrl = McpAuth.baseUrl this.HttpContext
        this.Ok {|
            resource = baseUrl + McpAuth.Path
            authorization_servers = [| baseUrl |]
            scopes_supported = [| McpAuth.Scope |]
            bearer_methods_supported = [| "header" |]
        |}

    [<HttpGet("/.well-known/oauth-authorization-server")>]
    member this.AuthorizationServerMetadata() =
        let baseUrl = McpAuth.baseUrl this.HttpContext
        this.Ok {|
            issuer = baseUrl
            authorization_endpoint = $"{baseUrl}/api/oauth/authorize"
            token_endpoint = $"{baseUrl}/api/oauth/token"
            registration_endpoint = $"{baseUrl}/api/oauth/register"
            response_types_supported = [| "code" |]
            grant_types_supported = [| "authorization_code"; "refresh_token" |]
            code_challenge_methods_supported = [| "S256" |]
            token_endpoint_auth_methods_supported = [| "none" |]
            scopes_supported = [| McpAuth.Scope |]
            authorization_response_iss_parameter_supported = true
        |}

    /// otherwise clients that probe for other metadata documents would get index.html back
    [<HttpGet("/.well-known/{**path}")>]
    member this.UnknownMetadata() = this.NotFound()

    [<HttpPost("register")>]
    member this.Register([<FromBody>] request: ClientRegistrationRequest) : Task<ActionResult> = task {
        let! result = handler.Register { ClientName = request.client_name; RedirectUris = request.redirect_uris }
        match result with
        | Error error -> return this.OAuthError error
        | Ok client ->
            return this.StatusCode(201, {|
                client_id = client.ClientId
                client_id_issued_at = client.CreatedAt.ToUnixTimeSeconds()
                client_name = client.ClientName
                redirect_uris = client.RedirectUris
                grant_types = [| "authorization_code"; "refresh_token" |]
                response_types = [| "code" |]
                token_endpoint_auth_method = "none"
            |}) :> ActionResult
    }

    /// consent page takes care of making sure that the user is logged in
    [<HttpGet("authorize")>]
    member this.Authorize() : Task<ActionResult> = task {
        let parameter (name: string) = this.Request.Query[name].ToString()
        let redirectUri = parameter "redirect_uri"

        let! client = handler.GetClient (parameter "client_id") redirectUri
        match client with
        | Error error -> return this.OAuthError error
        | Ok _ ->
            let redirectWithError error =
                let url =
                    redirectUri
                    |> RedirectUri.append ["error", error; "state", parameter "state"; "iss", McpAuth.baseUrl this.HttpContext]
                this.Redirect url :> ActionResult

            if parameter "response_type" <> "code" then
                return redirectWithError "unsupported_response_type"
            elif parameter "code_challenge" = "" || parameter "code_challenge_method" <> "S256" then
                return redirectWithError OAuthErrors.InvalidRequest
            else
                return this.Redirect $"/oauth/consent{this.Request.QueryString}"
    }

    [<HttpGet("client")>]
    [<Authorize>]
    member this.Client([<FromQuery>] clientId: string, [<FromQuery>] redirectUri: string) : Task<ActionResult> = task {
        let! client = handler.GetClient clientId redirectUri
        match client with
        | Error error -> return this.OAuthError error
        | Ok client ->
            return this.Ok {|
                name = client.ClientName
                redirectHost = RedirectUri.host redirectUri
                isLocal = RedirectUri.isLoopback redirectUri
            |}
    }

    [<HttpPost("consent")>]
    [<Authorize>]
    member this.Consent([<FromBody>] command: Consent) : Task<ActionResult> = task {
        let! result = handler.HandleConsent (this.User.Identifier()) (McpAuth.baseUrl this.HttpContext) command
        match result with
        | Error error -> return this.OAuthError error
        | Ok url -> return this.Ok {| redirectUrl = url |}
    }

    [<HttpPost("token")>]
    member this.Token() : Task<ActionResult> = task {
        this.Response.Headers.CacheControl <- "no-store"

        match this.Request.HasFormContentType with
        | false -> return this.OAuthError OAuthErrors.InvalidRequest
        | true ->
            let! form = this.Request.ReadFormAsync()
            let parameter (name: string) = form[name].ToString()

            match parameter "grant_type" with
            | "authorization_code" ->
                let! result =
                    handler.Handle {
                        Code = parameter "code"
                        CodeVerifier = parameter "code_verifier"
                        ClientId = parameter "client_id"
                        RedirectUri = parameter "redirect_uri"
                    }
                return this.TokenResponse result
            | "refresh_token" ->
                let! result =
                    handler.Handle {
                        RefreshToken = parameter "refresh_token"
                        RefreshGrant.ClientId = parameter "client_id"
                    }
                return this.TokenResponse result
            | _ -> return this.OAuthError "unsupported_grant_type"
    }
