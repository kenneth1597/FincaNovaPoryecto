using System.Net;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace FincaNovaGestionLotes.Web.Services;

public interface IEmailService
{
    Task SendPasswordResetEmailAsync(string toEmail, string resetLink);

    /// <summary>Avisa al correo anterior que la cuenta ahora usa otro.</summary>
    Task SendEmailChangedNoticeAsync(string previousEmail);
}

public class SmtpEmailService : IEmailService
{
    private readonly IConfiguration _config;

    public SmtpEmailService(IConfiguration config)
    {
        _config = config;
    }

    public Task SendPasswordResetEmailAsync(string toEmail, string resetLink) =>
        EnviarAsync(toEmail, "Recuperación de Contraseña - FincaNova", $@"
                <div style='font-family: Arial, sans-serif; padding: 20px;'>
                    <h2 style='color: #2e7d32;'>Restablecer Contraseña</h2>
                    <p>Haz clic en el siguiente enlace para recuperar tu cuenta. Vence en 5 minutos.</p>
                    <p><a href='{WebUtility.HtmlEncode(resetLink)}' style='background: #2e7d32; color: white; padding: 10px 15px; text-decoration: none; border-radius: 5px; display: inline-block;'>Restablecer Contraseña</a></p>
                    <p>Si no lo pediste, ignora este correo: tu contraseña no cambia.</p>
                </div>");

    public Task SendEmailChangedNoticeAsync(string previousEmail) =>
        EnviarAsync(previousEmail, "Cambió el correo de tu cuenta - FincaNova", @"
                <div style='font-family: Arial, sans-serif; padding: 20px;'>
                    <h2 style='color: #2e7d32;'>Cambió el correo de tu cuenta</h2>
                    <p>Tu cuenta de FincaNova ahora usa otro correo, así que ya no podrás entrar con este.</p>
                    <p>Si no hiciste este cambio, avisa de inmediato al administrador de la finca.</p>
                </div>");

    private async Task EnviarAsync(string toEmail, string asunto, string html)
    {
        var senderName = _config["Smtp:SenderName"] ?? "FincaNova";
        var senderEmail = _config["Smtp:SenderEmail"] ?? "";
        var smtpServer = _config["Smtp:Server"] ?? "smtp.gmail.com";
        var smtpPort = int.Parse(_config["Smtp:Port"] ?? "587");
        var smtpPassword = _config["Smtp:Password"];
        if (string.IsNullOrWhiteSpace(smtpPassword))
            throw new InvalidOperationException("Falta Smtp:Password. Configúralo con user-secrets o con la variable de entorno Smtp__Password.");

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(senderName, senderEmail));
        message.To.Add(new MailboxAddress("", toEmail));
        message.Subject = asunto;
        message.Body = new BodyBuilder { HtmlBody = html }.ToMessageBody();

        using var client = new MailKit.Net.Smtp.SmtpClient();
        await client.ConnectAsync(smtpServer, smtpPort, SecureSocketOptions.StartTls);
        await client.AuthenticateAsync(senderEmail, smtpPassword);
        await client.SendAsync(message);
        await client.DisconnectAsync(true);
    }
}
