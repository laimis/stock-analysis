namespace csvparser.fs

open System.IO
open CsvHelper
open core.fs.Adapters.CSV

type CsvWriterImpl() =
    let options = CsvWriterOptions(Quoting = CsvQuoting.WhenNeededOrWhitespace)

    interface ICSVWriter with
        member _.Generate<'T>(rows: seq<'T>) : string =
            let toValues = RecordFields.writer<'T> ()

            use writer = new StringWriter()
            use csv = CsvWriter.Create(writer, options, true)

            let writeRow (values: string array) =
                for value in values do
                    csv.WriteField value

                csv.EndRecord()

            RecordFields.names<'T> () |> writeRow
            rows |> Seq.iter (toValues >> writeRow)

            csv.Flush()
            writer.ToString()
