using System.Globalization;
using System.Text.Json;
using ClassLibrary.ImportAndStaging.Models;
using Microsoft.VisualBasic.FileIO;

namespace ClassLibrary.ImportAndStaging.Services;

public sealed class HoursCsvReader
{
    public const int MaxRows = 20000;
    private const decimal MaxStoredQuantity = 99999999999999.9999m;

    public HoursImportPreview Read(string contents, HoursImportOptions options, string delimiter = ",")
    {
        options.Validate();
        if (delimiter is not ("," or ";"))
        {
            throw new ArgumentException("Choose comma or semicolon.", nameof(delimiter));
        }

        using var parser = new TextFieldParser(new StringReader(contents));
        parser.SetDelimiters(delimiter);
        parser.HasFieldsEnclosedInQuotes = true;
        parser.TrimWhiteSpace = true;
        var headers = ReadFields(parser).Select(value => value.Trim().TrimStart('\uFEFF')).ToArray();
        var otherDelimiter = delimiter == "," ? ";" : ",";
        if (headers.Length == 1 && headers[0].Contains(otherDelimiter, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"The header appears to use {(otherDelimiter == ";" ? "semicolons" : "commas")}. Select the matching CSV delimiter, then validate again.");
        }

        if (headers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != headers.Length)
        {
            throw new InvalidDataException("The CSV contains duplicate column names.");
        }

        string? FindHeader(params string[] names)
        {
            var matches = headers.Where(header => names.Contains(header, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (matches.Length > 1)
            {
                throw new InvalidDataException($"Multiple columns represent {names[0]}; keep one column.");
            }

            return matches.SingleOrDefault();
        }

        var employeeHeader = FindHeader("Employee Code", "EmployeeCode");
        if (options.Layout is HoursImportContract.Salaried or HoursImportContract.SalariedShift
            && FindHeader("Norm") is not null)
        {
            throw new InvalidDataException("This export includes Norm. Choose the Contract layout to retain normal hours as well as OT, Sunday and PPH quantities.");
        }

        var columns = HoursImportContract.Columns(options.Layout)
            .Select(column => (column.Code, column.Header, SourceHeader: column.Header == "SunOT"
                ? FindHeader("SunOT", "Sun OT")
                : FindHeader(column.Header)))
            .ToArray();
        var missing = columns.Where(column => column.SourceHeader is null).Select(column => column.Header).ToList();
        if (employeeHeader is null)
        {
            missing.Insert(0, "Employee Code");
        }

        if (missing.Count > 0)
        {
            throw new InvalidDataException("Missing columns for the selected layout: " + string.Join(", ", missing)
                + ". Check the export layout and ensure the first CSV row contains the column headings.");
        }

        var rows = new List<PreparedHoursRow>();
        var issues = new List<ImportIssue>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (!parser.EndOfData)
        {
            if (rows.Count >= MaxRows)
            {
                throw new InvalidDataException($"The CSV exceeds {MaxRows} employee rows.");
            }

            var sourceRow = checked((int)parser.LineNumber);
            var values = ReadFields(parser);
            if (values.Length != headers.Length)
            {
                throw new InvalidDataException($"Row {sourceRow} does not match the column count.");
            }

            var raw = headers.Zip(values).ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.OrdinalIgnoreCase);
            string? Get(string name) => raw.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
                ? value.Trim()
                : null;
            void Issue(string field, string rule, string message) => issues.Add(new ImportIssue
            {
                SourceRowNumber = sourceRow,
                SourceField = field,
                RuleCode = rule,
                Message = message,
                Severity = "Error"
            });
            DateTime? Date(string name)
            {
                var text = Get(name);
                if (text is null)
                {
                    return null;
                }

                if (DateTime.TryParseExact(text, ["dd/MM/yyyy", "d/M/yyyy", "yyyy/MM/dd", "yyyy-MM-dd"],
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    return date.Date;
                }

                Issue(name, "InvalidDate", "Use dd/MM/yyyy, yyyy/MM/dd or yyyy-MM-dd.");
                return null;
            }

            var before = issues.Count;
            var record = new HoursImportRecord
            {
                EmployeeCode = Get(employeeHeader!),
                DateEngaged = Date("Date Engaged"),
                WorkDate = Date("Work Date")
            };
            if (record.EmployeeCode is null)
            {
                Issue("Employee Code", "Required", "An employee code is required to link these hours.");
            }
            else if (record.EmployeeCode.Length > 30)
            {
                Issue("Employee Code", "TooLong", "The employee code exceeds 30 characters.");
            }

            if (record.WorkDate < options.PeriodStart.Date || record.WorkDate > options.PeriodEnd.Date)
            {
                Issue("Work Date", "InvalidRange", "The work date must fall within the selected reporting period.");
            }

            if (record.DateEngaged > (record.WorkDate ?? options.PeriodEnd.Date))
            {
                Issue("Date Engaged", "InvalidRange", "The engagement cannot start after the hours date or reporting period.");
            }

            foreach (var column in columns)
            {
                var text = Get(column.SourceHeader!);
                if (text is null)
                {
                    continue; // A missing quantity is not an invented zero.
                }

                if (!TryQuantity(text, options.HoursFormat, out var quantity, out var minutes))
                {
                    Issue(column.Header, "InvalidHours", options.HoursFormat == HoursImportContract.HoursMinutes
                        ? "Use nonnegative H.MM with minutes 00–59 (138.02 = 138h 02m; 149.3 = 149h 30m). Values are not guessed."
                        : "Use nonnegative decimal hours with a dot and at most four decimal places. Values are not rounded.");
                    continue;
                }

                record.Values.Add(new HoursImportValue(column.Code, quantity, minutes));
            }

            if (record.Values.Count == 0 && before == issues.Count)
            {
                Issue("Hours", "MissingHours", "Supply at least one quantity; use 0 for an explicit zero.");
            }

            var key = $"{record.EmployeeCode}|{record.DateEngaged:yyyy-MM-dd}|{record.WorkDate:yyyy-MM-dd}";
            if (!keys.Add(key))
            {
                Issue("Employee Code", "DuplicateHoursRow", "This employee/date combination appears more than once in the file.");
            }

            rows.Add(new PreparedHoursRow(sourceRow, JsonSerializer.Serialize(raw), JsonSerializer.Serialize(record),
                before == issues.Count ? "Valid" : "Invalid"));
        }

        if (rows.Count == 0)
        {
            throw new InvalidDataException("The CSV contains no hours rows.");
        }

        return new HoursImportPreview(rows, issues);
    }

    private static bool TryQuantity(string text, string format, out decimal quantity, out decimal minutes)
    {
        minutes = 0;
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out quantity)
            || quantity < 0 || quantity > MaxStoredQuantity || text.Count(character => character == '.') > 1)
        {
            return false;
        }

        var fraction = text.Contains('.') ? text[(text.IndexOf('.') + 1)..] : "";
        var precision = format == HoursImportContract.HoursMinutes ? 2 : 4;
        if (fraction.Length > precision || !text.All(character => char.IsAsciiDigit(character) || character == '.'))
        {
            return false;
        }

        if (format == HoursImportContract.HoursMinutes)
        {
            var minutePart = (quantity - decimal.Floor(quantity)) * 100;
            if (minutePart >= 60)
            {
                return false;
            }

            minutes = decimal.Floor(quantity) * 60 + minutePart;
        }
        else
        {
            minutes = quantity * 60;
        }

        return minutes <= MaxStoredQuantity;
    }

    private static string[] ReadFields(TextFieldParser parser)
    {
        try
        {
            return parser.ReadFields() ?? [];
        }
        catch (MalformedLineException exception)
        {
            throw new InvalidDataException("The hours CSV is malformed. Check quoting and the selected delimiter.", exception);
        }
    }
}
