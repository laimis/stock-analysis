module timezonesupporttests.MarketHoursTests

open System
open Xunit
open core.fs.Adapters.Brokerage

let private marketHours = timezonesupport.MarketHours() :> IMarketHours

[<Theory>]
[<InlineData("2020-06-29T14:45:00Z", true)>]
[<InlineData("2020-06-29T13:40:00Z", true)>]
[<InlineData("2020-06-29T12:40:00Z", false)>]
let ``Is on`` (time: string) (isActiveMarket: bool) =
    Assert.Equal(isActiveMarket, marketHours.IsMarketOpen(DateTimeOffset.Parse(time)))
