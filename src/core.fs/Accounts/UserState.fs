// Ported from the C# core project. Namespace and type names are kept as-is because stored
// event JSON references them via "$type" (see storage.shared EventTypeBinder).
// Member order on events matches the C# version so newly written event JSON keeps its shape.
namespace core.Account

#nowarn "44" // UserLoggedIn is obsolete but still present in stored events

open System
open System.Collections.Generic
open core.Shared

type UserConfirmed(id, aggregateId, ``when``) =
    inherit AggregateEvent(id, aggregateId, ``when``)

type UserCreated(id, aggregateId, ``when``, email: string, firstname: string, lastname: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Email = email
    member _.Firstname = firstname
    member _.Lastname = lastname

type UserDeleted(id, aggregateId, ``when``, feedback: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Feedback = feedback

[<Obsolete("dropped this functionality from domain")>]
type UserLoggedIn(id, aggregateId, ``when``) =
    inherit AggregateEvent(id, aggregateId, ``when``)

type UserPasswordResetRequested(id, aggregateId, ``when``) =
    inherit AggregateEvent(id, aggregateId, ``when``)

type UserPasswordSet(id, aggregateId, ``when``, hash: string, salt: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Hash = hash
    member _.Salt = salt

type UserSubscribedToPlan(id, aggregateId, ``when``, planId: string, customerId: string, subscriptionId: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.PlanId = planId
    member _.CustomerId = customerId
    member _.SubscriptionId = subscriptionId

// refreshTokenExpiresInSeconds is accepted but never stored (always 0), same as the C# version
type UserConnectedToBrokerage(id, aggregateId, ``when``, accessToken: string, refreshToken: string, tokenType: string, expiresInSeconds: int64, scope: string, refreshTokenExpiresInSeconds: int64) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    do ignore refreshTokenExpiresInSeconds
    member _.AccessToken = accessToken
    member _.RefreshToken = refreshToken
    member _.TokenType = tokenType
    member _.ExpiresInSeconds = expiresInSeconds
    member _.Scope = scope
    [<Obsolete("this will not have a valid value and ish here to preserve the event structure")>]
    member _.RefreshTokenExpiresInSeconds = 0L

type UserRefreshedBrokerageConnection(id, aggregateId, ``when``, accessToken: string, refreshToken: string, tokenType: string, expiresInSeconds: int64, scope: string, refreshTokenExpiresInSeconds: int64) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.AccessToken = accessToken
    member _.RefreshToken = refreshToken
    member _.TokenType = tokenType
    member _.ExpiresInSeconds = expiresInSeconds
    member _.Scope = scope
    member _.RefreshTokenExpiresInSeconds = refreshTokenExpiresInSeconds

type UserDisconnectedFromBrokerage(id, aggregateId, ``when``) =
    inherit AggregateEvent(id, aggregateId, ``when``)

type UserSettingSet(id, aggregateId, ``when``, key: string, value: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Value = value
    member _.Key = key

type UserBrokerageInterestApplied(id, aggregateId, ``when``, activityId: string, netAmount: decimal) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.ActivityId = activityId
    member _.NetAmount = netAmount

type UserCashTransferApplied(id, aggregateId, ``when``, activityId: string, netAmount: decimal) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.ActivityId = activityId
    member _.NetAmount = netAmount

type UserState() =
    let mutable id = Guid.Empty
    let mutable created = DateTimeOffset.MinValue
    let mutable email: string = null
    let mutable firstname: string = null
    let mutable lastname: string = null
    let mutable passwordHash: string = null
    let mutable salt: string = null
    let mutable deleted = Nullable<DateTimeOffset>()
    let mutable deleteFeedback: string = null
    let mutable verified = Nullable<DateTimeOffset>()
    let mutable brokerageAccessToken: string = null
    let mutable brokerageRefreshToken: string = null
    let mutable brokerageAccessTokenExpires = DateTimeOffset.MinValue
    let mutable brokerageRefreshTokenExpires = DateTimeOffset.MinValue
    let mutable connectedToBrokerage = false
    let mutable maxLoss: decimal option = None
    let brokerageTransactionIds = HashSet<string>()
    let mutable interestReceived = 0m
    let mutable cashTransferred = 0m

    let refreshBrokerageData accessToken refreshToken (eventTimestamp: DateTimeOffset) =
        connectedToBrokerage <- true
        brokerageAccessToken <- accessToken
        brokerageRefreshToken <- refreshToken
        brokerageAccessTokenExpires <- eventTimestamp.AddSeconds(1800.0) // these durations should come from somewhere else
        brokerageRefreshTokenExpires <- eventTimestamp.AddDays(7.0)

    // property order matches the C# version
    member _.Id = id
    member _.Created = created
    member _.Email = email
    member _.Firstname = firstname
    member _.Lastname = lastname
    member _.Deleted = deleted
    member _.DeleteFeedback = deleteFeedback
    member _.Verified = verified
    member _.SubscriptionLevel = "Free"
    member _.IsPasswordAvailable = salt <> null
    member _.Name = String.Format("{0} {1}", firstname, lastname)
    member _.BrokerageAccessToken = brokerageAccessToken
    member _.BrokerageRefreshToken = brokerageRefreshToken
    member _.BrokerageAccessTokenExpires = brokerageAccessTokenExpires
    member _.BrokerageRefreshTokenExpires = brokerageRefreshTokenExpires
    member _.ConnectedToBrokerage = connectedToBrokerage
    member _.BrokerageAccessTokenExpired = brokerageAccessTokenExpires < DateTimeOffset.UtcNow
    member _.MaxLoss = maxLoss
    member _.InterestReceived = interestReceived
    member _.CashTransferred = cashTransferred

    member _.ContainsBrokerageTransaction(activityId: string) = brokerageTransactionIds.Contains(activityId)
    member _.PasswordHashMatches(hash: string) = passwordHash = hash
    member _.GetSalt() = salt

    member _.Apply(e: AggregateEvent) =
        match e with
        | :? UserCreated as c ->
            id <- c.AggregateId
            created <- c.When
            email <- c.Email
            firstname <- c.Firstname
            lastname <- c.Lastname
        | :? UserPasswordSet as p ->
            passwordHash <- p.Hash
            salt <- p.Salt
        | :? UserDeleted as d ->
            deleted <- Nullable d.When
            deleteFeedback <- d.Feedback
        | :? UserConfirmed as c ->
            verified <- Nullable c.When
        | :? UserConnectedToBrokerage as c ->
            refreshBrokerageData c.AccessToken c.RefreshToken c.When
        | :? UserRefreshedBrokerageConnection as r ->
            refreshBrokerageData r.AccessToken r.RefreshToken r.When
        | :? UserDisconnectedFromBrokerage ->
            // refresh token expiry is intentionally left as-is, same as the C# version
            connectedToBrokerage <- false
            brokerageAccessToken <- null
            brokerageRefreshToken <- null
            brokerageAccessTokenExpires <- DateTimeOffset.MinValue
        | :? UserBrokerageInterestApplied as i ->
            brokerageTransactionIds.Add(i.ActivityId) |> ignore
            interestReceived <- interestReceived + i.NetAmount
        | :? UserCashTransferApplied as c ->
            brokerageTransactionIds.Add(c.ActivityId) |> ignore
            cashTransferred <- cashTransferred + c.NetAmount
        | :? UserSettingSet as s ->
            match s.Key with
            | "maxLoss" -> maxLoss <- Some (Decimal.Parse(s.Value))
            | _ -> raise (InvalidOperationException($"Unknown setting: {s.Key}"))
        // no state changes for these
        | :? UserSubscribedToPlan
        | :? UserPasswordResetRequested -> ()
        | :? UserLoggedIn -> ()
        | _ -> failwith $"Unknown user event type: {e.GetType().FullName}"

    interface IAggregateState with
        member this.Id = this.Id
        member this.Apply e = this.Apply e
