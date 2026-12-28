namespace csvparser.fs

open System
open System.Globalization
open System.Reflection
open Microsoft.FSharp.Reflection

/// CsvHelper maps records with a C# source generator that does not run for F# projects,
/// so F# records are mapped here by their fields.
module internal RecordFields =

    let private culture = CultureInfo.InvariantCulture

    let private converters: (Type * (string -> obj)) list =
        [
            typeof<string>, box
            typeof<int>, (fun s -> Int32.Parse(s, NumberStyles.Integer, culture) |> box)
            typeof<decimal>, (fun s -> Decimal.Parse(s, NumberStyles.Number, culture) |> box)
            typeof<bool>, (fun s -> Boolean.Parse s |> box)
            typeof<DateTimeOffset>, (fun s -> DateTimeOffset.Parse(s, culture, DateTimeStyles.None) |> box)
        ]

    let private converterFor (field: PropertyInfo) : string -> obj =
        let find (fieldType: Type) =
            match converters |> List.tryFind (fun (t, _) -> t = fieldType) with
            | Some(_, convert) -> convert
            | None -> raise (NotSupportedException($"CSV field {field.Name} has unsupported type {fieldType}"))

        match Nullable.GetUnderlyingType field.PropertyType with
        | null -> find field.PropertyType
        | underlying ->
            let convert = find underlying
            fun s -> if String.IsNullOrEmpty s then null else convert s

    /// Field names of a public record, in declaration order
    let names<'T> () =
        FSharpType.GetRecordFields typeof<'T> |> Array.map _.Name

    let reader<'T> () : string array -> 'T =
        let fields = FSharpType.GetRecordFields typeof<'T>
        let converts = fields |> Array.map converterFor
        let make = FSharpValue.PreComputeRecordConstructor typeof<'T>

        fun values ->
            values
            |> Array.mapi (fun i value ->
                try
                    converts[i] value
                with ex ->
                    raise (FormatException($"'{value}' is not a valid value for {fields[i].Name}", ex)))
            |> make
            :?> 'T

    let writer<'T> () : 'T -> string array =
        FSharpType.GetRecordFields typeof<'T> |> Array.iter (converterFor >> ignore)
        let read = FSharpValue.PreComputeRecordReader typeof<'T>
        fun record -> read (box record) |> Array.map (fun value -> Convert.ToString(value, culture))
