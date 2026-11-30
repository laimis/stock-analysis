module csvparsertests.CSVExportTests

open System
open Xunit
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
let ``Filename ends with csv`` () =
    let filename = CSVExport.generateFilename "option"

    Assert.Contains("option", filename)
    Assert.EndsWith("csv", filename)

[<Fact>]
let ``Transactions export is ordered by date and filtered`` () =
    let date (day: int) = DateTimeOffset(2024, 1, day, 9, 5, 0, TimeSpan.Zero)

    let stock =
        StockPosition.openLong TestDataGenerator.NET (date 1)
        |> StockPosition.buy 2m 100.5m (date 1)
        |> StockPosition.processDividend "dividend" (date 3) "dividend" 1.25m
        |> StockPosition.sell 1m 110m (date 2)

    let all = CSVExport.transactionsExport [ stock ] None
    let filtered = CSVExport.transactionsExport [ stock ] (Some(date 2))

    let expected =
        [
            "Symbol,Side,Qty,Fill Price,Commission,Closing Time"
            "NET,Buy,2,100.5,0,2024-01-01 9:05:00"
            "NET,Sell,1,110,0,2024-01-02 9:05:00"
            "NET,Dividend,1.25,,0,2024-01-03 9:05:00"
        ]

    Assert.Equal(expected |> String.concat "\n", all)
    Assert.Equal((expected.Head :: expected[2..]) |> String.concat "\n", filtered)
