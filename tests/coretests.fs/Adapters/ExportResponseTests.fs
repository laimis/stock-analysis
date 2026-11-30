module coretests.fs.Adapters.ExportResponseTests

open Xunit
open FsUnit
open core.fs.Adapters.CSV

let private response = ExportResponse("filename", "content")

[<Fact>]
let ``Correct content type`` () = response.ContentType |> should equal "text/csv"

[<Fact>]
let ``Correct filename`` () = response.Filename |> should equal "filename"

[<Fact>]
let ``Correct content`` () = response.Content |> should equal "content"
