module coretests.fs.Accounts.UserTests

#nowarn "44" // UserLoggedIn is obsolete but still present in stored events

open System
open Xunit
open FsUnit
open core.Account
open core.Shared
open core.fs.Accounts
open testutils

let create () = User.Create(TestDataGenerator.RandomEmail(), "firstname", "last")

let shouldBeCloseToNow (offset: DateTimeOffset -> DateTimeOffset) (actual: DateTimeOffset) =
    let expected = offset DateTimeOffset.UtcNow
    abs (expected - actual).TotalSeconds |> should be (lessThan 1.0)

[<Fact>]
let ``Creating sets id and name`` () =
    let u = create ()

    u.State.Id |> should not' (equal Guid.Empty)
    u.State.Name |> should equal "firstname last"
    u.State.IsPasswordAvailable |> should equal false
    u.State.Verified.HasValue |> should equal false

[<Theory>]
[<InlineData(" ", "f", "l")>]
[<InlineData("e", " ", "l")>]
[<InlineData("e", "f", " ")>]
let ``Creating with invalid combos fails`` (email: string) (first: string) (last: string) =
    Assert.Throws<ArgumentException>(fun () -> User.Create(email, first, last) |> ignore) |> ignore

[<Fact>]
let ``Setting password makes hash match`` () =
    let u = create ()

    u.SetPassword "hash" "salt"

    u.PasswordHashMatches "hash" |> should equal true
    u.PasswordHashMatches "other" |> should equal false
    u.State.GetSalt() |> should equal "salt"
    u.State.IsPasswordAvailable |> should equal true

[<Fact>]
let ``Deleting marks as deleted`` () =
    let u = create ()

    u.Delete "delete feedback"

    u.State.Deleted.HasValue |> should equal true
    u.State.DeleteFeedback |> should equal "delete feedback"

[<Fact>]
let ``Request password reset adds event`` () =
    let u = create ()

    u.RequestPasswordReset DateTimeOffset.UtcNow

    u.Events |> Seq.filter (fun e -> e :? UserPasswordResetRequested) |> Seq.length |> should equal 1

[<Fact>]
let ``Confirm is idempotent`` () =
    let u = create ()

    u.Confirm()
    let verified = u.State.Verified
    let eventCount = u.Events |> Seq.length
    u.Confirm()

    u.State.Verified |> should equal verified
    u.Events |> Seq.length |> should equal eventCount

[<Fact>]
let ``Set setting`` () =
    let u = create ()

    u.SetSetting "maxLoss" "60"

    u.State.MaxLoss |> should equal (Some 60m)

[<Fact>]
let ``Set setting with invalid key fails`` () =
    let u = create ()
    Assert.Throws<InvalidOperationException>(fun () -> u.SetSetting "maxloss" "60.1") |> ignore

[<Fact>]
let ``Set setting with invalid value fails`` () =
    let u = create ()
    Assert.Throws<FormatException>(fun () -> u.SetSetting "maxLoss" "large") |> ignore

[<Fact>]
let ``Connect to brokerage sets state`` () =
    let u = create ()

    u.ConnectToBrokerage "access" "refresh" "token" 3600L "Accounts"

    u.State.ConnectedToBrokerage |> should equal true
    u.State.BrokerageAccessToken |> should equal "access"
    u.State.BrokerageRefreshToken |> should equal "refresh"
    u.State.BrokerageAccessTokenExpired |> should equal false
    u.State.BrokerageAccessTokenExpires |> shouldBeCloseToNow _.AddSeconds(1800.0)
    u.State.BrokerageRefreshTokenExpires |> shouldBeCloseToNow _.AddDays(7.0)

