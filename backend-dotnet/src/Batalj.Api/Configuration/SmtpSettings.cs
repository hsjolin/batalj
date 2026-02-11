namespace Batalj.Api.Configuration;

public class SmtpSettings
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 25;
    public string User { get; set; } = "mail";
    public string Password { get; set; } = "";
    public string From { get; set; } = "noreply@test.com";
}
