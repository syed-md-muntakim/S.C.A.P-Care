using System.Net;
using SmartClinic.Web.Common;
using SmartClinic.Web.Models;

namespace SmartClinic.Web.Services;

public sealed record ReminderMessage(string Subject, string Html, string Sms);

/// <summary>Builds the e-mail and SMS text for an appointment. Pure functions: easy to read and change in one place.</summary>
public static class ReminderMessages
{
    public static ReminderMessage Build(NotificationKind kind, Appointment a)
    {
        var patient = a.Patient?.FullName ?? "Patient";
        var doctor = NameFormat.Doctor(a.Doctor?.FullName ?? "your doctor");
        var when = $"{a.AppointmentDate.Pretty()} at {a.StartTime.Hm()}";
        var video = a.Mode == ConsultationMode.Video && !string.IsNullOrEmpty(a.MeetingUrl);

        var (subject, headline, sms) = kind switch
        {
            NotificationKind.Confirmation => ($"Appointment confirmed: {when}", "Your appointment is confirmed", "Confirmed"),
            NotificationKind.Reminder => ($"Reminder: appointment on {when}", "Appointment reminder", "Reminder"),
            _ => ($"Starting soon: appointment at {a.StartTime.Hm()}", "Your appointment starts soon", "Starting soon")
        };

        var html = new System.Text.StringBuilder();
        html.Append($"<p>Hello {WebUtility.HtmlEncode(patient)},</p>");
        html.Append($"<p><strong>{headline}.</strong></p>");
        html.Append("<table cellpadding=\"6\" style=\"border-collapse:collapse\">");
        html.Append($"<tr><td><strong>Doctor</strong></td><td>{WebUtility.HtmlEncode(doctor)}{(string.IsNullOrEmpty(a.Doctor?.Specialty) ? "" : " (" + WebUtility.HtmlEncode(a.Doctor!.Specialty!) + ")")}</td></tr>");
        html.Append($"<tr><td><strong>Date</strong></td><td>{a.AppointmentDate.Pretty()}</td></tr>");
        html.Append($"<tr><td><strong>Time</strong></td><td>{a.StartTime.Hm()} - {a.EndTime.Hm()}</td></tr>");
        html.Append($"<tr><td><strong>Type</strong></td><td>{(video ? "Video consultation" : "In person")}</td></tr>");
        html.Append("</table>");
        if (video)
        {
            var url = WebUtility.HtmlEncode(a.MeetingUrl!);
            html.Append($"<p><a href=\"{url}\" style=\"background:#3b0764;color:#fff;padding:10px 18px;text-decoration:none;border-radius:6px\">Join video call</a></p>");
            html.Append($"<p style=\"color:#6b7280\">Or open this link at the appointment time: {url}</p>");
        }
        else html.Append("<p style=\"color:#6b7280\">Please arrive 10 minutes early and check in to get your queue token.</p>");
        html.Append("<p>Smart Clinic</p>");

        var text = $"Smart Clinic - {sms}: {doctor}, {when}.{(video ? " Video: " + a.MeetingUrl : "")}";
        return new ReminderMessage(subject, html.ToString(), text);
    }
}
