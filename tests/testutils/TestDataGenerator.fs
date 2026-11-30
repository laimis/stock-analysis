namespace testutils

open System
open System.IO
open core.fs.Accounts
open core.fs.Adapters.Stocks
open core.Shared

type TestDataGenerator =
    static member TestDataPath = "./testdata"

    static member PriceBars(ticker: Ticker) =
        let bars =
            File.ReadAllText($"{TestDataGenerator.TestDataPath}/prices/{ticker.Value}.csv")
                .Split([| Environment.NewLine |], StringSplitOptions.RemoveEmptyEntries)
            |> Array.map (fun line -> PriceBar(line))

        PriceBars(bars, PriceFrequency.Daily)

    static member IncreasingPriceBars(?numOfBars: int) =
        let numOfBars = defaultArg numOfBars 10
        let start = DateTime.Now.AddDays(float -numOfBars)

        let bars =
            Array.init numOfBars (fun x ->
                let v = decimal x
                PriceBar(
                    DateTimeOffset(start.AddDays(float x)),
                    v,
                    v,
                    (if x = 0 then v else v - 1m),
                    v,
                    int64 x
                ))

        PriceBars(bars, PriceFrequency.Daily)

    static member RandomEmail() = $"{Guid.NewGuid()}@gmail.com"

    static member AMD = Ticker("amd")
    static member NET = Ticker("net")
    static member ENPH = Ticker("enph")
    static member TEUM = Ticker("teum")
    static member A = TradeGrade("A")
    static member B = TradeGrade("B")

    static member RandomUserId() = UserId(Guid.NewGuid())

    static member GenerateRandomTicker(random: Random) =
        let chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
        // inserting '0' at the end to make sure we don't generate real tickers
        let length = random.Next(3, 5) + 1
        // draw for every position (same Random sequence as before), then overwrite the last
        let ticker = Array.init length (fun _ -> chars[random.Next(chars.Length)])
        ticker[length - 1] <- '0'
        Ticker(String(ticker))
