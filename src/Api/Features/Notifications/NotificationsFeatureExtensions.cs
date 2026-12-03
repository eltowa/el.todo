using System.Net;
using System.Net.Mail;

using Api.Infrastructure.Notifications;
using Api.Services.Notifications;

using FluentEmail.Core.Interfaces;

namespace Api.Features.Notifications;

/// <summary>
/// Registers the notification store, email providers and the email-queue workers
/// next to their implementations. Aspire injects a Papercut connection string in
/// local runs (for example "endpoint=smtp://host:port"); it is folded into the
/// SMTP options when present.
/// </summary>
public static class NotificationsFeatureExtensions
{
    public static IHostApplicationBuilder AddNotificationsFeature(this IHostApplicationBuilder builder)
    {
        builder.Services.AddScoped<IEmailQueue, EmailQueue>();

        EmailOptions emailOptions = builder.Configuration.GetSection("Email").Get<EmailOptions>() ?? new();
        string? smtpConnectionString = builder.Configuration.GetConnectionString("papercut");
        if (!string.IsNullOrWhiteSpace(smtpConnectionString))
        {
            var smtpConnection = new System.Data.Common.DbConnectionStringBuilder
            {
                ConnectionString = smtpConnectionString
            };
            if (smtpConnection.TryGetValue("endpoint", out object? smtpEndpointValue)
                && Uri.TryCreate(smtpEndpointValue?.ToString(), UriKind.Absolute, out Uri? smtpEndpoint))
            {
                emailOptions.Smtp.Host = smtpEndpoint.Host;
                emailOptions.Smtp.Port = smtpEndpoint.Port;
            }
        }

        builder.Services.AddSingleton(emailOptions);
        builder.Services.AddSingleton<EmailTemplateRenderer>();
        if (!string.IsNullOrWhiteSpace(emailOptions.Smtp.Host) && !builder.Environment.IsEnvironment("Testing"))
        {
            builder.Services.AddSingleton<ISender>(_ =>
                new FluentEmail.Smtp.SmtpSender(() => new SmtpClient(emailOptions.Smtp.Host, emailOptions.Smtp.Port)
                {
                    EnableSsl = emailOptions.Smtp.UseSsl,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    Credentials = string.IsNullOrWhiteSpace(emailOptions.Smtp.UserName)
                        ? null
                        : new NetworkCredential(emailOptions.Smtp.UserName, emailOptions.Smtp.Password)
                }));
        }
        else
        {
            builder.Services.AddSingleton<ISender, LoggingSender>();
        }

        builder.Services.AddScoped<IEmailProvider, FluentEmailProvider>();
        builder.Services.AddScoped<INotificationStore, EfNotificationStore>();
        builder.Services.AddScoped<INotificationWriter, NotificationWriter>();
        builder.Services.AddScoped<Workers.ProcessEmailQueueService>();
        builder.Services.AddScoped<Workers.ExpireInvitationsService>();
        if (!builder.Environment.IsEnvironment("Testing"))
        {
            builder.Services.AddHostedService<Workers.EmailQueueWorker>();
            builder.Services.AddHostedService<Workers.InvitationExpiryWorker>();
        }

        return builder;
    }
}
