using System.Net;
using System.Net.Mail;
using Core.Entities.EmailModels;
using Core.Interfaces;
using Microsoft.Extensions.Options;

namespace Infrastructure.Services
{
    public class EmailService : IEmailService
    {
        private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(20);
        private readonly EmailSettings _emailSettings;

        public EmailService(IOptions<EmailSettings> emailSettings)
        {
            _emailSettings = emailSettings.Value;
        }

        public async Task SendEmailAsync(string subject, string body)
        {
            // Second line of defence: the controller already validated, but the
            // service must never send oversized or multi-line header input.
            if (string.IsNullOrWhiteSpace(subject) || subject.Length > MailInput.MaxSubjectLength)
                throw new ArgumentException("Invalid subject.", nameof(subject));
            if (string.IsNullOrWhiteSpace(body) || body.Length > MailInput.MaxBodyLength)
                throw new ArgumentException("Invalid body.", nameof(body));

            // Sender and recipient always come from configuration, never from the request,
            // and must each be exactly one address.
            if (!MailInput.TryParseSingleAddress(_emailSettings.FromEmail, out var from) ||
                !MailInput.TryParseSingleAddress(_emailSettings.ToEmail, out var to))
                throw new InvalidOperationException("EmailSettings FromEmail/ToEmail must each be a single valid address.");

            using var message = new MailMessage
            {
                From = from!,
                Subject = MailInput.CleanSubject(subject),
                Body = MailInput.CleanBody(body),
                IsBodyHtml = false,
            };
            message.To.Add(to!);

            using var client = new SmtpClient(_emailSettings.SmtpServer, _emailSettings.SmtpPort)
            {
                Credentials = new NetworkCredential(_emailSettings.FromEmail, _emailSettings.Password),
                EnableSsl = true,
            };

            using var timeout = new CancellationTokenSource(SendTimeout);
            await client.SendMailAsync(message, timeout.Token);
        }
    }
}
