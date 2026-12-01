module csvparsertests.CSVParserTests

open System
open System.Globalization
open Xunit
open core.fs.Adapters.CSV
open csvparser.fs

let private parser = CSVParser() :> ICSVParser
let private writer = CsvWriterImpl() :> ICSVWriter

type TradeRecord =
    {
        Date: DateTimeOffset
        TransactionId: string
        Quantity: Nullable<decimal>
        Price: decimal
    }

    // must not be treated as a column
    member this.IsEmpty = this.Quantity.HasValue |> not

type LowercaseRecord =
    {
        amount: int
        ``type``: string
        date: Nullable<DateTimeOffset>
    }

type WriteRecord =
    {
        Name: string
        Count: int
        Price: decimal
        Purchased: bool
    }

let private parse<'T> content =
    match parser.Parse<'T> content with
    | Ok records -> records |> Seq.toList
    | Error error -> failwith error.Message

[<Fact>]
let ``Parses records, matching headers by name regardless of case, spaces and order`` () =
    let records =
        parse<TradeRecord> "PRICE,Transaction Id,date,Extra,quantity\r\n\"1,234.56\",abc,2024-01-02T03:04:05Z,ignored,-2\r\n"

    let record = Assert.Single records
    Assert.Equal(1234.56m, record.Price)
    Assert.Equal("abc", record.TransactionId)
    Assert.Equal(DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.Zero), record.Date)
    Assert.Equal(-2m, record.Quantity.Value)

[<Fact>]
let ``Parses lowercase fields`` () =
    let record = parse<LowercaseRecord> "amount,type,date\n5,buy,01/15/2024\n" |> Assert.Single
    Assert.Equal(5, record.amount)
    Assert.Equal("buy", record.``type``)
    Assert.Equal(DateTime(2024, 1, 15), record.date.Value.DateTime)

[<Fact>]
let ``Empty values become null or empty string`` () =
    let record = parse<TradeRecord> "Date,TransactionId,Quantity,Price\n2024-01-02,,,1\n" |> Assert.Single
    Assert.False(record.Quantity.HasValue)
    Assert.Equal("", record.TransactionId)

[<Fact>]
let ``Skips end of file marker and blank lines`` () =
    let records =
        parse<LowercaseRecord> "amount,type,date\n\n1,buy,\n\n2,sell,\n***END OF FILE***\n"

    Assert.Equal<int list>([ 1; 2 ], records |> List.map _.amount)

[<Fact>]
let ``Quoted values keep commas, quotes and line breaks`` () =
    let record = parse<LowercaseRecord> "amount,type,date\n1,\"a, \"\"b\"\"\nc\",\n" |> Assert.Single
    Assert.Equal("a, \"b\"\nc", record.``type``)

[<Fact>]
let ``Comma is always the delimiter`` () =
    let record = parse<LowercaseRecord> "amount,type,date\n1,a;b;c;d|e,\n" |> Assert.Single
    Assert.Equal("a;b;c;d|e", record.``type``)

[<Fact>]
let ``Missing headers are an error`` () =
    match parser.Parse<LowercaseRecord> "amount,date\n1,\n" with
    | Ok _ -> failwith "expected an error"
    | Error error ->
        Assert.StartsWith("Header validation failed: ", error.Message)
        Assert.Contains("type", error.Message, StringComparison.OrdinalIgnoreCase)

[<Fact>]
let ``Header only content has no records`` () =
    Assert.Empty(parse<LowercaseRecord> "amount,type,date\n")

[<Theory>]
[<InlineData("amount,type,date\nabc,buy,\n")>] // not a number
[<InlineData("amount,type,date\n,buy,\n")>] // required value is empty
[<InlineData("amount,type,date\n1,buy\n")>] // row is too short
[<InlineData("amount,type,date\n1,bu\"y,\n")>] // stray quote
let ``Invalid rows throw`` (content: string) =
    Assert.ThrowsAny<Exception>(fun () -> parser.Parse<LowercaseRecord> content |> ignore) |> ignore

[<Fact>]
let ``Writes header and records`` () =
    let csv =
        writer.Generate
            [
                { Name = "plain"; Count = 1; Price = 1.50m; Purchased = true }
                { Name = null; Count = -2; Price = 1234.5m; Purchased = false }
            ]

    Assert.Equal("Name,Count,Price,Purchased\r\nplain,1,1.50,True\r\n,-2,1234.5,False\r\n", csv)

[<Fact>]
let ``Writes header when there are no records`` () =
    Assert.Equal("Name,Count,Price,Purchased\r\n", writer.Generate(Seq.empty<WriteRecord>))

[<Theory>]
[<InlineData("a,b", "\"a,b\"")>]
[<InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")>]
[<InlineData("line\nbreak", "\"line\nbreak\"")>]
[<InlineData("cr\rbreak", "\"cr\rbreak\"")>]
[<InlineData(" padded", "\" padded\"")>]
[<InlineData("padded ", "\"padded \"")>]
[<InlineData("in side", "in side")>]
[<InlineData("", "")>]
[<InlineData("=1+1", "=1+1")>]
[<InlineData("-5%", "-5%")>]
[<InlineData("\tx", "\"\tx\"")>]
[<InlineData("é€", "é€")>]
let ``Quotes values only when needed`` (value: string, expected: string) =
    let csv = writer.Generate [ { Name = value; Count = 0; Price = 0m; Purchased = true } ]
    Assert.Equal($"Name,Count,Price,Purchased\r\n{expected},0,0,True\r\n", csv)

[<Fact>]
let ``Output does not depend on the current culture`` () =
    let original = CultureInfo.CurrentCulture

    try
        CultureInfo.CurrentCulture <- CultureInfo("de-DE")
        let csv = writer.Generate [ { Name = "x"; Count = 1; Price = 1.5m; Purchased = true } ]
        Assert.Equal("Name,Count,Price,Purchased\r\nx,1,1.5,True\r\n", csv)
        Assert.Equal(1.5m, (parse<TradeRecord> "Date,TransactionId,Quantity,Price\n2024-01-02,a,,1.5\n").Head.Price)
    finally
        CultureInfo.CurrentCulture <- original

[<Fact>]
let ``Empty content is a header error`` () =
    match parser.Parse<LowercaseRecord> "" with
    | Ok _ -> failwith "expected an error"
    | Error error -> Assert.StartsWith("Header validation failed: ", error.Message)

[<Fact>]
let ``Byte order mark is ignored`` () =
    Assert.Single(parse<LowercaseRecord> "﻿amount,type,date\n1,buy,\n") |> ignore
