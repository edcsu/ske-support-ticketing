using System.Net;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MimeKit;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Outbox;
using SupportDesk.Users.Contracts;

namespace SupportDesk.Notifications;

internal interface IEmailSender
{
    Task SendAsync(EmailRequested email, CancellationToken ct);
}

internal sealed class SmtpEmailSender(IConfiguration config) : IEmailSender
{
    public async Task SendAsync(EmailRequested email, CancellationToken ct)
    {
        var settings = config.GetSection("Email");
        var host = settings["Host"];
        if (string.IsNullOrEmpty(host)) throw new InvalidOperationException("The email flag is on, but Email:Host isn't set.");

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings["FromName"] ?? "Support", settings["From"] ?? throw new InvalidOperationException("Set Email:From to the address emails come from.")));
        message.To.Add(new MailboxAddress(email.ToName, email.To));
        message.Subject = email.Subject.ReplaceLineEndings(" ");
        message.Body = new BodyBuilder { TextBody = Text(email), HtmlBody = Html(email) }.ToMessageBody();

        using var client = new SmtpClient { Timeout = 5000 };
        var security = settings.GetValue("UseTls", true) ? SecureSocketOptions.StartTls : SecureSocketOptions.None;
        await client.ConnectAsync(host, settings.GetValue("Port", 587), security, ct);
        if (settings["User"] is { Length: > 0 } user) await client.AuthenticateAsync(user, settings["Password"] ?? "", ct);
        await client.SendAsync(new SendRequest(message), ct);
        await client.DisconnectAsync(true, ct);
    }

    private const string Footer = "Please don't reply to this email. We won't see it.";

    private static string Text(EmailRequested e) =>
        $"Hi {e.ToName},\n\n{e.Body}\n\n{(e.Link is null ? "" : $"{e.LinkText}: {e.Link}\n\n")}{Footer}";

    // Everything is encoded, because ticket text comes from people we don't know.
    private static string Html(EmailRequested e)
    {
        static string Safe(string text) => WebUtility.HtmlEncode(text).Replace("\n", "<br>");
        var link = e.Link is null ? "" : $"<p><a href=\"{WebUtility.HtmlEncode(e.Link)}\" style=\"background:#111;color:#fff;padding:10px 16px;border-radius:999px;text-decoration:none\">{Safe(e.LinkText!)}</a></p>";
        return $"<div style=\"font-family:sans-serif;font-size:15px;line-height:1.5;max-width:560px\"><p>Hi {Safe(e.ToName)},</p><p>{Safe(e.Body)}</p>{link}<p style=\"color:#777;font-size:13px\">{Footer}</p></div>";
    }
}

internal class SendEmail(NotificationsDbContext db, IEmailSender sender) : INotificationHandler<EmailRequested>
{
    public async Task Handle(EmailRequested e, CancellationToken ct)
    {
        if (await db.AlreadyHandledAsync(e, nameof(SendEmail), ct)) return;
        // If we crash right after sending, this email goes out again. That beats losing it.
        await sender.SendAsync(e, ct);
        db.MarkHandled(e, nameof(SendEmail));
        await db.SaveChangesAsync(ct);
    }
}

internal class WelcomeEmail(NotificationsDbContext db, IFeatureFlagProvider flags, ISender sender, IEmailSender email) : INotificationHandler<AccountCreated>
{
    public async Task Handle(AccountCreated e, CancellationToken ct)
    {
        if (!await flags.IsEnabledAsync(Feature.Email, new(e.UserId), ct) || await db.AlreadyHandledAsync(e, nameof(WelcomeEmail), ct)) return;
        // Made fresh here and sent straight away, so the link is never stored.
        var link = await sender.Send(new CreateSetupLinkCommand(e.UserId), ct);
        if (!link.IsSuccess) return;
        await email.SendAsync(new EmailRequested(e.Email, e.Name, "Your support account is ready", "Choose a password to get started. The link works for 3 days.", "Set my password", link.Value.Url), ct);
        db.MarkHandled(e, nameof(WelcomeEmail));
        await db.SaveChangesAsync(ct);
    }
}
