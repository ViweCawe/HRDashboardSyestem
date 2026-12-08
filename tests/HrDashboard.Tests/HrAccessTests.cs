using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using ClassLibrary.ImportAndStaging.Data;
using ClassLibrary.HoursAndLeave.Data;
using ClassLibrary.Reporting;
using ClassLibrary.ImportAndStaging.Models;
using ClassLibrary.PeoplAndEmployment.Data;
using ClassLibrary.PeoplAndEmployment.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace HrDashboard.Tests;

public sealed class HrAccessTests
{
    [Theory]
    [InlineData("/reports", null, HttpStatusCode.Unauthorized)]
    [InlineData("/reports", "OrdinaryUser", HttpStatusCode.Forbidden)]
    [InlineData("/reports", "HRReader", HttpStatusCode.OK)]
    [InlineData("/reports", "HRAdmin", HttpStatusCode.OK)]
    [InlineData("/hours", null, HttpStatusCode.Unauthorized)]
    [InlineData("/hours", "OrdinaryUser", HttpStatusCode.Forbidden)]
    [InlineData("/hours", "HRReader", HttpStatusCode.OK)]
    [InlineData("/hours", "HRAdmin", HttpStatusCode.OK)]
    [InlineData("/leave", null, HttpStatusCode.Unauthorized)]
    [InlineData("/leave", "OrdinaryUser", HttpStatusCode.Forbidden)]
    [InlineData("/leave", "HRReader", HttpStatusCode.OK)]
    [InlineData("/leave", "HRAdmin", HttpStatusCode.OK)]
    [InlineData("/leave/new", "HRReader", HttpStatusCode.NotFound)]
    [InlineData("/leave/new", "HRAdmin", HttpStatusCode.NotFound)]
    [InlineData("/imports/leave", "HRReader", HttpStatusCode.Forbidden)]
    [InlineData("/imports/leave", "HRAdmin", HttpStatusCode.OK)]
    [InlineData("/imports/leave/81", "HRReader", HttpStatusCode.Forbidden)]
    [InlineData("/imports/leave/81", "HRAdmin", HttpStatusCode.OK)]
    [InlineData("/imports/hours", null, HttpStatusCode.Unauthorized)]
    [InlineData("/imports/hours", "HRReader", HttpStatusCode.Forbidden)]
    [InlineData("/imports/hours", "OrdinaryUser", HttpStatusCode.Forbidden)]
    [InlineData("/imports/hours", "HRAdmin", HttpStatusCode.OK)]
    [InlineData("/imports/hours/71", null, HttpStatusCode.Unauthorized)]
    [InlineData("/imports/hours/71", "HRReader", HttpStatusCode.Forbidden)]
    [InlineData("/imports/hours/71", "HRAdmin", HttpStatusCode.OK)]
    [InlineData("/employees", null, HttpStatusCode.Unauthorized)]
    [InlineData("/employees/1", null, HttpStatusCode.Unauthorized)]
    [InlineData("/imports", null, HttpStatusCode.Unauthorized)]
    [InlineData("/imports", "OrdinaryUser", HttpStatusCode.Forbidden)]
    [InlineData("/imports", "HRAdmin", HttpStatusCode.OK)]
    [InlineData("/imports/employees", null, HttpStatusCode.Unauthorized)]
    [InlineData("/employees", "OrdinaryUser", HttpStatusCode.Forbidden)]
    [InlineData("/imports/employees", "HRReader", HttpStatusCode.Forbidden)]
    [InlineData("/employees", "HRReader", HttpStatusCode.OK)]
    [InlineData("/employees", "HRAdmin", HttpStatusCode.OK)]
    [InlineData("/employees/1", "OrdinaryUser", HttpStatusCode.Forbidden)]
    [InlineData("/imports/employees", "OrdinaryUser", HttpStatusCode.Forbidden)]
    [InlineData("/employees/1", "HRReader", HttpStatusCode.OK)]
    [InlineData("/imports/employees", "HRAdmin", HttpStatusCode.OK)]
    [InlineData("/imports/employees/41", null, HttpStatusCode.Unauthorized)]
    [InlineData("/imports/employees/41", "HRReader", HttpStatusCode.Forbidden)]
    [InlineData("/imports/employees/41", "OrdinaryUser", HttpStatusCode.Forbidden)]
    public async Task HrPagesEnforceTheirPolicies(string path, string? role, HttpStatusCode expected)
    {
        await using var factory = new HrTestApplication();
        using var client = factory.CreateClient(new()
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
        if (role is not null)
            client.DefaultRequestHeaders.Add("X-Test-Role", role);
        var response = await client.GetAsync(path);
        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            var expectedContent = path switch
            {
                "/imports/employees" or "/imports" => "Import centre",
                "/employees/1" => "Employee engagement not found.",
                "/reports" => "Visual Reporting",
                "/hours" => "All employee hours",
                "/leave" => "Leave Management",
                "/imports/leave" => "Import leave",
                "/imports/leave/81" => "Employee links and quantities",
                "/imports/hours" => "Import hours",
                "/imports/hours/71" => "Employee links and quantities",
                _ => "Employee list"
            };
            Assert.Contains(expectedContent, await response.Content.ReadAsStringAsync());
        }
    }

