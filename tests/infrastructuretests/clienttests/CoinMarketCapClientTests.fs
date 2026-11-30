[<Xunit.Trait("Category", "Integration")>]
module clienttests.CoinMarketCapClientTests

open Xunit
open coinmarketcap
open core.fs.Adapters.Cryptos
open testutils

// lazy so the token is only read when an integration test actually runs
let private client = lazy (CoinMarketCapClient(None, CredsHelper.GetCoinMarketCapToken()))

let private verifyBTC (btc: Datum) =
    Assert.NotNull(btc)
    Assert.True(btc.quote.Value.USD.Value.price > 0m)
    Assert.Equal(1, btc.cmc_rank)
    Assert.Equal("BTC", btc.symbol)
    Assert.Equal("Bitcoin", btc.name)

[<Fact>]
let ``Get all works`` () = task {
    let! listings = client.Value.GetAll()

    Assert.NotNull(listings)
    Assert.True(listings.data.Length > 0)

    match listings.TryGet "BTC" with
    | Some btc -> verifyBTC btc
    | None -> failwith "BTC not found in listings"
}

[<Fact>]
let ``Get works`` () = task {
    let! btc = client.Value.Get("BTC")

    match btc with
    | Some btc -> verifyBTC btc
    | None -> failwith "BTC not found"
}

[<Fact>]
let ``Get many works`` () = task {
    let! data = client.Value.Get([ "BTC"; "ETH" ] :> string seq)

    verifyBTC data["BTC"]
    Assert.NotNull(data["ETH"])
}
