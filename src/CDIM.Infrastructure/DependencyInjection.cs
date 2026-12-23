using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Data;
using CDIM.Data.Repositories;
using CDIM.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CDIM.Infrastructure;

/// <summary>
/// One-call registration for all CDIM data-access and service dependencies.
/// Usage in Program.cs:  builder.Services.AddCdimServices(connectionString);
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddCdimServices(
        this IServiceCollection services,
        string connectionString)
    {
        // DB connection factory (Scoped = one connection per HTTP request)
        services.AddScoped<IDbConnectionFactory>(
            _ => new MySqlConnectionFactory(connectionString));

        // Repositories
        services.AddScoped<IClientRepository,           ClientRepository>();
        services.AddScoped<IClientPackageRepository,    ClientPackageRepository>();
        services.AddScoped<IValidationRuleRepository,   ValidationRuleRepository>();
        services.AddScoped<IFileRunRepository,          FileRunRepository>();
        services.AddScoped<IApprovalRepository,         ApprovalRepository>();
        services.AddScoped<IUserRepository,             UserRepository>();
        services.AddScoped<IPackageConfigRepository,    PackageConfigRepository>();
        services.AddScoped<ISourceFieldRepository,      SourceFieldRepository>();
        services.AddScoped<IOutputColumnRepository,     OutputColumnRepository>();

        // Services
        services.AddScoped<IClientService,           ClientService>();
        services.AddScoped<IClientPackageService,    ClientPackageService>();
        services.AddScoped<IValidationRuleService,   ValidationRuleService>();
        services.AddScoped<IFileRunService,          FileRunService>();
        services.AddScoped<IApprovalService,         ApprovalService>();
        services.AddScoped<IUserService,             UserService>();
        services.AddScoped<IPackageConfigService,    PackageConfigService>();
        services.AddScoped<ISourceFieldService,      SourceFieldService>();
        services.AddScoped<ICensusProcessingService, CensusProcessingService>();
        services.AddScoped<IOutputColumnService,     OutputColumnService>();
        services.AddScoped<IDashboardService,        DashboardService>();
        services.AddScoped<IPackageHistoryService,   PackageHistoryService>();
        services.AddScoped<ISftpTestService,         SftpTestService>();
        services.AddScoped<INotificationService,     NotificationService>();
        services.AddScoped<IPickupService,           PickupService>();
        services.AddScoped<IOutputDeliveryService,   OutputDeliveryService>();
        services.AddScoped<IAutoApprovalService,     AutoApprovalService>();
        services.AddScoped<IEmailSender,             SmtpEmailSender>();
        services.AddScoped<IPasswordResetService,    PasswordResetService>();

        // Scheduled pickup/processing now runs in the "CDIM Pickup Service" Windows service (CDIM.Worker),
        // not inside the website. Manual "Run Pickup Now" and manual upload still work from the website.

        return services;
    }
}
