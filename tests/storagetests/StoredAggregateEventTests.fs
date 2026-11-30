module storagetests.StoredAggregateEventTests

open System
open Newtonsoft.Json
open Xunit
open core.Cryptos
open core.fs.Options
open core.Routines
open storage.shared

let private ``when`` = DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.Zero)

[<Fact>]
let MovedCoreEvent_RoundTrips_AndLoadsFromLegacyAssemblyName () =
    let userId = Guid.NewGuid()
    let original = CryptoPurchased(Guid.NewGuid(), Guid.NewGuid(), ``when``, userId, "BTC", 1.5m, 100m, "notes")

    let json = StoredAggregateEvent.serializeEvent original
    let restored = Assert.IsType<CryptoPurchased>(StoredAggregateEvent.deserializeEvent json)

    Assert.Contains("\"$type\":\"core.Cryptos.CryptoPurchased, core.fs\"", json)
    Assert.Equal(original.Id, restored.Id)
    Assert.Equal(original.AggregateId, restored.AggregateId)
    Assert.Equal(original.When, restored.When)
    Assert.Equal(userId, restored.UserId)
    Assert.Equal("BTC", restored.Token)
    Assert.Equal(1.5m, restored.Quantity)
    Assert.Equal(100m, restored.DollarAmountSpent)
    Assert.Equal("notes", restored.Notes)

    // same event as persisted before it moved out of the C# core assembly
    let legacyJson = json.Replace(", core.fs\"", ", core\"")
    let legacy = Assert.IsType<CryptoPurchased>(StoredAggregateEvent.deserializeEvent legacyJson)
    Assert.Equal(original.Id, legacy.Id)
    Assert.Equal(100m, legacy.DollarAmountSpent)

[<Fact>]
let RoutineEventStoredUnderCoreAssembly_Loads () =
    // shape of RoutineCreated as persisted when it lived in the C# core assembly
    let id = Guid.NewGuid()
    let aggregateId = Guid.NewGuid()
    let userId = Guid.NewGuid()

    let json =
        "{\"$type\":\"core.Routines.RoutineCreated, core\","
        + $"\"Description\":\"desc\",\"Name\":\"name\",\"UserId\":\"{userId}\","
        + $"\"Id\":\"{id}\",\"AggregateId\":\"{aggregateId}\",\"When\":\"2024-01-02T03:04:05+00:00\"}}"

    let restored = Assert.IsType<RoutineCreated>(StoredAggregateEvent.deserializeEvent json)

    Assert.Equal(id, restored.Id)
    Assert.Equal(aggregateId, restored.AggregateId)
    Assert.Equal(``when``, restored.When)
    Assert.Equal("name", restored.Name)
    Assert.Equal("desc", restored.Description)
    Assert.Equal(userId, restored.UserId)

[<Fact>]
let CoreFsEvent_RoundTrips () =
    let original = OptionPositionOpened(Guid.NewGuid(), Guid.NewGuid(), ``when``, "AAPL")

    let json = StoredAggregateEvent.serializeEvent original
    let restored = Assert.IsType<OptionPositionOpened>(StoredAggregateEvent.deserializeEvent json)

    Assert.Contains("\"$type\":\"core.fs.Options.OptionPositionOpened, core.fs\"", json)
    Assert.Equal(original.AggregateId, restored.AggregateId)
    Assert.Equal("AAPL", restored.UnderlyingTicker)

[<Fact>]
let EventRecordedUnderCoreAssembly_ResolvesFromCoreFs () =
    // simulates an event persisted while its type lived in the C# core assembly
    // and has since been moved to core.fs with the same namespace
    let original = OptionPositionOpened(Guid.NewGuid(), Guid.NewGuid(), ``when``, "AAPL")

    let json =
        (StoredAggregateEvent.serializeEvent original)
            .Replace(
                "\"$type\":\"core.fs.Options.OptionPositionOpened, core.fs\"",
                "\"$type\":\"core.fs.Options.OptionPositionOpened, core\""
            )

    let restored = Assert.IsType<OptionPositionOpened>(StoredAggregateEvent.deserializeEvent json)

    Assert.Equal(original.AggregateId, restored.AggregateId)
    Assert.Equal("AAPL", restored.UnderlyingTicker)

[<Fact>]
let CoreAssemblyName_AlwaysResolvesFromCoreFs () =
    // the C# core assembly no longer exists; a stale core.dll in an output folder
    // must not be used, so the binder never asks for "core" itself
    let binder = EventTypeBinder()

    let resolved = binder.BindToType("core", "core.Routines.RoutineCreated")

    Assert.Equal(typeof<RoutineCreated>, resolved)
    Assert.Equal("core.fs", resolved.Assembly.GetName().Name)

[<Fact>]
let UnknownTypeUnderCoreAssembly_ReportsBothAssemblies () =
    let ex =
        Assert.Throws<JsonSerializationException>(fun () ->
            EventTypeBinder().BindToType("core", "core.Nope.DoesNotExist") |> ignore)

    Assert.Contains("'core'", ex.Message)
    Assert.Contains("'core.fs'", ex.Message)

[<Fact>]
let UnknownType_StillFails () =
    let json = "{\"$type\":\"core.Nope.DoesNotExist, core\",\"Id\":\"" + string (Guid.NewGuid()) + "\"}"

    Assert.Throws<JsonSerializationException>(fun () -> StoredAggregateEvent.deserializeEvent json |> ignore)
    |> ignore
