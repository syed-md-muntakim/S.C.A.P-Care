using SmartClinic.Web.Repositories;

namespace SmartClinic.Web.Services;

public static class ClinicalCareServiceCollectionExtensions
{
    /// <summary>
    /// Sprint 3: #7 Telemedicine, #13 Reminders (SMTP e-mail, SMS, background worker), #9 Lab tests, #12 Online payment (Stripe), #5 EMR.
    /// Secrets (SMTP password, Twilio token, Stripe keys) come from user secrets or environment variables, never from the repo.
    /// </summary>
    public static IServiceCollection AddClinicalCare(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<SmtpOptions>(config.GetSection("Smtp"));
        services.Configure<SmsOptions>(config.GetSection("Sms"));

        // E-mail: real SMTP when Smtp:Enabled = true, otherwise it is written to the console log (as in Sprint 1 and 2).
        if (config.GetValue<bool>("Smtp:Enabled")) services.AddScoped<IAppEmailSender, MailKitEmailSender>();
        else services.AddScoped<IAppEmailSender, ConsoleEmailSender>();

        // SMS: Sms:Provider = Off | Console | Twilio
        var provider = config["Sms:Provider"] ?? "Console";
        if (provider.Equals("Twilio", StringComparison.OrdinalIgnoreCase)) services.AddHttpClient<ISmsSender, TwilioSmsSender>(c => c.Timeout = TimeSpan.FromSeconds(30));
        else if (provider.Equals("Off", StringComparison.OrdinalIgnoreCase)) services.AddScoped<ISmsSender, DisabledSmsSender>();
        else services.AddScoped<ISmsSender, ConsoleSmsSender>();

        services.AddScoped<ITelemedicineService, TelemedicineService>();

        services.AddScoped<IReminderRepository, ReminderRepository>();
        services.AddScoped<IReminderService, ReminderService>();
        services.AddHostedService<ReminderWorker>();

        services.AddScoped<ILabRepository, LabRepository>();
        services.AddScoped<ILabService, LabService>();

        services.AddScoped<IVisitRepository, VisitRepository>();
        services.AddScoped<IEmrService, EmrService>();

        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddHttpClient<IStripeGateway, StripeGateway>(c => c.Timeout = TimeSpan.FromSeconds(30));
        return services;
    }
}
