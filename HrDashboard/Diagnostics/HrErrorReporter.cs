using System.Globalization;
using ClassLibrary.DataAccess;
using Microsoft.Data.SqlClient;
using Microsoft.JSInterop;

namespace HrDashboard.Diagnostics;

/// <summary>Shows actionable categories and a log reference, never raw database exception text.</summary>
public sealed class HrErrorReporter(ILogger<HrErrorReporter> logger, IHostEnvironment environment)
{
    public string Report(Exception exception, string operation)
    {
        var reference = Guid.NewGuid().ToString("N")[..12];
        var sqlNumber = (exception as SqlException)?.Number;
        logger.LogError(exception, "HR request failed during {Operation}. Reference {ErrorReference}; SQL error {SqlErrorNumber}",
            operation, reference, sqlNumber);

        var code = exception is HrConnectionConfigurationException ? "HR-CONNECTION-CONFIG"
            : sqlNumber.HasValue ? $"HR-SQL-{sqlNumber.Value.ToString(CultureInfo.InvariantCulture)}"
            : exception is TimeoutException or OperationCanceledException ? "HR-IMPORT-INTERRUPTED"
            : exception is IOException or JSException ? "HR-FILE-READ" : "HR-REQUEST";
        var explanation = exception is HrConnectionConfigurationException
            ? "The HR database connection is missing or incorrectly configured."
            : sqlNumber switch
            {
                201 or 8144 or 8145 or 8146 => "The application and HR database procedure definitions do not match. Update the connected HR database schema to match the deployed application. On IIS, check the site's HrConnection target; local database setup may update a different database.",
                2812 or 208 or 207 => "The connected database is missing an HR procedure, table or column. Its schema may be out of date, or the app may be connected to the wrong database.",
                4060 or 4064 or 18456 => "The application cannot open the HR database or sign in to SQL Server. Check database availability and access permissions.",
                2 or 53 or 10060 or 11001 => "The application cannot reach the SQL Server instance. Check that the configured instance is available.",
                -2 => "The HR database request timed out. Check SQL Server availability before retrying.",
                50010 => "Select an engagement with a published employee record.",
                50011 => "The leave dates are outside the employee's recorded engagement. Check engagement and actual termination dates.",
                50012 => "These dates would exceed one day of pending or approved leave for this person. Review existing requests.",
                50013 => "The leave type uses different source units. Requests are captured in days; confirm the Sage leave code.",
                50014 => "This leave request changed. Refresh the list and review its current status before deciding.",
                50018 => "This submission was already saved with different details. Review the existing request before capturing another.",
                50015 => "This leave decision is no longer available for the current status. Refresh the request.",
                229 => "The application's database account does not have permission to complete this request.",
                _ when exception is TimeoutException or OperationCanceledException => "The import request was interrupted or timed out. Refresh the page, check recent imports, then select the file again if it was not staged.",
                _ when exception is IOException or JSException => "The selected file could not be read. Select the file again and retry validation.",
                _ => "The request could not be completed. Share the error code and reference with your administrator."
            };

        var setupHint = environment.IsDevelopment()
            && (exception is HrConnectionConfigurationException || sqlNumber is 2812 or 208 or 207 or 4060 or 4064 or 201 or 8144 or 8145 or 8146)
            ? " Development setup: keep the intended HrConnection target and follow docs/single-company-upgrade.md before restarting."
            : string.Empty;
        return $"{operation}: {explanation}{setupHint} Error code: {code}. Reference: {reference}.";
    }
}
