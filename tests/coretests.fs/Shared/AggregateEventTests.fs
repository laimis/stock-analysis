module coretests.fs.Shared.AggregateEventTests

open System
open Xunit
open core.Shared

[<Fact>]
let ``Create with bad key fails`` () =
    Assert.Throws<InvalidOperationException>(fun () ->
        AggregateEvent(Guid.Empty, Guid.NewGuid(), DateTimeOffset.UtcNow) |> ignore)
    |> ignore

[<Fact>]
let ``Create with bad user id fails`` () =
    Assert.Throws<InvalidOperationException>(fun () ->
        AggregateEvent(Guid.NewGuid(), Guid.Empty, DateTimeOffset.UtcNow) |> ignore)
    |> ignore
