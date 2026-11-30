module coretests.fs.Stocks.Services.PositionAnalysisTests

open System
open Xunit
open core.Account
open core.Shared
open core.fs.Adapters.Brokerage
open core.fs.Services
open core.fs.Services.Analysis
open core.fs.Stocks
open testutils
open FsUnit

let createTestData() =
    
    let ticker = Ticker("SHEL")
    
    let bars = ticker |> TestDataGenerator.PriceBars
    
    let position =
        StockPosition.openLong ticker bars.First.Date
        |> StockPosition.buy 10m 100m bars.First.Date
        |> StockPosition.setStop (Some 90m) bars.First.Date
        
    let orders : StockOrder array = [|
        {
            Ticker = ticker
            Price = 100m
            Instruction = StockOrderInstruction.Buy
            Quantity = 1m
            Status = OrderStatus.Working
            StatusDescription = None 
            Type = StockOrderType.Market
            ExecutionTime = None
            OrderId = "orderId"
            CanBeCancelled = true
            EnteredTime = Some DateTimeOffset.UtcNow
            ExpirationTime = None 
        }
    |]
    
    (position, bars, orders)
    
let generateEvaluationsFromTestData() =
    
    let position, bars, orders = createTestData()
    
    let outcomes = [
        {
            outcomes = PositionAnalysis.generate (position|> StockPositionWithCalculations) bars orders
            ticker = position.Ticker
        }
    ]
    
    let defaultUser = UserState()
    
    PositionAnalysis.evaluate defaultUser outcomes


[<Fact>]
let ``Position with no strategy label sets appropriate key value``() =
    
    let position, bars, orders = createTestData()
    
    let outcomes = PositionAnalysis.generate (position|> StockPositionWithCalculations) bars orders
    
    outcomes |> Seq.exists (fun o -> o.Key = PositionAnalysis.PositionAnalysisKeys.StrategyLabel && o.Value = 0m) |> should equal true

[<Fact>]
let ``Evaluate with no strategy, selects missing strategy ticker``() =
    generateEvaluationsFromTestData()
    |> Seq.filter (fun e -> e.SortColumn = PositionAnalysis.PositionAnalysisKeys.StrategyLabel)
    |> Seq.head
    |> _.MatchingTickers
    |> should not' Empty
    
[<Fact>]
let ``Daily PL Correct`` () =
    
    let position, bars, _ = createTestData()
    
    let midPointInBars = bars.Length / 2
    
    let sold =
        position
        |> StockPosition.sell position.NumberOfShares bars.Bars[midPointInBars].Close bars.Bars[midPointInBars].Date
        |> StockPositionWithCalculations
        |> Some
    
    let dailyPlAndGain = PositionAnalysis.dailyPLAndGain bars sold
    
    dailyPlAndGain.DailyClose.Data |> should not' (be Empty)
    dailyPlAndGain.DailyObv.Data |> should not' (be Empty)
    dailyPlAndGain.DailyProfit.Data |> should not' (be Empty)
    dailyPlAndGain.DailyGainPct.Data |> should not' (be Empty)
    
[<Fact>]
let ``Daily gain pct is positive for short position when price falls`` () =

    let _, bars, _ = createTestData()

    let position =
        StockPosition.openShort (Ticker("SHEL")) bars.First.Date
        |> StockPosition.sell 10m (bars.Last.Close * 2m) bars.First.Date
        |> StockPositionWithCalculations
        |> Some

    let daily = PositionAnalysis.dailyPLAndGain bars position

    daily.DailyGainPct.Data |> Seq.last |> _.Value |> should equal 50m
    daily.DailyProfit.Data |> Seq.last |> _.Value |> should equal (10m * bars.Last.Close)

[<Fact>]
let ``Stop price set, percent to stop matches stop level``() =
    
    let position, bars, _ = createTestData()
    
    let setStopAndReturnOutcomes stopPrice =
        let withStopBelow =
            position
            |> StockPosition.setStop (Some stopPrice) (position.ShareTransactions[position.ShareTransactions.Length-1].Date)
            |> StockPositionWithCalculations
        
        PositionAnalysis.generate withStopBelow bars [||]
        
    let outcomes = setStopAndReturnOutcomes (bars.Last.Close - 2m)
    
    outcomes |> Seq.exists (fun o -> o.Key = PositionAnalysis.PositionAnalysisKeys.PercentToStopLoss && o.Value < 0m) |> should equal true
    
    let outcomes = setStopAndReturnOutcomes (bars.Last.Close + 2m)
    
    outcomes |> Seq.exists (fun o -> o.Key = PositionAnalysis.PositionAnalysisKeys.PercentToStopLoss && o.Value > 0m) |> should equal true
    