[<Fact>]
let ``Refresh brokerage connection sets state`` () =
    let u = create ()

    u.RefreshBrokerageConnection "access" "refresh" "token" 3600L "Accounts"

    u.State.ConnectedToBrokerage |> should equal true
    u.State.BrokerageAccessToken |> should equal "access"
    u.State.BrokerageRefreshToken |> should equal "refresh"
    u.State.BrokerageAccessTokenExpires |> shouldBeCloseToNow _.AddSeconds(1800.0)
    u.State.BrokerageRefreshTokenExpires |> shouldBeCloseToNow _.AddDays(7.0)

[<Fact>]
let ``Disconnect from brokerage clears tokens`` () =
    let u = create ()
    u.ConnectToBrokerage "access" "refresh" "token" 3600L "Accounts"

    u.DisconnectFromBrokerage()

    u.State.ConnectedToBrokerage |> should equal false
    u.State.BrokerageAccessToken |> should be Null
    u.State.BrokerageRefreshToken |> should be Null
    u.State.BrokerageAccessTokenExpires |> should equal DateTimeOffset.MinValue
    u.State.BrokerageAccessTokenExpired |> should equal true

[<Fact>]
let ``Connected event never records refresh token expiry`` () =
    let u = create ()

    u.ConnectToBrokerage "access" "refresh" "token" 3600L "Accounts"

    let connected = u.Events |> Seq.last :?> UserConnectedToBrokerage
    connected.RefreshTokenExpiresInSeconds |> should equal 0L

[<Fact>]
let ``Interest received ignores repeated activity`` () =
    let u = create ()

    u.ApplyBrokerageInterest DateTimeOffset.UtcNow "interest1" 13.2m
    u.ApplyBrokerageInterest DateTimeOffset.UtcNow "interest2" 13.2m
    u.ApplyBrokerageInterest DateTimeOffset.UtcNow "interest1" 13.2m

    u.State.InterestReceived |> should equal 26.4m
    u.State.ContainsBrokerageTransaction "interest1" |> should equal true
    u.State.ContainsBrokerageTransaction "interest3" |> should equal false

[<Fact>]
let ``Cash transferred ignores repeated activity`` () =
    let u = create ()

    u.ApplyCashTransfer DateTimeOffset.UtcNow "transfer1" 13.2m
    u.ApplyCashTransfer DateTimeOffset.UtcNow "transfer2" -3.2m
    u.ApplyCashTransfer DateTimeOffset.Now "transfer1" 10.2m

    u.State.CashTransferred |> should equal 10m

[<Fact>]
let ``Rebuilding from events restores state`` () =
    let u = create ()
    u.SetPassword "hash" "salt"
    u.Confirm()
    u.SetSetting "maxLoss" "60"
    u.ConnectToBrokerage "access" "refresh" "token" 3600L "Accounts"
    u.ApplyBrokerageInterest DateTimeOffset.UtcNow "interest1" 1.5m
    u.ApplyCashTransfer DateTimeOffset.UtcNow "transfer1" 10m
    u.SubscribeToPlan "plan" "customer" "subscription"

    let rebuilt = User(u.Events)

    rebuilt.Id |> should equal u.Id
    rebuilt.State.Email |> should equal u.State.Email
    rebuilt.PasswordHashMatches "hash" |> should equal true
    rebuilt.State.Verified |> should equal u.State.Verified
    rebuilt.State.MaxLoss |> should equal (Some 60m)
    rebuilt.State.BrokerageAccessToken |> should equal "access"
    rebuilt.State.InterestReceived |> should equal 1.5m
    rebuilt.State.CashTransferred |> should equal 10m
    rebuilt.State.SubscriptionLevel |> should equal "Free"

[<Fact>]
let ``Legacy logged in event loads without changing state`` () =
    let u = create ()
    let loggedIn = UserLoggedIn(Guid.NewGuid(), u.Id, DateTimeOffset.UtcNow)

    let rebuilt = User(Seq.append u.Events [ loggedIn :> AggregateEvent ])

    rebuilt.State.Email |> should equal u.State.Email
    rebuilt.Version |> should equal 2
