namespace core.fs.Mcp

type McpPage<'T> =
    {
        Total: int
        Offset: int
        Items: 'T list
    }

type McpAlert =
    {
        Identifier: string
        Ticker: string
        Description: string
        WatchedValue: decimal
        TriggeredValue: decimal
        When: System.DateTimeOffset
        SourceLists: string list
        AlertType: string
        ValueFormat: string
    }

type McpStockPosition =
    {
        Ticker: string
        Status: string
        PositionType: string
        NumberOfShares: decimal
        Opened: string
        Closed: string option
        DaysHeld: int
        AverageCostPerShare: decimal
        LastSellCostPerShare: decimal option
        AverageBuyCostPerShare: decimal
        AverageSaleCostPerShare: decimal
        CompletedPositionCostPerShare: decimal
        StopPrice: decimal option
        Cost: decimal
        RealizedProfit: decimal
        ReturnPct: decimal option
        RR: decimal option
        InitialRiskedAmount: decimal option
        RiskAmount: decimal option
        MaxDrawdown: decimal option
        MaxGain: decimal option
        MaxDrawdownFirst10Bars: decimal option
        MaxGainFirst10Bars: decimal option
        Strategy: string option
        Grade: string option
        EntryNote: string option
        GradeNote: string option
        LastTransactionDate: string option
    }

type McpOptionContract =
    {
        Side: string
        Quantity: int
        OptionType: string
        Strike: decimal
        Expiration: string
    }

type McpOptionPosition =
    {
        Ticker: string
        Status: string
        Strategy: string option
        Contracts: McpOptionContract list
        Opened: string option
        Closed: string option
        DaysHeld: int option
        Cost: decimal
        ClosingCost: decimal option
        Spread: decimal
        Risked: decimal option
        Profit: decimal option
        GainPct: decimal option
        Notes: string list
    }

type McpStockTransaction =
    {
        Ticker: string
        Side: string
        Quantity: decimal option
        Price: decimal option
        NetAmount: decimal option
        Date: string
    }

type McpOptionTransaction =
    {
        Ticker: string
        Type: string
        Strike: decimal
        OptionType: string
        Expiration: string
        Quantity: decimal
        Premium: decimal
        Filled: string
    }

type McpPriceBar =
    {
        Date: string
        Open: decimal
        High: decimal
        Low: decimal
        Close: decimal
        Volume: int64
    }

type McpPriceBars =
    {
        Ticker: string
        Frequency: string
        /// true if there were more bars than could be returned, the oldest ones are left out
        Truncated: bool
        Bars: McpPriceBar list
    }

type McpStrategySummary =
    {
        Strategy: string
        Profit: decimal option
        Invested: decimal
        Risked: decimal
        Positions: int
        GainPct: decimal option
    }

type McpDailyBalance =
    {
        Date: string
        Cash: decimal
        Equity: decimal
        LongValue: decimal
        ShortValue: decimal
    }

type McpAccountSummary =
    {
        BrokerageConnected: bool
        Equity: decimal option
        AdjustedEquity: decimal option
        CashTransferred: decimal
        Cash: decimal option
        Profit: decimal option
        LongPositions: int
        ShortPositions: int
        LongInvested: decimal
        ShortInvested: decimal
        Strategies: McpStrategySummary list
        TickersWithoutQuote: string list
        DailyBalances: McpDailyBalance list option
    }
