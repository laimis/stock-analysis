module csvparsertests.CSVExportTests

open System
open Xunit
open core.Cryptos
open core.fs.Adapters.CSV
open core.fs.Services
open core.fs.Stocks
open csvparser.fs
open testutils

let private csvWriter = CsvWriterImpl() :> ICSVWriter

[<Fact>]
let ``Export stocks header`` () =
    let ticker = TestDataGenerator.NET

    let stock =
        StockPosition.openLong ticker DateTimeOffset.UtcNow
        |> StockPosition.buy 1m 100m DateTimeOffset.UtcNow

    let report = CSVExport.stocks csvWriter [ stock ]

    Assert.Contains("Ticker,Type,Amount,Price,Date", report)
    Assert.Contains(ticker.Value, report)

[<Fact>]
let ``Export cryptos`` () =
    let crypto = OwnedCrypto(Token("btc"), Guid.NewGuid())

    crypto.Purchase(quantity = 1.2m, dollarAmountSpent = 200m, date = DateTimeOffset.UtcNow)
    crypto.Sell(quantity = 0.2m, dollarAmountReceived = 100m, date = DateTimeOffset.UtcNow)

    let report = CSVExport.cryptos csvWriter [ crypto ]

    Assert.Contains("Symbol,Type,Amount,Price,Date", report)
    Assert.Contains("BTC", report)
    Assert.Contains("buy", report)
    Assert.Contains("sell", report)

[<Fact>]
let ``Filename ends with csv`` () =
    let filename = CSVExport.generateFilename "option"

    Assert.Contains("option", filename)
    Assert.EndsWith("csv", filename)
