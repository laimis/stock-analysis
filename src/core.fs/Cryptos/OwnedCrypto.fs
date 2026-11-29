// Ported from the C# core project. Namespace and type names are kept as-is because stored
// event JSON references them via "$type" (see storage.shared EventTypeBinder).
// Behavior intentionally mirrors the C# version, including its quirks (see notes inline).
namespace core.Cryptos

open System
open System.Collections.Generic
open System.Runtime.InteropServices
open core.Shared

[<Struct>]
type Token =
    val private symbol: string

    new(symbol: string) =
        if String.IsNullOrWhiteSpace(symbol) then
            // argument order matches the C# version (message and param name are swapped there)
            raise (ArgumentException("symbol", "Symbol cannot be blank"))
        { symbol = symbol.ToUpper() }

    member this.Value = this.symbol

    static member op_Implicit(t: Token) : string = t.symbol
    static member op_Implicit(s: string) : Token = Token(s)

type ICryptoTransaction =
    abstract Id: Guid
    abstract When: DateTimeOffset
    abstract Quantity: decimal
    abstract DollarAmount: decimal
    abstract Token: string
    abstract Notes: string

type CryptoObtained(id, aggregateId, ``when``, token: string, userId: Guid) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Token = token
    member _.UserId = userId

type CryptoDeleted(id, aggregateId, ``when``) =
    inherit AggregateEvent(id, aggregateId, ``when``)

type CryptoTransactionDeleted(id, aggregateId, transactionId: Guid, ``when``) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.TransactionId = transactionId

