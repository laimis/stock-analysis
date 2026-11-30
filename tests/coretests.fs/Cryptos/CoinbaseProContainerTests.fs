module coretests.fs.Cryptos.CoinbaseProContainerTests

open System
open Xunit
open FsUnit
open core.fs.Cryptos.Import

let private record tradeId (amount: decimal) unit =
    {
        Type = "match"
        Time = DateTimeOffset.Parse("2021-04-17T13:20:46.608Z")
        TradeId = tradeId
        Amount = Nullable amount
        AmountBalanceUnit = unit
        OrderId = ""
    }

[<Fact>]
let ``End to end`` () =
    let records = [
        // buying algo
        record "18726758" -462m "USD"
        record "18726758" 300m "ALGO"
        // buying link
        record "1" -174.7397855m "USD"
        record "1" 10.51m "LINK"
        // selling link
        record "2" -9.1m "LINK"
        record "2" 163.837037m "USD"
    ]

    let container = CoinbaseProContainer(records)

    Assert.NotEmpty(container.Transactions)

    let buy = container.Buys |> Seq.head
    buy.Token.Value |> should equal "ALGO"
    buy.Quantity |> should equal 300m
    buy.DollarAmount |> should equal 462m
    buy.Date.Year |> should equal 2021

    let sell = container.Sells |> Seq.head
    sell.Token.Value |> should equal "LINK"
    sell.Quantity |> should equal 9.1m
    sell.DollarAmount |> should equal 163.837037m
    sell.Date.Year |> should equal 2021
