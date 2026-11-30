module coretests.fs.Adapters.OptionDetailTests

open System
open Xunit
open FsUnit
open core.fs.Adapters.Options
open core.fs.Options

let private create optionType =
    OptionDetail(
        "TICKER",
        optionType,
        "desc",
        OptionExpiration.createFromDateTimeOffset (DateTimeOffset.UtcNow.AddDays(20)),
        Bid = 1m,
        Ask = 2m,
        StrikePrice = 22m,
        OpenInterest = 1L,
        Volume = 2L
    )

[<Fact>]
let ``Call checks`` () =
    let call = create OptionType.Call

    call.IsCall |> should equal true
    call.IsPut |> should equal false
    call.BreakEven |> should equal 23m
    Assert.Equal(0.045m, call.Risk, 3)
    call.PerDayPrice |> should equal 5m
    call.Spread |> should equal 1m
    call.OpenInterest |> should equal 1L
    call.Volume |> should equal 2L
    call.OptionType |> should equal OptionType.Call

[<Fact>]
let ``Put checks`` () =
    let put = create OptionType.Put

    put.IsCall |> should equal false
    put.IsPut |> should equal true
    put.BreakEven |> should equal 21m
    Assert.Equal(0.045m, put.Risk, 3)
    put.PerDayPrice |> should equal 5m
    put.Spread |> should equal 1m
    put.OpenInterest |> should equal 1L
    put.Volume |> should equal 2L
    put.OptionType |> should equal OptionType.Put