type CryptoPurchased(id, aggregateId, ``when``, userId: Guid, token: string, quantity: decimal, dollarAmountSpent: decimal, notes: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.UserId = userId
    member _.Token = token
    member _.Quantity = quantity
    member _.DollarAmountSpent = dollarAmountSpent
    member _.Notes = notes
    member _.DollarAmount = dollarAmountSpent
    interface ICryptoTransaction with
        member this.Id = this.Id
        member this.When = this.When
        member _.Quantity = quantity
        member _.DollarAmount = dollarAmountSpent
        member _.Token = token
        member _.Notes = notes

type CryptoSold(id, aggregateId, ``when``, userId: Guid, token: string, quantity: decimal, dollarAmountReceived: decimal, notes: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.UserId = userId
    member _.Token = token
    member _.Quantity = quantity
    member _.DollarAmountReceived = dollarAmountReceived
    member _.Notes = notes
    member _.DollarAmount = dollarAmountReceived
    interface ICryptoTransaction with
        member this.Id = this.Id
        member this.When = this.When
        member _.Quantity = quantity
        member _.DollarAmount = dollarAmountReceived
        member _.Token = token
        member _.Notes = notes

type CryptoAwarded(id, aggregateId, ``when``, userId: Guid, token: string, quantity: decimal, dollarAmountWorth: decimal, notes: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.UserId = userId
    member _.Token = token
    member _.Quantity = quantity
    member _.DollarAmountWorth = dollarAmountWorth
    member _.Notes = notes
    member _.DollarAmount = dollarAmountWorth
    interface ICryptoTransaction with
        member this.Id = this.Id
        member this.When = this.When
        member _.Quantity = quantity
        member _.DollarAmount = dollarAmountWorth
        member _.Token = token
        member _.Notes = notes

type CryptoYielded(id, aggregateId, ``when``, userId: Guid, token: string, quantity: decimal, dollarAmountWorth: decimal, notes: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.UserId = userId
    member _.Token = token
    member _.Quantity = quantity
    member _.DollarAmountWorth = dollarAmountWorth
    member _.Notes = notes
    member _.DollarAmount = dollarAmountWorth
    interface ICryptoTransaction with
        member this.Id = this.Id
        member this.When = this.When
        member _.Quantity = quantity
        member _.DollarAmount = dollarAmountWorth
        member _.Token = token
        member _.Notes = notes

// Public fields (not properties), as in the C# version. System.Text.Json skips fields,
// so these serialize as {} wherever the state is returned directly; kept to avoid changing that.
type CryptoTransaction =
    val mutable AggregateId: Guid
    val mutable TransactionId: Guid
    val mutable Token: string
    val mutable Description: string
    val mutable Price: decimal
    val mutable Debit: decimal
    val mutable Credit: decimal
    val mutable When: DateTimeOffset

    new(aggregateId, transactionId, token, description, price, debit, credit, ``when``) =
        {
            AggregateId = aggregateId
            TransactionId = transactionId
            Token = token
            Description = description
            Price = price
            Debit = debit
            Credit = credit
            When = ``when``
        }

    static member internal DebitTx(aggregateId, transactionId, token, description, price, dollarAmount, ``when``) =
        CryptoTransaction(aggregateId, transactionId, token, description, price, dollarAmount, 0m, ``when``)

    static member internal CreditTx(aggregateId, transactionId, token, description, price, dollarAmount, ``when``) =
        CryptoTransaction(aggregateId, transactionId, token, description, price, 0m, dollarAmount, ``when``)

    member this.ToSharedTransaction() =
        let amount = if this.Credit > 0m then this.Credit else this.Debit
        Transaction.NonPLTx(this.AggregateId, this.TransactionId, Ticker(this.Token), this.Description, this.Price, amount, this.When, isOption = false)

// models a position from the time the first token is bought until the last one is sold
type PositionInstance(token: string) =
    let mutable firstOpen = Nullable<DateTimeOffset>()
    let mutable quantity = 0m
    let mutable cost = 0m
    let mutable ``return`` = 0m
    let mutable closed = Nullable<DateTimeOffset>()

    // property order matches the C# version so API JSON is unchanged
    member this.DaysHeld =
        if firstOpen.HasValue then
            let until = if not this.IsClosed then DateTimeOffset.UtcNow else closed.Value
            int (until - firstOpen.Value).TotalDays
        else 0
    member _.Cost = cost
    member _.Return = ``return``
    member _.Percentage = if cost = 0m then 0m else Math.Round((``return`` - cost) / cost, 4)
    member _.Profit = ``return`` - cost
    member _.IsClosed = closed.HasValue
    member _.Token = token
    member _.Closed = closed

    member _.Buy(qty: decimal, dollarAmountSpent: decimal, ``when``: DateTimeOffset) =
        if quantity = 0m then
            firstOpen <- Nullable ``when``
        quantity <- quantity + qty
        cost <- cost + dollarAmountSpent

    member _.Sell(qty: decimal, dollarAmountReceived: decimal, ``when``: DateTimeOffset) =
        quantity <- quantity - qty
        if quantity < 0m then
            raise (InvalidOperationException("Transaction would make amount owned invalid"))
        if quantity = 0m then
            closed <- Nullable ``when``
        ``return`` <- ``return`` + dollarAmountReceived

type OwnedCryptoState() =
    let mutable id = Guid.Empty
    let mutable token: string = null
    let mutable userId = Guid.Empty
    let mutable quantity = 0m
    let mutable cost = 0m
    let mutable daysHeld = 0
    let mutable daysSinceLastTransaction = 0
    let transactions = List<CryptoTransaction>()
    let buyOrSell = List<ICryptoTransaction>()
    let deletes = HashSet<Guid>()
    let positionInstances = List<PositionInstance>()
    let awards = List<CryptoAwarded>()
    let yields = List<CryptoYielded>()

    let stateUpdateLoop () =
        let mutable qty = 0m
        let mutable cst = 0m
        let txs = List<CryptoTransaction>()
        let mutable oldestOpen = Nullable<DateTimeOffset>()
        let instances = List<PositionInstance>()
        let mutable lastTransaction = DateTimeOffset.UtcNow

        let purchase (st: ICryptoTransaction) =
            lastTransaction <- st.When
            if qty = 0m then
                oldestOpen <- Nullable st.When
                instances.Add(PositionInstance(token))
            qty <- qty + st.Quantity
            cst <- cst + st.DollarAmount
            txs.Add(
                CryptoTransaction.DebitTx(
                    id, st.Id, token,
                    String.Format("Purchased {0} for ${1}", st.Quantity, st.DollarAmount),
                    st.DollarAmount / st.Quantity, st.DollarAmount, st.When))
            // throws if a purchase follows a sell that took quantity negative (no instance yet); same as C#
            instances[instances.Count - 1].Buy(st.Quantity, st.DollarAmount, st.When)

        let sell (st: ICryptoTransaction) =
            // TODO (carried over): this should never happen but in prod a sell can come before a purchase
            if instances.Count > 0 then
                instances[instances.Count - 1].Sell(st.Quantity, st.DollarAmount, st.When)
            lastTransaction <- st.When
            txs.Add(
                CryptoTransaction.CreditTx(
                    id, st.Id, token,
                    String.Format("Sold {0} for ${1}", st.Quantity, st.DollarAmount),
                    st.DollarAmount / st.Quantity, st.DollarAmount, st.When))
            qty <- qty - st.Quantity
            cst <- cst - st.DollarAmount

        // sortBy is stable, so equal timestamps keep insertion order (C# used ThenBy(IndexOf))
        for st in buyOrSell |> Seq.sortBy _.When do
            if not (deletes.Contains st.Id) then
                match st with
                | :? CryptoPurchased -> purchase st
                | :? CryptoSold -> sell st
                | _ -> ()

                if qty = 0m then
                    cst <- 0m
                    oldestOpen <- Nullable()

        for a in awards do
            if not (deletes.Contains a.Id) then
                if qty = 0m then
                    oldestOpen <- Nullable a.When
                qty <- qty + a.Quantity

        for y in yields do
            if not (deletes.Contains y.Id) then
                qty <- qty + y.Quantity

        quantity <- qty
        cost <- cst
        transactions.Clear()
        transactions.AddRange(txs)
        positionInstances.Clear()
        positionInstances.AddRange(instances)

        daysHeld <-
            if oldestOpen.HasValue then
                int (Math.Floor(DateTimeOffset.UtcNow.Subtract(oldestOpen.Value).TotalDays))
            else 0

        daysSinceLastTransaction <- int (DateTimeOffset.UtcNow.Subtract(lastTransaction).TotalDays)

    // property order matches the C# version so API JSON is unchanged
    member _.Id = id
    member _.Token = token
    member _.UserId = userId
    member _.Quantity = quantity
    member _.Cost = cost
    // throws DivideByZeroException when quantity is 0; same as C#
    member _.AverageCost = cost / quantity
    member _.Transactions = transactions
    member internal _.BuyOrSell = buyOrSell
    member internal _.Deletes = deletes
    member _.PositionInstances = positionInstances
    member this.Description = String.Format("{0} tokens at avg cost {1}", quantity, Math.Round(this.AverageCost, 2))
    member _.DaysHeld = daysHeld
    member _.DaysSinceLastTransaction = daysSinceLastTransaction
    member _.UndeletedBuysOrSells: IEnumerable<AggregateEvent> =
        buyOrSell |> Seq.filter (fun a -> not (deletes.Contains a.Id)) |> Seq.cast<AggregateEvent>
    member _.Awards = awards
    member _.Yields = yields

    member _.Apply(e: AggregateEvent) =
        match e with
        | :? CryptoObtained as o ->
            id <- o.AggregateId
            token <- o.Token
            userId <- o.UserId
        | :? CryptoPurchased as p ->
            buyOrSell.Add(p)
            stateUpdateLoop ()
        | :? CryptoSold as s ->
            buyOrSell.Add(s)
            stateUpdateLoop ()
        | :? CryptoDeleted ->
            for t in buyOrSell do
                deletes.Add(t.Id) |> ignore
            stateUpdateLoop ()
        | :? CryptoTransactionDeleted as d ->
            deletes.Add(d.TransactionId) |> ignore
            stateUpdateLoop ()
        | :? CryptoAwarded as a ->
            awards.Add(a)
            stateUpdateLoop ()
        | :? CryptoYielded as y ->
            yields.Add(y)
            stateUpdateLoop ()
        | _ -> failwith $"Unknown crypto event type: {e.GetType().FullName}"

    interface IAggregateState with
        member this.Id = this.Id
        member this.Apply e = this.Apply e

// AllowNullLiteral keeps the C# contract where storage returns null for a missing crypto
[<AllowNullLiteral>]
type OwnedCrypto =
    inherit Aggregate<OwnedCryptoState>

    new(events: IEnumerable<AggregateEvent>) = { inherit Aggregate<OwnedCryptoState>(events) }

    new(token: Token, userId: Guid) as this =
        { inherit Aggregate<OwnedCryptoState>() }
        then
            if userId = Guid.Empty then
                raise (InvalidOperationException("Missing user id"))

            this.Apply(CryptoObtained(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, token.Value, userId))

    member this.Purchase(quantity: decimal, dollarAmountSpent: decimal, date: DateTimeOffset, [<Optional; DefaultParameterValue(null: string)>] notes: string) =
        if quantity <= 0m then
            raise (InvalidOperationException("Price cannot be empty or zero"))

        if dollarAmountSpent <= 0m then
            raise (InvalidOperationException("Price cannot be empty or zero"))

        // same comparison as C# (DateTime.MinValue implicitly converted using the local offset)
        if date = DateTimeOffset(DateTime.MinValue) then
            raise (InvalidOperationException("Purchase date not specified"))

        this.Apply(CryptoPurchased(Guid.NewGuid(), this.State.Id, date, this.State.UserId, this.State.Token, quantity, dollarAmountSpent, notes))

    member this.Reward(quantity: decimal, dollarAmountWorth: decimal, date: DateTimeOffset, notes: string) =
        if quantity < 0m then
            raise (InvalidOperationException("Quantity cannot be negative quantity"))

        if dollarAmountWorth < 0m then
            raise (InvalidOperationException("dollar amount worth cannot be negative"))

        this.Apply(CryptoAwarded(Guid.NewGuid(), this.State.Id, date, this.State.UserId, this.State.Token, quantity, dollarAmountWorth, notes))

    member this.Yield(quantity: decimal, dollarAmountWorth: decimal, date: DateTimeOffset, notes: string) =
        if quantity < 0m then
            raise (InvalidOperationException("Quantity cannot be negative quantity"))

        if dollarAmountWorth < 0m then
            raise (InvalidOperationException("dollar amount worth cannot be negative"))

        this.Apply(CryptoYielded(Guid.NewGuid(), this.State.Id, date, this.State.UserId, this.State.Token, quantity, dollarAmountWorth, notes))

    member this.DeleteTransaction(transactionId: Guid) =
        if this.State.BuyOrSell |> Seq.forall (fun t -> t.Id <> transactionId) then
            raise (InvalidOperationException("Unable to find transcation to delete using id " + string transactionId))

        this.Apply(CryptoTransactionDeleted(Guid.NewGuid(), this.State.Id, transactionId, DateTimeOffset.UtcNow))

    member this.Delete() =
        this.Apply(CryptoDeleted(Guid.NewGuid(), this.State.Id, DateTimeOffset.UtcNow))

    member this.Sell(quantity: decimal, dollarAmountReceived: decimal, date: DateTimeOffset, [<Optional; DefaultParameterValue(null: string)>] notes: string) =
        if quantity > this.State.Quantity then
            raise (InvalidOperationException("Amount owned is less than what is desired to sell"))

        this.Apply(CryptoSold(Guid.NewGuid(), this.State.Id, date, this.State.UserId, this.State.Token, quantity, dollarAmountReceived, notes))
