module coretests.fs.Shared.TickerTests

open System
open Xunit
open core.Shared

[<Fact>]
let ``Null ticker fails`` () =
    Assert.Throws<ArgumentException>(fun () -> Ticker(null) |> ignore) |> ignore
