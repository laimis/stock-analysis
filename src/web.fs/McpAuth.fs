/// Access tokens for the MCP endpoint. They are only accepted by the endpoint, and it accepts nothing else:
/// the login cookie does not work on it, and the tokens do not work on the rest of the API
module web.McpAuth

open System
open System.Collections.Generic
open System.Security.Cryptography
open System.Text
open System.Threading.Tasks
open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Authentication.JwtBearer
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.Configuration
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Hosting
open Microsoft.IdentityModel.JsonWebTokens
open Microsoft.IdentityModel.Tokens
open core.fs.Accounts
open web.Utils

[<Literal>]
let SchemeName = "Mcp"

[<Literal>]
let PolicyName = "McpAccess"

[<Literal>]
let Path = "/mcp"

[<Literal>]
let Scope = "read"

[<Literal>]
let private PublicUrl = "https://app.nightingaletrading.com"

let private audience = PublicUrl + Path

let accessTokenLifetime = TimeSpan.FromHours 1.0

/// outside of development this is fixed so that it can't be influenced by the request headers
let baseUrl (context: HttpContext) =
    let environment = context.RequestServices.GetRequiredService<IHostEnvironment>()
    match environment.IsDevelopment() with
    | true -> $"{context.Request.Scheme}://{context.Request.Host}"
    | false -> PublicUrl

/// purpose specific key derived from the data protection key, so the data protection key itself is not used for signing
let createSigningKey (configuration: IConfiguration) =
    let masterKey = DataProtection.getDataProtectionKeyOrFail configuration |> Encoding.UTF8.GetBytes
    let key = HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, 32, info = Encoding.UTF8.GetBytes "mcp-access-token")
    SymmetricSecurityKey key

let issueAccessToken (key: SymmetricSecurityKey) (userId: UserId) =
    let claims = Dictionary<string, obj>()
    claims[ID_CLAIM_NAME] <- (IdentifierHelper.getUserId userId).ToString()
    claims["scope"] <- Scope

    SecurityTokenDescriptor(
        Issuer = PublicUrl,
        Audience = audience,
        Expires = DateTime.UtcNow.Add accessTokenLifetime,
        Claims = claims,
        SigningCredentials = SigningCredentials(key, SecurityAlgorithms.HmacSha256)
    )
    |> JsonWebTokenHandler().CreateToken

let addScheme (key: SymmetricSecurityKey) (builder: AuthenticationBuilder) =
    builder.AddJwtBearer(SchemeName, fun options ->
        options.MapInboundClaims <- false
        options.TokenValidationParameters <- TokenValidationParameters(
            ValidIssuer = PublicUrl,
            ValidAudience = audience,
            IssuerSigningKey = key,
            ValidAlgorithms = [| SecurityAlgorithms.HmacSha256 |]
        )
        options.Events <- JwtBearerEvents(
            OnChallenge = fun context ->
                context.HandleResponse()
                let error = if isNull context.AuthenticateFailure then "" else "error=\"invalid_token\", "
                let metadata = $"{baseUrl context.HttpContext}/.well-known/oauth-protected-resource{Path}"
                context.Response.StatusCode <- StatusCodes.Status401Unauthorized
                context.Response.Headers.WWWAuthenticate <- $"Bearer {error}resource_metadata=\"{metadata}\", scope=\"{Scope}\""
                Task.CompletedTask
        )
    )
