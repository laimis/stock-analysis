namespace core.fs.OAuth

open System
open System.Security.Cryptography
open System.Text
open core.fs
open core.fs.Accounts
open core.fs.Adapters.Storage

/// errors defined by the OAuth specification
module OAuthErrors =
    [<Literal>]
    let InvalidRequest = "invalid_request"
    [<Literal>]
    let InvalidClient = "invalid_client"
    [<Literal>]
    let InvalidClientMetadata = "invalid_client_metadata"
    [<Literal>]
    let InvalidRedirectUri = "invalid_redirect_uri"
    [<Literal>]
    let InvalidGrant = "invalid_grant"
    [<Literal>]
    let AccessDenied = "access_denied"

module RedirectUri =

    let private tryParse (value: string) =
        match Uri.TryCreate(value, UriKind.Absolute) with
        | true, uri -> Some uri
        | _ -> None

    let isLoopback (value: string) =
        match tryParse value with
        | Some uri -> uri.Scheme = Uri.UriSchemeHttp && uri.IsLoopback
        | None -> false

    let host (value: string) =
        match tryParse value with
        | Some uri -> uri.Host
        | None -> ""

    /// https or loopback http only, anything else (javascript: for example) is not safe to redirect to
    let isAllowed (value: string) =
        match tryParse value with
        | Some uri -> (uri.Scheme = Uri.UriSchemeHttps || isLoopback value) && uri.Fragment = "" && uri.UserInfo = ""
        | None -> false

    /// exact match, except that native clients pick a port at runtime so it is ignored for loopback
    let matches (registered: string) (requested: string) =
        match registered = requested, tryParse registered, tryParse requested with
        | true, _, _ -> true
        | false, Some r, Some q when isLoopback registered && isLoopback requested && isAllowed requested ->
            r.Host = q.Host && r.PathAndQuery = q.PathAndQuery
        | _ -> false

    let append (parameters: (string * string) list) (redirectUri: string) =
        let query =
            parameters
            |> List.filter (fun (_, value) -> String.IsNullOrEmpty value |> not)
            |> List.map (fun (name, value) -> $"{name}={Uri.EscapeDataString value}")
            |> String.concat "&"

        let separator = if redirectUri.Contains '?' then "&" else "?"
        $"{redirectUri}{separator}{query}"

module OAuthTokens =

    let private base64Url (bytes: byte array) =
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')

    let generate () = RandomNumberGenerator.GetBytes 32 |> base64Url

    let hash (token: string) =
        token |> Encoding.UTF8.GetBytes |> SHA256.HashData |> Convert.ToHexString

    let codeChallenge (codeVerifier: string) =
        codeVerifier |> Encoding.ASCII.GetBytes |> SHA256.HashData |> base64Url

type RegisterClient = { ClientName: string; RedirectUris: string array }

[<CLIMutable>]
type Consent =
    {
        ClientId: string
        RedirectUri: string
        CodeChallenge: string
        CodeChallengeMethod: string
        State: string
        Approved: bool
    }

type ExchangeCode =
    {
        Code: string
        CodeVerifier: string
        ClientId: string
        RedirectUri: string
    }

type RefreshGrant = { RefreshToken: string; ClientId: string }

type IssuedGrant = { UserId: UserId; RefreshToken: string }

