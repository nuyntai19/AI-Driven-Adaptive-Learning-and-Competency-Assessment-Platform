using Microsoft.Extensions.Configuration;

namespace EduTwin.API.Security;

public sealed class SmtpEmailOptions
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;
    public string Encryption { get; set; } = "tls";
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromName { get; set; } = "EduTwin";
    public string PublicWebBaseUrl { get; set; } = "http://localhost:3000";

    public static SmtpEmailOptions FromConfiguration(IConfiguration configuration)
    {
        var options = new SmtpEmailOptions();
        configuration.GetSection("Smtp").Bind(options);

        if (bool.TryParse(configuration["SMTP_ENABLED"], out var enabled))
            options.Enabled = enabled;
        if (!string.IsNullOrWhiteSpace(configuration["SMTP_HOST"]))
            options.Host = configuration["SMTP_HOST"]!.Trim();
        if (int.TryParse(configuration["SMTP_PORT"], out var port) && port is >= 1 and <= 65535)
            options.Port = port;
        if (!string.IsNullOrWhiteSpace(configuration["SMTP_ENCRYPTION"]))
            options.Encryption = configuration["SMTP_ENCRYPTION"]!.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(configuration["SMTP_USERNAME"]))
            options.Username = configuration["SMTP_USERNAME"]!.Trim();
        if (!string.IsNullOrWhiteSpace(configuration["SMTP_PASSWORD"]))
            options.Password = configuration["SMTP_PASSWORD"]!.Trim();
        if (!string.IsNullOrWhiteSpace(configuration["APP_PUBLIC_URL"]))
            options.PublicWebBaseUrl = configuration["APP_PUBLIC_URL"]!.Trim().TrimEnd('/');

        return options;
    }
}