    internal sealed class HrTestApplication : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureTestServices(services =>
            {
                services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestAuthentication>("Test", _ =>
                {
                });
                services.PostConfigure<AuthenticationOptions>(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme = "Test";
                    options.DefaultForbidScheme = "Test";
                });
                services.AddScoped<IEmployeeRepository, FixtureEmployeeRepository>();
                services.AddSingleton<IEmployeeImportRepository, FixtureImportRepository>();
                services.AddSingleton<IHoursImportRepository, HoursTestRepository>();
                services.AddSingleton<IHoursRepository, HoursTestRepository>();
                services.AddSingleton<ILeaveRepository, LeaveTestRepository>();
                services.AddSingleton<ILeaveImportRepository, LeaveTestRepository>();
                services.AddSingleton<IDashboardRepository, LeaveTestRepository>();
                services.AddSingleton<IVisualReportRepository, VisualTestRepository>();
            });
        }
    }

    private sealed class TestAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var role = Request.Headers["X-Test-Role"].ToString();
            if (string.IsNullOrEmpty(role))
                return Task.FromResult(AuthenticateResult.NoResult());
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "test-user"), new Claim(ClaimTypes.Name, "Test User"), new Claim(ClaimTypes.Role, role)], "Test");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "Test")));
        }
    }

    internal sealed class FixtureImportRepository : IEmployeeImportRepository
    {
        private readonly HashSet<long> published = [];
        private readonly HashSet<long> deleted = [];
        public Exception? RecentFailure { get; set; }
        public int StageCalls { get; private set; }
        public int PublishCalls { get; private set; }
        public int DeletionCalls { get; private set; }
        public string? DeletionActor { get; private set; }
        public Task<IReadOnlyList<ImportBatch>> GetRecentAsync(CancellationToken cancellationToken = default, bool includeDeleted = false) => RecentFailure is not null ? Task.FromException<IReadOnlyList<ImportBatch>>(RecentFailure) : Task.FromResult<IReadOnlyList<ImportBatch>>([
            new() { ImportBatchId = 41, FileName = "employee-export.csv", SourceAsOfDate = new(2026, 7, 31), RowCount = 1, Status = Status(41) },
            new() { ImportBatchId = 42, FileName = "employees-to-review.csv", SourceAsOfDate = new(2026, 7, 31), RowCount = 1, Status = "Review" },
            new() { ImportBatchId = 43, FileName = "employees-previous.csv", SourceAsOfDate = new(2026, 6, 30), RowCount = 1, Status = "Published" }
        ]);
        public Task<IReadOnlyList<ImportIssue>> GetIssuesAsync(long batchId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ImportIssue>>(batchId == 42 ? [new() { SourceRowNumber = 2, SourceField = "ID Number", RuleCode = "MissingIdentity", Message = "Supply a reliable person identifier.", Severity = "Error" }] : []);
        public Task<ImportBatch> StageAsync(string fileName, string fileHash, DateTime asOfDate, string importedBy, EmployeeImportPreview preview, CancellationToken cancellationToken = default, bool isHistorical = false)
        {
            StageCalls++;
            return Task.FromResult(new ImportBatch { ImportBatchId = preview.Issues.Count > 0 ? 42 : 41, Status = preview.Issues.Count > 0 ? "Review" : "Staged" });
        }
        public Task<EmployeeImportBatchSummary?> GetBatchAsync(long batchId, CancellationToken cancellationToken = default) => Task.FromResult(batchId is 41 or 42 or 43 or 44 ? new EmployeeImportBatchSummary
        {
            ImportBatchId = batchId,
            FileName = "employee-export.csv",
            SourceAsOfDate = new DateTime(2026, 7, 31),
            Status = Status(batchId),
            RowCount = 1,
            ValidRowCount = batchId == 42 ? 0 : 1,
            InvalidRowCount = batchId == 42 ? 1 : 0,
            IssueCount = batchId == 42 ? 1 : 0,
            PublishedRowCount = Status(batchId) == "Published" ? 1 : 0
        } : null);
        public Task<IReadOnlyList<EmployeeImportPreviewRow>> GetRowsAsync(long batchId, int offset = 0, int pageSize = 50, string? status = null, CancellationToken cancellationToken = default)
        {
            var rowStatus = batchId == 42 ? "Invalid" : Status(batchId) == "Published" ? "Published" : "Valid";
            if (offset > 0 || status is not null && status != rowStatus)
                return Task.FromResult<IReadOnlyList<EmployeeImportPreviewRow>>([]);
            return Task.FromResult<IReadOnlyList<EmployeeImportPreviewRow>>([new() { SourceRowNumber = 2, EmployeeCode = "EX002", DisplayName = batchId == 44 ? "<img src=x onerror=alert(1)>" : "Alex Example", DateEngagedText = "01/02/2026", DepartmentName = "Operations", JobTitleName = "Supervisor", ValidationStatus = rowStatus }]);
        }
        public Task<ImportDashboardSummary> GetDashboardAsync(CancellationToken cancellationToken = default) => Task.FromResult(new ImportDashboardSummary { EmployeeRecords = 2, PublishedImports = 1, NeedsReview = 1, ReadyToPublish = 1, LatestSnapshotDate = new(2026, 7, 31) });
        public Task PublishAsync(long batchId, CancellationToken cancellationToken = default)
        {
            PublishCalls++;
            published.Add(batchId);
            return Task.CompletedTask;
        }
        public Task SetDeletedAsync(long batchId, bool isDeleted, string actor, CancellationToken cancellationToken = default)
        {
            DeletionCalls++;
            DeletionActor = actor;
            if (isDeleted)
                deleted.Add(batchId);
            else
                deleted.Remove(batchId);
            return Task.CompletedTask;
        }
        private string Status(long id) => deleted.Contains(id) ? "Deleted" : id == 42 ? "Review" : id == 43 || published.Contains(id) ? "Published" : "Staged";
    }

    internal sealed class FixtureEmployeeRepository : IEmployeeRepository
    {
        public bool HasMonthlySnapshots { get; set; } = true;
        public DateTime? LastHistoryFromDate { get; private set; }
        public EmployeeWorkforceQuery? LastWorkforceQuery { get; private set; }
        public Task<EmployeeWorkforceReport> GetWorkforceAsync(EmployeeWorkforceQuery query, CancellationToken cancellationToken = default)
        {
            LastWorkforceQuery = query;
            var options = new EmployeeFilterOption[]
            {
        new()
        {
            Dimension = "Status",
            Id = 2,
            Name = "Active"
        },
        new()
        {
            Dimension = "CompanyRule",
            Id = 3,
            Name = "MP - Monthly Permanent"
        },
        new()
        {
            Dimension = "CostCentre",
            Id = 4,
            Name = "Operations"
        },
        new()
        {
            Dimension = "Department",
            Id = 5,
            Name = "Operations"
        },
        new()
        {
            Dimension = "WorkPattern",
            Id = 1,
            Name = "Office workers (Monday–Friday)"
        },
        new()
        {
            Dimension = "Remuneration",
            Id = 6,
            Name = "SAL - Salaried"
        }
            };
            var breakdowns = new List<EmployeeWorkforceBreakdown>();
            if (HasMonthlySnapshots)
            {
                foreach (var option in options.Where(option => option.Dimension != "Status"))
                {
                    breakdowns.Add(new() { Dimension = option.Dimension, ValueId = option.Id, Name = option.Name, People = 87, Engagements = 90 });
                    breakdowns.Add(new() { Dimension = option.Dimension, ValueId = option.Id, Name = option.Name, People = 77, Engagements = 79, IsComparison = true });
                }
            }

            return Task.FromResult(new EmployeeWorkforceReport(HasMonthlySnapshots ? [Employee] : [],
            [
                new() { RequestedDate = query.AsOfDate, LastSnapshotDate = HasMonthlySnapshots ? query.AsOfDate : null, FirstSnapshotDate = HasMonthlySnapshots ? query.AsOfDate : null, People = HasMonthlySnapshots ? 87 : null, ActivePeople = HasMonthlySnapshots ? 80 : null, Engagements = HasMonthlySnapshots ? 90 : null },
                new() { IsComparison = true, RequestedDate = query.CompareDate, LastSnapshotDate = HasMonthlySnapshots ? query.CompareDate : null, People = HasMonthlySnapshots ? 77 : null, ActivePeople = HasMonthlySnapshots ? 70 : null, Engagements = HasMonthlySnapshots ? 79 : null }
            ], breakdowns, options));
        }
        public EmployeeWorkforceQuery? LastTrendQuery { get; private set; }
        public DateTime? LastTrendFrom { get; private set; }
        public Task<IReadOnlyList<EmployeeWorkforceTrendPoint>> GetWorkforceTrendAsync(EmployeeWorkforceQuery query, DateTime fromDate, CancellationToken cancellationToken = default)
        {
            LastTrendQuery = query;
            LastTrendFrom = fromDate;
            var months = new List<EmployeeWorkforceTrendPoint>();
            for (var month = new DateTime(fromDate.Year, fromDate.Month, 1); month <= query.AsOfDate; month = month.AddMonths(1))
            {
                months.Add(new() { Month = month, People = HasMonthlySnapshots ? 87 : null, ActivePeople = HasMonthlySnapshots ? 80 : null });
            }
            return Task.FromResult<IReadOnlyList<EmployeeWorkforceTrendPoint>>(months);
        }
        public Task<IReadOnlyList<EmployeeMonthlyCount>> GetMonthlyCountsAsync(DateTime month, DateTime? historyFromDate = null, CancellationToken cancellationToken = default)
        {
            var first = new DateTime(month.Year, month.Month, 1);
            return Task.FromResult<IReadOnlyList<EmployeeMonthlyCount>>([new() { MonthStart = first.AddMonths(-1), SnapshotDate = HasMonthlySnapshots ? first.AddDays(-1) : null, ActivePeople = HasMonthlySnapshots ? 2 : null, SnapshotRecords = HasMonthlySnapshots ? 3 : null }, new() { MonthStart = first, SnapshotDate = HasMonthlySnapshots ? first.AddMonths(1).AddDays(-1) : null, ActivePeople = HasMonthlySnapshots ? 3 : null, SnapshotRecords = HasMonthlySnapshots ? 4 : null }]);
        }
        private static EmployeeListItem Employee => new() { PersonId = 1, EmploymentId = 101, EmployeeCode = "EX002", DisplayName = "Alex Example", DateEngaged = new(2026, 2, 1), PlannedEndDate = new(2026, 12, 31), SnapshotDate = new(2026, 7, 31), StatusName = "Active", DepartmentName = "Operations", JobTitleName = "Supervisor", CompanyRuleName = "MP - Monthly Permanent", CostCentreName = "Operations", RemunerationDefinitionName = "SAL - Salaried" };
        public Task<IReadOnlyList<EmployeeListItem>> GetAsync(DateTime asOfDate, string? search = null, int offset = 0, int pageSize = 50, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<EmployeeListItem>>([Employee, new() { PersonId = 2, EmploymentId = 102, EmployeeCode = "EX001", DisplayName = "Jordan Sample", DateEngaged = new(2026, 3, 1), SnapshotDate = new(2026, 7, 31), StatusName = "Active", DepartmentName = "Retail", JobTitleName = "Administrator", CompanyRuleName = "Contract" }]);
        public Task<EmployeeOverview?> GetOverviewAsync(long employmentId, DateTime? historyFromDate = null, CancellationToken cancellationToken = default)
        {
            LastHistoryFromDate = historyFromDate;
            return Task.FromResult<EmployeeOverview?>(employmentId != 101 ? null : new(Employee, [Employee, new() { EmploymentId = 100, EmployeeCode = "EX001", DateEngaged = new(2020, 2, 1), StatusName = "Terminated" }], [new() { SnapshotDate = new(2026, 7, 31), PlannedEndDate = new(2026, 12, 31), StatusName = "Active", DepartmentName = "Operations", CostCentreName = "Operations", JobTitleName = "Supervisor", CompanyRuleName = "Permanent" }, new() { SnapshotDate = new(2026, 6, 30), StatusName = "Active", DepartmentName = "Operations", CostCentreName = "Operations", JobTitleName = "Administrator", CompanyRuleName = "Permanent" }], [new() { FieldName = "Job title", OldValue = "Administrator", NewValue = "Supervisor", ChangeType = "DetectedChange", IsConfirmed = false }]));
        }
    }
}
