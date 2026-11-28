using LedgerMatch.Api.Common;
using LedgerMatch.Api.Features.Customers;
using LedgerMatch.Api.Features.Invoices;
using LedgerMatch.Api.Features.Matches;
using LedgerMatch.Api.Features.Reconciliation;
using LedgerMatch.Api.Features.Reports;
using LedgerMatch.Api.Features.Statements;
using LedgerMatch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace LedgerMatch.Api;

internal static class WebApplicationExtensions
{
    public static WebApplication UseLedgerMatchApi(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseSerilogRequestLogging();

        if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
        {
            app.UseSwagger();
            app.UseSwaggerUI(o => o.DocumentTitle = "LedgerMatch API");
        }

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthResponseWriter.WriteAsync })
            .AllowAnonymous();

        app.MapCustomerEndpoints()
            .MapInvoiceEndpoints()
            .MapStatementEndpoints()
            .MapReconciliationEndpoints()
            .MapMatchEndpoints()
            .MapReportEndpoints();

        return app;
    }

    /// <summary>Applies pending EF Core migrations when <c>Database:MigrateOnStartup</c> is true (containers, tests).</summary>
    public static async Task MigrateDatabaseIfConfiguredAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LedgerMatchDbContext>();
        await db.Database.MigrateAsync();
    }
}
