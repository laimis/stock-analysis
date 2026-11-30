module coretests.fs.OAuth.OAuthHandlerTests

open System
open System.Collections.Generic
open System.Threading.Tasks
open System.Web
open Moq
open Xunit
open core.fs.Accounts
open core.fs.Adapters.Storage
open core.fs.OAuth

let private issuer = "https://issuer"
let private callback = "https://client.example/callback"
let private verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"

// from RFC 7636, appendix B
let private challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM"

type private InMemoryOAuthStorage() =
    let clients = Dictionary<string, OAuthClient>()
    let codes = Dictionary<string, OAuthAuthorizationCode>()
    let tokens = Dictionary<string, OAuthRefreshToken>()
    let used = HashSet<string>()

    let find (items: Dictionary<string, 'T>) key =
        match items.TryGetValue key with
        | true, item -> Some item
        | _ -> None

    member _.Codes = codes
    member _.Tokens = tokens

    interface IOAuthStorage with
        member _.GetClient id = find clients id |> Task.FromResult
        member _.SaveClient client = clients[client.ClientId] <- client; Task.CompletedTask
        member _.SaveAuthorizationCode code = codes[code.CodeHash] <- code; Task.CompletedTask
        member _.TakeAuthorizationCode hash =
            let code = find codes hash
            codes.Remove hash |> ignore
            Task.FromResult code
        member _.SaveRefreshToken token = tokens[token.TokenHash] <- token; Task.CompletedTask
        member _.GetRefreshToken hash = find tokens hash |> Task.FromResult
        member _.RotateRefreshToken hash replacement =
            let rotated = used.Add hash
            if rotated then tokens[replacement.TokenHash] <- replacement
            Task.FromResult rotated
        member _.DeleteGrant grantId =
            tokens.Values |> Seq.filter (fun t -> t.GrantId = grantId) |> Seq.toList |> List.iter (fun t -> tokens.Remove t.TokenHash |> ignore)
            Task.CompletedTask
        member _.DeleteUserGrants _ = Task.CompletedTask

let private setupWithUser (user: User option) =
    let storage = InMemoryOAuthStorage()
    let accounts = Mock<IAccountStorage>()
    accounts.Setup(fun x -> x.GetUser(It.IsAny<UserId>())).Returns(Task.FromResult user) |> ignore
    storage, OAuthHandler(storage, accounts.Object)

let private verifiedUser () =
    let user = User.Create("user@example.com", "first", "last")
    user.Confirm()
    user

let private setup () = verifiedUser () |> Some |> setupWithUser

let private ok (result: Result<'T, string>) =
    match result with
    | Ok value -> value
    | Error error -> failwith error

let private assertError (expected: string) (result: Result<'T, string>) =
    match result with
    | Ok _ -> failwith $"Expected {expected}"
    | Error error -> Assert.Equal(expected, error)

let private userId = UserId(Guid.NewGuid())

let private register (handler: OAuthHandler) = task {
    let! client = handler.Register { ClientName = "client"; RedirectUris = [| callback |] }
    return ok client
}

let private consent (client: OAuthClient) =
    {
        Consent.ClientId = client.ClientId
        RedirectUri = callback
        CodeChallenge = challenge
        CodeChallengeMethod = "S256"
        State = "a b"
        Approved = true
    }

let private queryOf (url: string) = Uri(url).Query |> HttpUtility.ParseQueryString

let private getCode (handler: OAuthHandler) client = task {
    let! url = consent client |> handler.HandleConsent userId issuer
    return (url |> ok |> queryOf)["code"]
}

let private exchange (client: OAuthClient) code =
    { Code = code; CodeVerifier = verifier; ClientId = client.ClientId; RedirectUri = callback }

let private authorize (handler: OAuthHandler) = task {
    let! client = register handler
    let! code = getCode handler client
    let! grant = exchange client code |> handler.Handle
    return client, ok grant
}

[<Theory>]
[<InlineData("https://client.example/callback", true)>]
[<InlineData("http://localhost:1234/callback", true)>]
[<InlineData("http://127.0.0.1/callback", true)>]
[<InlineData("http://client.example/callback", false)>]
[<InlineData("javascript:alert(1)", false)>]
[<InlineData("data:text/html,hi", false)>]
[<InlineData("cursor://callback", false)>]
[<InlineData("https://client.example/callback#fragment", false)>]
[<InlineData("https://user@client.example/callback", false)>]
[<InlineData("/callback", false)>]
[<InlineData("", false)>]
[<InlineData(null, false)>]
let ``Only safe redirect uris can be registered`` (uri: string, expected: bool) = task {
    let _, handler = setup ()
    let! result = handler.Register { ClientName = "client"; RedirectUris = [| uri |] }
    Assert.Equal(expected, Result.isOk result)
}

[<Fact>]
let ``Registration requires redirect uris`` () = task {
    let _, handler = setup ()
    let! missing = handler.Register { ClientName = "client"; RedirectUris = null }
    let! empty = handler.Register { ClientName = "client"; RedirectUris = [||] }
    assertError OAuthErrors.InvalidRedirectUri missing
    assertError OAuthErrors.InvalidRedirectUri empty
}

[<Theory>]
[<InlineData("https://client.example/cb", "https://client.example/cb", true)>]
[<InlineData("https://client.example/cb", "https://client.example:8443/cb", false)>]
[<InlineData("https://client.example/cb", "https://client.example/cb/other", false)>]
[<InlineData("https://client.example/cb", "https://evil.example/cb", false)>]
[<InlineData("http://localhost/cb", "http://localhost:5555/cb", true)>]
[<InlineData("http://localhost/cb", "http://localhost:5555/other", false)>]
[<InlineData("http://localhost/cb", "http://localhost.evil.example/cb", false)>]
[<InlineData("http://localhost/cb", "http://evil@localhost:5555/cb", false)>]
let ``Redirect uri matching ignores only loopback port`` (registered: string, requested: string, expected: bool) =
    Assert.Equal(expected, RedirectUri.matches registered requested)

[<Fact>]
let ``Approved consent goes back to the client with code, state and issuer`` () = task {
    let storage, handler = setup ()
    let! client = register handler
    let! url = consent client |> handler.HandleConsent userId issuer

    let url = ok url
    let query = queryOf url
    Assert.StartsWith(callback + "?", url)
    Assert.Equal("a b", query["state"])
    Assert.Equal(issuer, query["iss"])
    Assert.Equal(OAuthTokens.hash query["code"], storage.Codes.Keys |> Seq.exactlyOne)
}

[<Fact>]
let ``Denied consent does not issue code`` () = task {
    let storage, handler = setup ()
    let! client = register handler
    let! url = { consent client with Approved = false } |> handler.HandleConsent userId issuer

    Assert.Equal(OAuthErrors.AccessDenied, (url |> ok |> queryOf)["error"])
    Assert.Empty storage.Codes
}

[<Fact>]
let ``Consent validates request`` () = task {
    let storage, handler = setup ()
    let! client = register handler
    let request = consent client

    let! unknownClient = { request with ClientId = "unknown" } |> handler.HandleConsent userId issuer
    let! otherRedirect = { request with RedirectUri = "https://evil.example" } |> handler.HandleConsent userId issuer
    let! deniedToOther = { request with RedirectUri = "javascript:alert(1)"; Approved = false } |> handler.HandleConsent userId issuer
    let! noChallenge = { request with CodeChallenge = "" } |> handler.HandleConsent userId issuer
    let! plain = { request with CodeChallengeMethod = "plain" } |> handler.HandleConsent userId issuer

    assertError OAuthErrors.InvalidClient unknownClient
    assertError OAuthErrors.InvalidRedirectUri otherRedirect
    assertError OAuthErrors.InvalidRedirectUri deniedToOther
    assertError OAuthErrors.InvalidRequest noChallenge
    assertError OAuthErrors.InvalidRequest plain
    Assert.Empty storage.Codes
}

[<Fact>]
let ``Consent requires verified user`` () = task {
    let _, handler = User.Create("user@example.com", "first", "last") |> Some |> setupWithUser
    let! client = register handler
    let! result = consent client |> handler.HandleConsent userId issuer
    assertError OAuthErrors.AccessDenied result
}

[<Fact>]
let ``Code is exchanged for grant of the user that approved`` () = task {
    let storage, handler = setup ()
    let! _, grant = authorize handler

    Assert.Equal(userId, grant.UserId)
    Assert.Equal(OAuthTokens.hash grant.RefreshToken, storage.Tokens.Keys |> Seq.exactlyOne)
}

[<Fact>]
let ``Code can be used only once`` () = task {
    let _, handler = setup ()
    let! client = register handler
    let! code = getCode handler client

    let! first = exchange client code |> handler.Handle
    let! second = exchange client code |> handler.Handle

    Assert.True(Result.isOk first)
    assertError OAuthErrors.InvalidGrant second
}

[<Fact>]
let ``Code is bound to verifier, client, and redirect uri`` () = task {
    let _, handler = setup ()
    let! client = register handler
    let! other = register handler

    let attempt (change: ExchangeCode -> ExchangeCode) = task {
        let! code = getCode handler client
        let! result = handler.Handle(exchange client code |> change)
        assertError OAuthErrors.InvalidGrant result
    }

    do! attempt (fun x -> { x with CodeVerifier = "wrong" })
    do! attempt (fun x -> { x with ClientId = other.ClientId })
    do! attempt (fun x -> { x with RedirectUri = "https://client.example/other" })
    do! attempt (fun x -> { x with Code = "wrong" })
}

[<Fact>]
let ``Expired code is rejected`` () = task {
    let storage, handler = setup ()
    let! client = register handler
    let! code = getCode handler client
    let hash = OAuthTokens.hash code
    storage.Codes[hash] <- { storage.Codes[hash] with ExpiresAt = DateTimeOffset.UtcNow.AddSeconds -1.0 }

    let! result = exchange client code |> handler.Handle
    assertError OAuthErrors.InvalidGrant result
}

[<Fact>]
let ``Refresh token is rotated`` () = task {
    let _, handler = setup ()
    let! client, grant = authorize handler

    let! refreshed = handler.Handle { RefreshToken = grant.RefreshToken; RefreshGrant.ClientId = client.ClientId }
    let refreshed = ok refreshed
    Assert.Equal(userId, refreshed.UserId)
    Assert.NotEqual<string>(grant.RefreshToken, refreshed.RefreshToken)

    let! again = handler.Handle { RefreshToken = refreshed.RefreshToken; RefreshGrant.ClientId = client.ClientId }
    Assert.True(Result.isOk again)
}

[<Fact>]
let ``Refresh token reuse revokes the whole grant`` () = task {
    let storage, handler = setup ()
    let! client, grant = authorize handler
    let refresh token = handler.Handle { RefreshToken = token; RefreshGrant.ClientId = client.ClientId }

    let! refreshed = refresh grant.RefreshToken
    let! reused = refresh grant.RefreshToken
    let! afterReuse = refresh (ok refreshed).RefreshToken

    assertError OAuthErrors.InvalidGrant reused
    assertError OAuthErrors.InvalidGrant afterReuse
    Assert.Empty storage.Tokens
}

[<Fact>]
let ``Refresh token is bound to client and expires`` () = task {
    let storage, handler = setup ()
    let! client, grant = authorize handler

    let! otherClient = handler.Handle { RefreshToken = grant.RefreshToken; RefreshGrant.ClientId = "other" }
    assertError OAuthErrors.InvalidGrant otherClient

    let hash = OAuthTokens.hash grant.RefreshToken
    storage.Tokens[hash] <- { storage.Tokens[hash] with ExpiresAt = DateTimeOffset.UtcNow.AddSeconds -1.0 }
    let! expired = handler.Handle { RefreshToken = grant.RefreshToken; RefreshGrant.ClientId = client.ClientId }
    assertError OAuthErrors.InvalidGrant expired
}
