namespace core.fs.Adapters.Storage

open System
open System.Threading.Tasks
open core.fs.Accounts

type OAuthClient =
    {
        ClientId: string
        ClientName: string
        RedirectUris: string array
        CreatedAt: DateTimeOffset
    }

type OAuthAuthorizationCode =
    {
        CodeHash: string
        UserId: UserId
        ClientId: string
        RedirectUri: string
        CodeChallenge: string
        ExpiresAt: DateTimeOffset
    }

/// GrantId is shared by all the refresh tokens that were rotated from the same authorization
type OAuthRefreshToken =
    {
        TokenHash: string
        GrantId: Guid
        UserId: UserId
        ClientId: string
        ExpiresAt: DateTimeOffset
    }

type IOAuthStorage =
    abstract member GetClient: clientId:string -> Task<OAuthClient option>
    abstract member SaveClient: client:OAuthClient -> Task
    abstract member SaveAuthorizationCode: code:OAuthAuthorizationCode -> Task
    /// removes the code and returns it, so that a code can only ever be used once
    abstract member TakeAuthorizationCode: codeHash:string -> Task<OAuthAuthorizationCode option>
    abstract member SaveRefreshToken: token:OAuthRefreshToken -> Task
    abstract member GetRefreshToken: tokenHash:string -> Task<OAuthRefreshToken option>
    /// marks the token as used and stores its replacement, returns false if the token was already used
    abstract member RotateRefreshToken: tokenHash:string -> replacement:OAuthRefreshToken -> Task<bool>
    abstract member DeleteGrant: grantId:Guid -> Task
    abstract member DeleteUserGrants: userId:UserId -> Task