type OAuthHandler(storage: IOAuthStorage, accounts: IAccountStorage) =

    let codeLifetime = TimeSpan.FromMinutes 5.0
    let refreshTokenLifetime = TimeSpan.FromDays 30.0

    let anyBlank = List.exists String.IsNullOrWhiteSpace

    let refreshToken rawToken grantId userId clientId : OAuthRefreshToken =
        {
            TokenHash = OAuthTokens.hash rawToken
            GrantId = grantId
            UserId = userId
            ClientId = clientId
            ExpiresAt = DateTimeOffset.UtcNow.Add refreshTokenLifetime
        }

    interface IApplicationService

    member _.Register(command: RegisterClient) = task {
        let redirectUris = command.RedirectUris |> Option.ofObj |> Option.defaultValue [||]
        let name = if String.IsNullOrWhiteSpace command.ClientName then "Unknown client" else command.ClientName.Trim()

        if redirectUris.Length = 0 || redirectUris.Length > 10 || redirectUris |> Array.exists (RedirectUri.isAllowed >> not) then
            return Error OAuthErrors.InvalidRedirectUri
        elif name.Length > 200 then
            return Error OAuthErrors.InvalidClientMetadata
        else
            let client: OAuthClient =
                {
                    ClientId = Guid.NewGuid().ToString()
                    ClientName = name
                    RedirectUris = redirectUris
                    CreatedAt = DateTimeOffset.UtcNow
                }
            do! storage.SaveClient client
            return Ok client
    }

    /// until this returns Ok the redirect uri can't be trusted and should not be redirected to
    member _.GetClient (clientId: string) (redirectUri: string) = task {
        match anyBlank [clientId; redirectUri] with
        | true -> return Error OAuthErrors.InvalidRequest
        | false ->
            let! client = storage.GetClient clientId
            match client with
            | None -> return Error OAuthErrors.InvalidClient
            | Some client ->
                match client.RedirectUris |> Array.exists (fun registered -> RedirectUri.matches registered redirectUri) with
                | true -> return Ok client
                | false -> return Error OAuthErrors.InvalidRedirectUri
    }

    /// returns url the user should be sent to
    member this.HandleConsent (userId: UserId) (issuer: string) (command: Consent) = task {
        let! client = this.GetClient command.ClientId command.RedirectUri
        let! user = accounts.GetUser userId

        match client, user with
        | Error error, _ -> return Error error
        | _, None -> return Error OAuthErrors.AccessDenied
        | _, Some user when user.State.Verified.HasValue |> not -> return Error OAuthErrors.AccessDenied
        | Ok _, _ when command.Approved |> not ->
            return
                command.RedirectUri
                |> RedirectUri.append ["error", OAuthErrors.AccessDenied; "state", command.State; "iss", issuer]
                |> Ok
        | Ok _, _ when String.IsNullOrWhiteSpace command.CodeChallenge || command.CodeChallengeMethod <> "S256" ->
            return Error OAuthErrors.InvalidRequest
        | Ok client, _ ->
            let rawCode = OAuthTokens.generate ()
            let code: OAuthAuthorizationCode =
                {
                    CodeHash = OAuthTokens.hash rawCode
                    UserId = userId
                    ClientId = client.ClientId
                    RedirectUri = command.RedirectUri
                    CodeChallenge = command.CodeChallenge
                    ExpiresAt = DateTimeOffset.UtcNow.Add codeLifetime
                }
            do! storage.SaveAuthorizationCode code
            return
                command.RedirectUri
                |> RedirectUri.append ["code", rawCode; "state", command.State; "iss", issuer]
                |> Ok
    }

    member _.Handle(command: ExchangeCode) = task {
        match anyBlank [command.Code; command.CodeVerifier; command.ClientId; command.RedirectUri] with
        | true -> return Error OAuthErrors.InvalidRequest
        | false ->
            let! code = command.Code |> OAuthTokens.hash |> storage.TakeAuthorizationCode
            match code with
            | Some code when
                code.ExpiresAt > DateTimeOffset.UtcNow
                && code.ClientId = command.ClientId
                && code.RedirectUri = command.RedirectUri
                && code.CodeChallenge = OAuthTokens.codeChallenge command.CodeVerifier ->

                let! user = accounts.GetUser code.UserId
                match user with
                | None -> return Error OAuthErrors.InvalidGrant
                | Some _ ->
                    let rawToken = OAuthTokens.generate ()
                    do! refreshToken rawToken (Guid.NewGuid()) code.UserId code.ClientId |> storage.SaveRefreshToken
                    return Ok { IssuedGrant.UserId = code.UserId; RefreshToken = rawToken }
            | _ -> return Error OAuthErrors.InvalidGrant
    }

    member _.Handle(command: RefreshGrant) = task {
        match anyBlank [command.RefreshToken; command.ClientId] with
        | true -> return Error OAuthErrors.InvalidRequest
        | false ->
            let tokenHash = OAuthTokens.hash command.RefreshToken
            let! existing = storage.GetRefreshToken tokenHash
            match existing with
            | Some existing when existing.ClientId = command.ClientId && existing.ExpiresAt > DateTimeOffset.UtcNow ->
                let! user = accounts.GetUser existing.UserId
                match user with
                | None -> return Error OAuthErrors.InvalidGrant
                | Some _ ->
                    let rawToken = OAuthTokens.generate ()
                    let! rotated =
                        refreshToken rawToken existing.GrantId existing.UserId existing.ClientId
                        |> storage.RotateRefreshToken tokenHash

                    match rotated with
                    | true -> return Ok { IssuedGrant.UserId = existing.UserId; RefreshToken = rawToken }
                    | false ->
                        // token was used before, it might have been stolen so nothing issued from it can be trusted
                        do! storage.DeleteGrant existing.GrantId
                        return Error OAuthErrors.InvalidGrant
            | _ -> return Error OAuthErrors.InvalidGrant
    }
