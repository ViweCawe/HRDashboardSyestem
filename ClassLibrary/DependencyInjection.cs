using ClassLibrary.DataAccess;
using ClassLibrary.Reporting;
using ClassLibrary.HoursAndLeave.Data;
using ClassLibrary.ImportAndStaging.Data;
using ClassLibrary.ImportAndStaging.Services;
using ClassLibrary.PeoplAndEmployment.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ClassLibrary;

public static class DependencyInjection
{
    public static IServiceCollection AddHrData(this IServiceCollection services, string? connectionString)
    {
        services.AddSingleton<ISqlConnectionFactory>(new SqlConnectionFactory(connectionString));
        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<IDashboardRepository, DashboardRepository>();
        services.AddScoped<IVisualReportRepository, VisualReportRepository>();
        services.AddScoped<IEmployeeImportRepository, EmployeeImportRepository>();
        services.AddScoped<IHoursRepository, HoursRepository>();
        services.AddScoped<ILeaveRepository, LeaveRepository>();
        services.AddScoped<ILeaveImportRepository, LeaveImportRepository>();
        services.AddSingleton<LeaveCsvReader>();
        services.AddScoped<LeaveImportService>();
        services.AddScoped<IHoursImportRepository, HoursImportRepository>();
        services.AddSingleton<HoursCsvReader>();
        services.AddScoped<HoursImportService>();
        services.AddSingleton<EmployeeCsvReader>();
        services.AddScoped<EmployeeImportService>();
        return services;
    }
}
