using Batalj.Api.Configuration;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Batalj.Api.Services;

public class EmailService
{
    private readonly SmtpSettings _settings;
    private readonly string _baseUrl;
    private readonly ILogger<EmailService> _logger;

    public EmailService(IOptions<SmtpSettings> settings, IConfiguration configuration, ILogger<EmailService> logger)
    {
        _settings = settings.Value;
        _baseUrl = configuration["BaseUrl"] ?? "http://localhost:5173";
        _logger = logger;
    }

    public async Task SendInviteEmailAsync(string email, string groupName, string token)
    {
        var inviteUrl = $"{_baseUrl}/?token={token}";

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress("Batalj", _settings.From));
        message.To.Add(new MailboxAddress("", email));
        message.Subject = $"Du är inbjuden till {groupName} på Batalj";

        var bodyBuilder = new BodyBuilder
        {
            HtmlBody = $@"
            <h1>Du har blivit inbjuden!</h1>
            <p>Du har blivit inbjuden att gå med i gruppen <strong>{groupName}</strong> på Batalj.</p>
            <p>Klicka på länken nedan för att gå med:</p>
            <p><a href=""{inviteUrl}"">{inviteUrl}</a></p>
            <br>
            <p>Hälsningar,<br>Batalj-teamet</p>
            "
        };

        message.Body = bodyBuilder.ToMessageBody();

        await SendEmailAsync(message);
    }

    public async Task SendNewGroupEmailAsync(string email, string groupName, string token, string groupPassword, string groupSlug)
    {
        var inviteUrl = $"{_baseUrl}/?token={token}";

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress("Batalj", _settings.From));
        message.To.Add(new MailboxAddress("", email));
        message.Subject = "Låt bataljen börja!";

        var bodyBuilder = new BodyBuilder
        {
            HtmlBody = $@"
            <h1>Du har skapat en grupp på Batalj.app!</h1>
            <h2>Gruppens namn: {groupName}</h2>
            <h2>Gruppens id: {groupSlug}</h2>
            <h2>Gruppens lösenord: {groupPassword}</h2>
            <p>Om det inte stämmer kan du ignorera detta mailet<strong>{groupName}</strong> på Batalj.</p>
            <p>Annars, klicka på länken nedan för att aktivera gruppen:</p>
            <p><a href=""{inviteUrl}"">{inviteUrl}</a></p>
            <p>När du är inloggad i gruppen så kan du skicka ut inbjudningar till dina gruppmedlemmar!</p>
            <br>
            <p>Hälsningar,<br>Batalj-teamet</p>
            "
        };

        message.Body = bodyBuilder.ToMessageBody();

        await SendEmailAsync(message);
    }

    private async Task SendEmailAsync(MimeMessage message)
    {
        try
        {
            using var client = new SmtpClient();
            await client.ConnectAsync(_settings.Host, _settings.Port, false);

            if (!string.IsNullOrEmpty(_settings.User) && !string.IsNullOrEmpty(_settings.Password))
            {
                await client.AuthenticateAsync(_settings.User, _settings.Password);
            }

            await client.SendAsync(message);
            await client.DisconnectAsync(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send email to {Email}", message.To.FirstOrDefault());
            throw;
        }
    }
}
