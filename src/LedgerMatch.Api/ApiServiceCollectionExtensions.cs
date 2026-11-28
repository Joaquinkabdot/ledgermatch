using System.Text.Json.Serialization;
using FluentValidation;
using LedgerMatch.Api.Auth;
using LedgerMatch.Api.Common;
using LedgerMatch.Api.Features.Matches;
using LedgerMatch.Api.Features.Reconciliation;
using LedgerMatch.Api.Features.Statements;
using LedgerMatch.Domain.Reconciliation;
using LedgerMatch.Infrastructure;
using LedgerMatch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;

namespace LedgerMatch.Api;

internal static class ApiServiceCollectionExtensions
{
    public static IServiceCollection AddLedgerMatchApi(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddInfrastructure();

        services.AddOptions<ReconciliationOptions>()
            .BindConfiguration(ReconciliationOptions.SectionName)
            .Validate(o => o.AutoAcceptThreshold is > 0m and <= 1m, "AutoAcceptThreshold must be in (0, 1].")
            .Validate(o => o.MinNameSimilarity is > 0m and <= 1m, "MinNameSimilarity must be in (0, 1].")
            .Validate(o => o.PaymentWindowDaysAfterDue >= 0, "PaymentWindowDaysAfterDue cannot be negative.")
            .Validate(o => o.MaxInvoicesPerPayment is >= 2 and <= 8, "MaxInvoicesPerPayment must be between 2 and 8.")
            .Validate(o => o.MaxSubsetCandidates is >= 2 and <= 20, "MaxSubsetCandidates must be between 2 and 20.")
            .ValidateOnStart();
        services.AddSingleton(sp => new ReconciliationEngine(sp.GetRequiredService<IOptions<ReconciliationOptions>>().Value));

        services.AddScoped<StatementImportService>();
        services.AddScoped<ReconciliationService>();
        services.AddScoped<MatchDecisionService>();
        services.AddValidatorsFromAssemblyContaining<Program>(includeInternalTypes: true);

        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        services.AddProblemDetails();
        services.AddExceptionHandler<ProblemDetailsExceptionHandler>();

        services.AddHealthChecks().AddDbContextCheck<LedgerMatchDbContext>("database");

        services.AddApiKeyAuthentication();
        services.AddOpenApiDocumentation();
        return services;
    }

    private static void AddApiKeyAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
            .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, configureOptions: null);

        // Fail at startup rather than on the first request when no key is configured.
        services.AddOptions<ApiKeyAuthenticationOptions>(ApiKeyAuthenticationHandler.SchemeName)
            .BindConfiguration(ApiKeyAuthenticationOptions.SectionName)
            .Validate(o => o.ApiKey.Length >= 16, "Authentication:ApiKey must be configured (at least 16 characters).")
            .ValidateOnStart();

        // Every endpoint requires an authenticated caller unless it explicitly opts out (health checks).
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
    }

    private static void AddOpenApiDocumentation(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "LedgerMatch API",
                Version = "v1",
                Description = "Imports bank statements and reconciles incoming payments against open invoices.",
            });

            var scheme = new OpenApiSecurityScheme
            {
                Name = ApiKeyAuthenticationHandler.HeaderName,
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Header,
                Description = "API key sent in the X-Api-Key header.",
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = ApiKeyAuthenticationHandler.SchemeName },
            };
            options.AddSecurityDefinition(ApiKeyAuthenticationHandler.SchemeName, scheme);
            options.AddSecurityRequirement(new OpenApiSecurityRequirement { [scheme] = [] });

            var xmlDocs = Path.Combine(AppContext.BaseDirectory, $"{typeof(Program).Assembly.GetName().Name}.xml");
            if (File.Exists(xmlDocs))
            {
                options.IncludeXmlComments(xmlDocs);
            }
        });
    }
}
