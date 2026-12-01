namespace csvparser.fs

open System
open System.Text.RegularExpressions
open CsvHelper
open core.fs
open core.fs.Adapters.CSV

type CSVParser() =

    // remove spaces and ignore the case so that CSVs produced by various
    // services like TD Ameritrade, etc. can be parsed correctly
    let normalize (header: string) =
        Regex.Replace(header, @"\s", String.Empty).ToLowerInvariant()

    let options =
        CsvReaderOptions(
            // otherwise it gets detected from the content
            Separator = Nullable ',',
            MalformedData = CsvMalformedDataHandling.Throw,
            MissingField = CsvMissingFieldHandling.Throw,
            // TD Ameritrade includes ***END OF FILE*** at the end
            ShouldSkipRecord = (fun row -> row.FieldCount = 0 || row.GetString(0) = "***END OF FILE***")
        )

    interface ICSVParser with
        member _.Parse<'T>(content: string) : Result<seq<'T>, ServiceError> =
            let names = RecordFields.names<'T> ()
            let toRecord = RecordFields.reader<'T> ()

            use csv = CsvReader.FromText(content, options)
            csv.ReadHeader()

            let headers = csv.Headers |> Seq.map normalize |> Seq.toArray

            let columns =
                names |> Array.map (fun name -> headers |> Array.tryFindIndex ((=) (normalize name)))

            let missing =
                Array.zip names columns |> Array.filter (snd >> Option.isNone) |> Array.map fst

            match missing with
            | [||] ->
                let records =
                    [
                        while csv.Read() do
                            columns |> Array.map (fun column -> csv.GetString column.Value) |> toRecord
                    ]

                Ok(records :> seq<'T>)
            | _ ->
                let missingNames = missing |> String.concat ", "
                Error(ServiceError($"Header validation failed: missing {missingNames}"))
