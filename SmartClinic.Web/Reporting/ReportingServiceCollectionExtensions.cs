using SmartClinic.Web.Reporting.Providers;

namespace SmartClinic.Web.Reporting;

public static class ReportingServiceCollectionExtensions
{
    /// <summary>Sprint 2 #6 Report Export. To make another report exportable, add a class implementing IReportProvider and register it here.</summary>
    public static IServiceCollection AddReporting(this IServiceCollection services)
    {
        services.AddSingleton<IReportRenderer, PdfReportRenderer>();
        services.AddSingleton<IReportRenderer, ExcelReportRenderer>();

        services.AddScoped<IReportProvider, InvoiceReportProvider>();
        services.AddScoped<IReportProvider, InvoiceRegisterReportProvider>();
        services.AddScoped<IReportProvider, AppointmentsReportProvider>();
        services.AddScoped<IReportProvider, QueueReportProvider>();
        services.AddScoped<IReportProvider, MedicinesReportProvider>();
        services.AddScoped<IReportProvider, BedsReportProvider>();

        services.AddScoped<IReportExportService, ReportExportService>();
        return services;
    }
}
