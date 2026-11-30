[<Xunit.Trait("Category", "Postgres")>]
module storagetests.OAuthStorageTests

open System
open System.Threading.Tasks
open Xunit
open core.fs.Accounts
open core.fs.Adapters.Storage
open storage.postgres
open testutils

let private createStorage () = OAuthStorage(CredsHelper.GetDbCreds()) :> IOAuthStorage

let private userId = UserId(Guid.NewGuid())
let private expiresAt = DateTimeOffset.UtcNow.AddMinutes 5.0

let private saveClient (storage: IOAuthStorage) = task {
    let client: OAuthClient =
        {
            ClientId = Guid.NewGuid().ToString()
            ClientName = "client"
            RedirectUris = [| "https://client.example/one"; "https://client.example/two" |]
            CreatedAt = DateTimeOffset.UtcNow
        }
    do! storage.SaveClient client
    return client
}

let private refreshToken (client: OAuthClient) grantId : OAuthRefreshToken =
    {
        TokenHash = Guid.NewGuid().ToString()
        GrantId = grantId
        UserId = userId
        ClientId = client.ClientId
        ExpiresAt = expiresAt
    }

[<Fact>]
let ``Client works`` () = task {
    let storage = createStorage ()
    let! client = saveClient storage

    let! fromDb = storage.GetClient client.ClientId
    Assert.Equal<string array>(client.RedirectUris, fromDb.Value.RedirectUris)
    Assert.Equal("client", fromDb.Value.ClientName)

    let! missing = storage.GetClient "missing"
    Assert.True missing.IsNone
}

[<Fact>]
let ``Authorization code can be taken once`` () = task {
    let storage = createStorage ()
    let! client = saveClient storage
    let code: OAuthAuthorizationCode =
        {
            CodeHash = Guid.NewGuid().ToString()
            UserId = userId
            ClientId = client.ClientId
            RedirectUri = client.RedirectUris[0]
            CodeChallenge = "challenge"
            ExpiresAt = expiresAt
        }
    do! storage.SaveAuthorizationCode code

    let! taken = storage.TakeAuthorizationCode code.CodeHash
    Assert.Equal(userId, taken.Value.UserId)
    Assert.Equal("challenge", taken.Value.CodeChallenge)

    let! again = storage.TakeAuthorizationCode code.CodeHash
    Assert.True again.IsNone
}

[<Fact>]
let ``Only one of concurrent refresh token rotations wins`` () = task {
    let storage = createStorage ()
    let! client = saveClient storage
    let grantId = Guid.NewGuid()
    let token = refreshToken client grantId
    do! storage.SaveRefreshToken token

    let! results =
        [1..5]
        |> List.map (fun _ -> refreshToken client grantId |> storage.RotateRefreshToken token.TokenHash)
        |> Task.WhenAll

    Assert.Single(results |> Array.filter id) |> ignore

    do! storage.DeleteGrant grantId
    let! deleted = storage.GetRefreshToken token.TokenHash
    Assert.True deleted.IsNone
}

[<Fact>]
let ``User grants are deleted`` () = task {
    let storage = createStorage ()
    let! client = saveClient storage
    let user = UserId(Guid.NewGuid())
    let token = { refreshToken client (Guid.NewGuid()) with UserId = user }
    do! storage.SaveRefreshToken token

    let! saved = storage.GetRefreshToken token.TokenHash
    Assert.Equal(token.GrantId, saved.Value.GrantId)

    do! storage.DeleteUserGrants user
    let! deleted = storage.GetRefreshToken token.TokenHash
    Assert.True deleted.IsNone
}
