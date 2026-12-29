using SmartClinic.Web.Repositories;

namespace SmartClinic.Web.Services;

public static class InsightsServiceCollectionExtensions
{
    /// <summary>Sprint 4: feedback, e-prescription, lab results, cancel/reschedule policy, analytics.</summary>
    public static IServiceCollection AddInsights(this IServiceCollection services, IConfiguration config)
    {
        // the cancel/reschedule rules come from the "Policy" section of appsettings.json
        services.Configure<AppointmentPolicy>(config.GetSection("Policy"));

        services.AddScoped<INotificationMailer, NotificationMailer>();

        services.AddScoped<IFeedbackRepository, FeedbackRepository>();
        services.AddScoped<IFeedbackService, FeedbackService>();

        services.AddScoped<IPrescriptionRepository, PrescriptionRepository>();
        services.AddScoped<IDrugInteractionChecker, DrugInteractionChecker>();
        services.AddScoped<IPrescriptionService, PrescriptionService>();
        services.AddScoped<IDrugRuleService, DrugRuleService>();

        services.AddScoped<ILabResultRepository, LabResultRepository>();
        services.AddScoped<ILabResultService, LabResultService>();

        services.AddScoped<IAppointmentChangeRepository, AppointmentChangeRepository>();
        services.AddScoped<IAppointmentChangeService, AppointmentChangeService>();

        services.AddScoped<IAnalyticsRepository, AnalyticsRepository>();
        services.AddScoped<IAnalyticsService, AnalyticsService>();
        return services;
    }
}
