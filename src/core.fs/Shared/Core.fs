// Ported from the C# core project: event-sourcing base types and shared value types.
// Namespace and type names are kept as-is because stored event JSON references them via
// "$type" (see storage.shared EventTypeBinder) and the rest of the code base opens core.Shared.
// Behavior (equality, ordering, validation messages, serialization shape) mirrors the C# version.
namespace core.Shared

open System
open System.Collections.Generic
open System.Threading.Tasks

[<AllowNullLiteral>]
type AggregateEvent(id: Guid, aggregateId: Guid, ``when``: DateTimeOffset) =
    do
        if id = Guid.Empty then
            raise (InvalidOperationException("id cannot be empty"))

        if aggregateId = Guid.Empty then
            raise (InvalidOperationException("aggregateId cannot be empty"))

    member _.Id = id
    member _.AggregateId = aggregateId
    member _.When = ``when``

[<AllowNullLiteral>]
type IAggregateState =
    abstract Id: Guid
    abstract Apply: AggregateEvent -> unit

[<AllowNullLiteral>]
type IAggregate =
    abstract Version: int
    abstract Events: IEnumerable<AggregateEvent>

// Version counts only the events the aggregate was rebuilt from, not ones applied afterwards
// AllowNullLiteral: C# classes allowed null; storage returns null for missing aggregates
[<AbstractClass; AllowNullLiteral>]
type Aggregate<'T when 'T :> IAggregateState and 'T: (new: unit -> 'T)>(events: IEnumerable<AggregateEvent>) =
    let state = new 'T()
    let applied = List<AggregateEvent>()
    let mutable version = 0

    do
        for e in events do
            applied.Add(e)
            state.Apply(e)
            version <- version + 1

    new() = Aggregate<'T>(Seq.empty)

    member internal _.Apply(e: AggregateEvent) =
        applied.Add(e)
        state.Apply(e)

    member _.State = state
    member _.Events: IEnumerable<AggregateEvent> = applied
    member _.Version = version
    member _.Id = state.Id

    interface IAggregate with
        member this.Version = this.Version
        member this.Events = this.Events

[<Struct; CustomEquality; CustomComparison>]
type Ticker =
    val private ticker: string

    new(value: string) =
        if String.IsNullOrWhiteSpace(value) then
            // argument order matches the C# version (message and param name are swapped there)
            raise (ArgumentException("value", "Ticker cannot be blank"))
        { ticker = value.ToUpper() }

    member this.Value = this.ticker
    override this.ToString() = this.ticker

    override this.Equals(obj: obj) =
        match obj with
        | :? Ticker as other -> String.Equals(this.ticker, other.ticker)
        | _ -> false

    override this.GetHashCode() =
        match this.ticker with
        | null -> 0
        | t -> t.GetHashCode()

    interface IEquatable<Ticker> with
        member this.Equals(other: Ticker) = String.Equals(this.ticker, other.ticker)

    interface IComparable with
        member this.CompareTo(obj: obj) =
            match obj with
            | :? Ticker as other -> String.CompareOrdinal(this.ticker, other.ticker)
            | _ -> -1

[<Struct; CustomEquality; CustomComparison>]
type TradeGrade =
    val private value: string

    new(grade: string) =
        if String.IsNullOrWhiteSpace(grade) then
            raise (ArgumentException("Grade cannot be blank", nameof grade))

        // right now we allow only A, B, C
        // this feels like should be configurable by trader?
        let allowed = [ "A"; "B"; "C" ] |> List.exists (fun g -> grade.Equals(g, StringComparison.OrdinalIgnoreCase))
        if not allowed then
            raise (ArgumentException("Grade must be A, B, or C", nameof grade))

        { value = grade.ToUpper() }

    member this.Value = this.value

    // value equality, as C# structs have by default
    override this.Equals(obj: obj) =
        match obj with
        | :? TradeGrade as other -> String.Equals(this.value, other.value)
        | _ -> false

    override this.GetHashCode() =
        match this.value with
        | null -> 0
        | v -> v.GetHashCode()

    interface IComparable with
        member this.CompareTo(obj: obj) =
            match obj with
            | :? TradeGrade as other -> String.Compare(this.value, other.value, StringComparison.Ordinal)
            | _ -> raise (ArgumentException("Object is not a TradeGrade"))

[<Struct; NoComparison>]
type Transaction =
    val private aggregateId: Guid
    val private eventId: Guid
    val private ticker: Ticker
    val private description: string
    val mutable private price: decimal
    val private amount: decimal
    val private dateAsDate: DateTimeOffset
    val private isOption: bool
    val private isPL: bool

    private new(aggregateId, eventId, ticker, description, price, amount, ``when``, isOption, isPL) =
        {
            aggregateId = aggregateId
            eventId = eventId
            ticker = ticker
            description = description
            price = price
            amount = amount
            dateAsDate = ``when``
            isOption = isOption
            isPL = isPL
        }

    // property order matches the C# version so API JSON is unchanged
    member this.AggregateId = this.aggregateId
    member this.EventId = this.eventId
    member this.Ticker = this.ticker
    member this.Description = this.description
    member this.Price with get () = this.price and set (v: decimal) = this.price <- v
    member this.Amount = this.amount
    member this.DateAsDate = this.dateAsDate
    member this.Date = this.dateAsDate.ToString("yyyy-MM-dd")
    member this.AgeInDays = Math.Floor(DateTimeOffset.UtcNow.Subtract(this.dateAsDate).TotalDays)
    member this.IsOption = this.isOption
    member this.IsPL = this.isPL

    static member NonPLTx(aggregateId: Guid, eventId: Guid, ticker: Ticker, description: string, price: decimal, amount: decimal, ``when``: DateTimeOffset, isOption: bool) =
        Transaction(aggregateId, eventId, ticker, description, price, amount, ``when``, isOption, false)

    static member PLTx(aggregateId: Guid, ticker: Ticker, description: string, price: decimal, amount: decimal, ``when``: DateTimeOffset, isOption: bool) =
        Transaction(aggregateId, Guid.Empty, ticker, description, price, amount, ``when``, isOption, true)

[<AllowNullLiteral>]
type IBlobStorage =
    abstract Get<'T> : key: string -> Task<'T option>
    abstract Save<'T> : key: string * t: 'T -> Task
