using System.Globalization;
using System.Text.Json;
using ClassLibrary.ImportAndStaging.Models;
using Microsoft.VisualBasic.FileIO;

namespace ClassLibrary.ImportAndStaging.Services;

public sealed class LeaveCsvReader
{
    public static readonly string[] RequiredColumns = ["Leave Definition Code", "Entitlement", "Balance Brought Forward", "Accrued This Period", "Taken", "Balance Carried Forward"];
    public LeaveImportPreview Read(string contents, LeaveImportOptions options, string delimiter = ",")
    {
        options.Validate();
        if (delimiter is not ("," or ";"))
        {
            throw new InvalidDataException("Choose comma or semicolon.");
        }

        using var parser = new TextFieldParser(new StringReader(contents));
        parser.SetDelimiters(delimiter);
        parser.HasFieldsEnclosedInQuotes = true;
        parser.TrimWhiteSpace = true;
        string[] ReadFields()
        {
            try
            {
                return parser.ReadFields() ?? [];
            }
            catch (MalformedLineException exception)
            {
                throw new InvalidDataException("The leave CSV is malformed. Check its delimiter and quoting.", exception);
            }
        }

        bool IsPeriodRow(string[] row) => row.Length > 0 && row[0].Trim().TrimStart('\uFEFF').Equals("Period End Date", StringComparison.OrdinalIgnoreCase);
        void CheckPeriod(string? value)
        {
            if (!TryDate(value, out var date) || date != options.PeriodEnd.Date)
            {
                throw new InvalidDataException("The file's Period End Date does not match the selected reporting period end.");
            }
        }

        var headers = ReadFields();
        if (IsPeriodRow(headers))
        {
            CheckPeriod(headers.ElementAtOrDefault(1));
            headers = ReadFields();
        }

        headers = headers.Select(value => value.Trim().TrimStart('\uFEFF')).ToArray();
        if (headers.Length == 1 && (headers[0].Contains(',') || headers[0].Contains(';')))
        {
            throw new InvalidDataException("The CSV header uses another delimiter. Select comma or semicolon to match the file.");
        }

        if (headers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != headers.Length)
        {
            throw new InvalidDataException("The CSV contains duplicate column names.");
        }

        var employeeHeaders = headers.Where(header => header.Equals("EmployeeCode", StringComparison.OrdinalIgnoreCase) || header.Equals("Employee Code", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (employeeHeaders.Length != 1)
        {
            throw new InvalidDataException("Supply one Employee Code or EmployeeCode column.");
        }

        var missing = RequiredColumns.Except(headers, StringComparer.OrdinalIgnoreCase).ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidDataException("Missing leave columns: " + string.Join(", ", missing));
        }

        var rows = new List<PreparedLeaveRow>();
        var issues = new List<ImportIssue>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (!parser.EndOfData)
        {
            var sourceRow = checked((int)parser.LineNumber);
            var values = ReadFields();
            if (IsPeriodRow(values))
            {
                CheckPeriod(values.ElementAtOrDefault(1));
                continue;
            }

            if (rows.Count >= 20000)
            {
                throw new InvalidDataException("The leave file exceeds 20,000 rows.");
            }

            if (values.Length != headers.Length)
            {
                throw new InvalidDataException($"Row {sourceRow} does not match the header column count.");
            }

            var raw = headers.Zip(values).ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.OrdinalIgnoreCase);
            string? Get(string name) => raw.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
            var before = issues.Count;
            void Issue(string field, string code, string message) => issues.Add(new ImportIssue { SourceRowNumber = sourceRow, SourceField = field, RuleCode = code, Message = message, Severity = "Error" });
            decimal? Quantity(string field, bool allowNegative = true)
            {
                var value = Get(field);
                if (value is null || (value.Contains('.') && value.Length - value.IndexOf('.') - 1 > 4) || !decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var quantity) || decimal.Round(quantity, 4) != quantity || (quantity > 99999999999999.9999m || quantity < -99999999999999.9999m) || (!allowNegative && quantity < 0))
                {
                    Issue(field, "InvalidLeaveQuantity", "Supply a number with a decimal dot and up to four decimal places. Values are not rounded or replaced with zero.");
                    return null;
                }

                return quantity;
            }

            var record = new LeaveImportRecord
            {
                EmployeeCode = Get(employeeHeaders[0]),
                LeaveTypeCode = Get("Leave Definition Code"),
                Entitlement = Quantity("Entitlement", false),
                BalanceBroughtForward = Quantity("Balance Brought Forward"),
                AccruedThisPeriod = Quantity("Accrued This Period"),
                Taken = Quantity("Taken", false),
                BalanceCarriedForward = Quantity("Balance Carried Forward")
            };
            if (record.EmployeeCode is null || record.EmployeeCode.Length > 30)
            {
                Issue("Employee Code", "Required", "Supply an employee code up to 30 characters.");
            }

            if (record.LeaveTypeCode is null || record.LeaveTypeCode.Length > 30)
            {
                Issue("Leave Definition Code", "Required", "Supply a leave definition code up to 30 characters.");
            }

            if (Get("Date Engaged") is string engaged)
            {
                if (TryDate(engaged, out var date))
                {
                    record.DateEngaged = date;
                }
                else
                {
                    Issue("Date Engaged", "InvalidDate", "Use dd/MM/yyyy, yyyy/MM/dd or yyyy-MM-dd.");
                }
            }

            if (Get("Period End Date") is string end)
            {
                CheckPeriod(end);
            }

            if (!keys.Add($"{record.EmployeeCode}|{record.DateEngaged:yyyy-MM-dd}|{record.LeaveTypeCode}"))
            {
                Issue("Leave Definition Code", "DuplicateLeaveBalance", "This employee engagement and leave type appear more than once.");
            }

            rows.Add(new(sourceRow, JsonSerializer.Serialize(raw), JsonSerializer.Serialize(record), before == issues.Count ? "Valid" : "Invalid"));
        }

        if (rows.Count == 0)
        {
            throw new InvalidDataException("The CSV contains no leave balance rows.");
        }

        return new(rows, issues);
    }

    private static bool TryDate(string? text, out DateTime date) => DateTime.TryParseExact(text, ["dd/MM/yyyy", "d/M/yyyy", "yyyy/MM/dd", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}