[<Fact>]
let ``Short position unrealized gain is positive when price falls`` () =

    let _, bars, orders = createTestData()

    let outcomes =
        StockPosition.openShort (Ticker("SHEL")) bars.First.Date
        |> StockPosition.sell 10m (bars.Last.Close * 2m) bars.First.Date
        |> StockPosition.setStop (Some (bars.Last.Close * 3m)) bars.First.Date
        |> StockPositionWithCalculations
        |> fun position -> PositionAnalysis.generate position bars orders

    let value key = outcomes |> Seq.find (fun o -> o.Key = key) |> _.Value

    value PositionAnalysis.PositionAnalysisKeys.UnrealizedGain |> should equal 0.5m
    value PositionAnalysis.PositionAnalysisKeys.TotalReturn |> should equal (10m * bars.Last.Close)

[<Fact>]
let ``Stop price set, for short position, percent to stop matches stop level`` () =
    
    let _, bars, _ = createTestData()
    
    let position =
        StockPosition.openShort (Ticker("SHEL")) bars.First.Date
        |> StockPosition.sell 10m 50m bars.First.Date
        
    let setStopAndReturnOutcomes stopPrice =
        let withStopBelow =
            position
            |> StockPosition.setStop (Some stopPrice) (position.ShareTransactions[position.ShareTransactions.Length-1].Date)
            |> StockPositionWithCalculations
        
        PositionAnalysis.generate withStopBelow bars [||]
        
    let outcomes = setStopAndReturnOutcomes (bars.Last.Close + 2m)
    
    outcomes |> Seq.exists (fun o -> o.Key = PositionAnalysis.PositionAnalysisKeys.PercentToStopLoss && o.Value < 0m) |> should equal true
    
    let outcomes = setStopAndReturnOutcomes (bars.Last.Close - 2m)
    
    outcomes |> Seq.exists (fun o -> o.Key = PositionAnalysis.PositionAnalysisKeys.PercentToStopLoss && o.Value > 0m) |> should equal true
    
    
[<Fact>]
let ``Stop above sma20 outcome is added`` () =
    
    let position, bars, _ = createTestData()
    
    let withStop =
        position
        |> StockPosition.setStop (Some bars.Last.Close) bars.Last.Date
        |> StockPositionWithCalculations
    
    let outcomes = PositionAnalysis.generate withStop bars [||]
    
    outcomes |> Seq.exists (fun o -> o.Key = PositionAnalysis.PositionAnalysisKeys.StopDiffToSMA20Pct && o.Value > 0m) |> should equal true
    
[<Fact>]
let ``Stop above sma 20 does not blow up with no sma20`` () =
    
    let _, bars, _ = createTestData()
    
    let smallAmountOfBars = bars.LatestOrAll 5
    
    let position =
        StockPosition.openLong (Ticker("SHEL")) smallAmountOfBars.First.Date
        |> StockPosition.buy 10m 100m smallAmountOfBars.First.Date
        |> StockPosition.setStop (Some smallAmountOfBars.Last.Close) smallAmountOfBars.Last.Date
        |> StockPositionWithCalculations
    
    let outcomes = PositionAnalysis.generate position smallAmountOfBars [||]
    
    outcomes |> Seq.exists (fun o -> o.Key = PositionAnalysis.PositionAnalysisKeys.StopDiffToSMA20Pct && o.Value = 0m) |> should equal true
    
[<Fact>]
let ``When position is opened before the available data, analysis takes all bars`` () =
    
    let _, bars, _ = createTestData()
    
    let position =
        StockPosition.openLong (Ticker("SHEL")) (bars.First.Date.AddDays(-1))
        |> StockPosition.buy 10m 100m (bars.First.Date.AddDays(-1))
        |> StockPosition.setStop (Some 90m) (bars.First.Date.AddDays(-1))
        |> StockPositionWithCalculations
        
    let outcomes = PositionAnalysis.generate position bars [||]
    
    outcomes |> Seq.exists (fun o -> o.Key = PositionAnalysis.PositionAnalysisKeys.DaysHeld && o.Value > 0m) |> should equal true
    
[<Fact>]
let ``correlations works`` () =
    
    let _, bars, _ = createTestData()
    
    // duplicate bars closing array
    let matrix = Array.init 10 (fun _ -> bars.Bars)
    
    let correlations = PositionAnalysis.correlations matrix
    
    correlations |> should not' (be Empty)
    correlations |> Array.head |> should not' (be Empty)
    correlations |> Array.head |> Array.head |> should be (equal 1.0)
    
[<Fact>]
let ``correlations of unequal sizes return zero``() =
    
    let _, bars, _ = createTestData()
    
    let data = bars.Bars
    let matrix = Array.init 10 (fun i -> if i = 1 then data[0..data.Length-2] else data)
    
    let correlations = PositionAnalysis.correlations matrix
    
    correlations |> should not' (be Empty)
    correlations |> Array.head |> should not' (be Empty)
    correlations |> Array.item 1 |> Array.head |> should be (equal 0.0)
    
    // correlation for the index 1 across all other indexes should be zero
    correlations
    |> Array.iter(fun row -> row |> Array.item 1 |> should be (equal 0.0))
