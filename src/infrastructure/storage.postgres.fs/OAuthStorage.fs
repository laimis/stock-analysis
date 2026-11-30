namespace storage.postgres

open System
open System.Data
open System.Threading.Tasks
open core.fs.Accounts
open core.fs.Adapters.Storage
open Dapper
open Npgsql

[<CLIMutable>]
type OAuthClientDto =
    {
        client_id: string
        client_name: string
        redirect_uris: string[]
        created_at: DateTimeOffset
    }

[<CLIMutable>]
type OAuthAuthorizationCodeDto =
    {
        code_hash: string
        user_id: Guid
        client_id: string
        redirect_uri: string
        code_challenge: string
        expires_at: DateTimeOffset
    }

[<CLIMutable>]
type OAuthRefreshTokenDto =
    {
        token_hash: string
        grant_id: Guid
        user_id: Guid
        client_id: string
        expires_at: DateTimeOffset
    }

type OAuthStorage(connectionString: string) =

    let dataSource = (new NpgsqlDataSourceBuilder(connectionString)).Build()

    let toRefreshTokenParams (token: OAuthRefreshToken) =
        {|
            tokenHash = token.TokenHash
            grantId = token.GrantId
            userId = IdentifierHelper.getUserId token.UserId
            clientId = token.ClientId
            expiresAt = token.ExpiresAt
        |}

    member private _.GetConnection() : IDbConnection =
        dataSource.OpenConnection()

    interface IOAuthStorage with

        member this.GetClient clientId = task {
            use db = this.GetConnection()

            let! clients = db.QueryAsync<OAuthClientDto>(
                "SELECT client_id, client_name, redirect_uris, created_at FROM oauth_clients WHERE client_id = @clientId",
                {| clientId = clientId |})

            return
                clients
                |> Seq.tryHead
                |> Option.map (fun c ->
                    {
                        ClientId = c.client_id
                        ClientName = c.client_name
                        RedirectUris = c.redirect_uris
                        CreatedAt = c.created_at
                    } : OAuthClient)
        }

        member this.SaveClient client =
            task {
                use db = this.GetConnection()

                let! _ = db.ExecuteAsync(
                    """INSERT INTO oauth_clients (client_id, client_name, redirect_uris, created_at)
                       VALUES (@clientId, @clientName, @redirectUris, @createdAt)""",
                    {|
                        clientId = client.ClientId
                        clientName = client.ClientName
                        redirectUris = client.RedirectUris
                        createdAt = client.CreatedAt
                    |})
                ()
            } :> Task

        member this.SaveAuthorizationCode code =
            task {
                use db = this.GetConnection()

                let! _ = db.ExecuteAsync(
                    """INSERT INTO oauth_authorization_codes (code_hash, user_id, client_id, redirect_uri, code_challenge, expires_at)
                       VALUES (@codeHash, @userId, @clientId, @redirectUri, @codeChallenge, @expiresAt)""",
                    {|
                        codeHash = code.CodeHash
                        userId = IdentifierHelper.getUserId code.UserId
                        clientId = code.ClientId
                        redirectUri = code.RedirectUri
                        codeChallenge = code.CodeChallenge
                        expiresAt = code.ExpiresAt
                    |})
                ()
            } :> Task

        member this.TakeAuthorizationCode codeHash = task {
            use db = this.GetConnection()

            let! codes = db.QueryAsync<OAuthAuthorizationCodeDto>(
                """DELETE FROM oauth_authorization_codes WHERE code_hash = @codeHash
                   RETURNING code_hash, user_id, client_id, redirect_uri, code_challenge, expires_at""",
                {| codeHash = codeHash |})

            return
                codes
                |> Seq.tryHead
                |> Option.map (fun c ->
                    {
                        CodeHash = c.code_hash
                        UserId = UserId c.user_id
                        ClientId = c.client_id
                        RedirectUri = c.redirect_uri
                        CodeChallenge = c.code_challenge
                        ExpiresAt = c.expires_at
                    } : OAuthAuthorizationCode)
        }

        member this.SaveRefreshToken token =
            task {
                use db = this.GetConnection()

                let! _ = db.ExecuteAsync(
                    """INSERT INTO oauth_refresh_tokens (token_hash, grant_id, user_id, client_id, expires_at)
                       VALUES (@tokenHash, @grantId, @userId, @clientId, @expiresAt)""",
                    toRefreshTokenParams token)
                ()
            } :> Task

        member this.GetRefreshToken tokenHash = task {
            use db = this.GetConnection()

            let! tokens = db.QueryAsync<OAuthRefreshTokenDto>(
                "SELECT token_hash, grant_id, user_id, client_id, expires_at FROM oauth_refresh_tokens WHERE token_hash = @tokenHash",
                {| tokenHash = tokenHash |})

            return
                tokens
                |> Seq.tryHead
                |> Option.map (fun t ->
                    {
                        TokenHash = t.token_hash
                        GrantId = t.grant_id
                        UserId = UserId t.user_id
                        ClientId = t.client_id
                        ExpiresAt = t.expires_at
                    } : OAuthRefreshToken)
        }

        member this.RotateRefreshToken tokenHash replacement = task {
            use db = this.GetConnection()

            // single statement, so that only one of the concurrent requests can use the token
            let! inserted = db.ExecuteAsync(
                """WITH used AS (
                       UPDATE oauth_refresh_tokens SET used_at = NOW()
                       WHERE token_hash = @usedTokenHash AND used_at IS NULL
                       RETURNING token_hash
                   )
                   INSERT INTO oauth_refresh_tokens (token_hash, grant_id, user_id, client_id, expires_at)
                   SELECT @tokenHash, @grantId, @userId, @clientId, @expiresAt FROM used""",
                {| toRefreshTokenParams replacement with usedTokenHash = tokenHash |})

            return inserted = 1
        }

        member this.DeleteGrant grantId =
            task {
                use db = this.GetConnection()
                let! _ = db.ExecuteAsync("DELETE FROM oauth_refresh_tokens WHERE grant_id = @grantId", {| grantId = grantId |})
                ()
            } :> Task

        member this.DeleteUserGrants userId =
            task {
                use db = this.GetConnection()
                let! _ = db.ExecuteAsync(
                    """DELETE FROM oauth_authorization_codes WHERE user_id = @userId;
                       DELETE FROM oauth_refresh_tokens WHERE user_id = @userId;""",
                    {| userId = IdentifierHelper.getUserId userId |})
                ()
            } :> Task
