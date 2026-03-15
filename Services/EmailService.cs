using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace BookEase.Services
{
    public class EmailService : IEmailService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailService> _logger;

        public EmailService(IConfiguration configuration, ILogger<EmailService> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task SendStaffWelcomeEmailAsync(string toEmail, string fullName, string plainPassword, string loginUrl)
        {
            var smtpHost = _configuration["SmtpSettings:Host"]?.Trim()
                ?? throw new InvalidOperationException("SMTP Host is not configured in appsettings.json.");
            var smtpPort = int.Parse(_configuration["SmtpSettings:Port"] ?? "587");
            var senderEmail = _configuration["SmtpSettings:SenderEmail"]?.Trim()
                ?? throw new InvalidOperationException("SMTP SenderEmail is not configured in appsettings.json.");
            var appPassword = (_configuration["SmtpSettings:AppPassword"]
                ?? throw new InvalidOperationException("SMTP AppPassword is not configured in appsettings.json."))
                .Replace(" ", "");
            var senderName = _configuration["SmtpSettings:SenderName"]?.Trim() ?? "BookEase";

            // Gmail App Passwords are always exactly 16 lowercase letters
            if (appPassword.Length != 16)
            {
                _logger.LogWarning(
                    "App Password is {Len} characters — Gmail App Passwords are always 16 characters. " +
                    "Please verify you copied all 16 characters from https://myaccount.google.com/apppasswords",
                    appPassword.Length);
            }

            _logger.LogInformation(
                "SMTP Config => Host: {Host}, Port: {Port}, SenderEmail: {Email}, AppPassword length: {Len}",
                smtpHost, smtpPort, senderEmail, appPassword.Length);

            // Build the email — From MUST match the authenticated Gmail account
            var fromAddress = new MailboxAddress(senderName, senderEmail);

            var message = new MimeMessage();
            message.From.Add(fromAddress);
            message.Sender = fromAddress;
            message.To.Add(new MailboxAddress(fullName, toEmail));
            message.Subject = "Welcome to BookEase — Your Account Details";

            var bodyBuilder = new BodyBuilder
            {
                HtmlBody = $@"
                <style>
                    @@import url('https://fonts.googleapis.com/css2?family=Poppins:wght@300;400;600;700&display=swap');
                </style>
                <div style='font-family: Poppins, Arial, Helvetica, sans-serif; max-width: 600px; margin: 0 auto; background-color: #fef3c7; padding: 32px; border-radius: 12px;'>
                    <div style='background-color: #ffffff; padding: 32px; border-radius: 8px; box-shadow: 0 1px 3px rgba(0,0,0,0.1);'>
                        <h1 style='font-family: Poppins, Arial, Helvetica, sans-serif; color: #1e40af; font-size: 24px; font-weight: 700; margin: 0 0 8px 0;'>Welcome to BookEase!</h1>
                        <p style='font-family: Poppins, Arial, Helvetica, sans-serif; color: #6b7280; font-size: 14px; margin: 0 0 24px 0;'>Hi {fullName}, your staff account has been created.</p>
                        
                        <div style='background-color: #f9fafb; padding: 20px; border-radius: 8px; margin-bottom: 24px;'>
                            <p style='font-family: Poppins, Arial, Helvetica, sans-serif; color: #374151; font-size: 14px; font-weight: 600; margin: 0 0 12px 0;'>Your Login Credentials:</p>
                            <table style='width: 100%; border-collapse: collapse;'>
                                <tr>
                                    <td style='padding: 8px 0; color: #6b7280; font-size: 13px; font-family: Poppins, Arial, sans-serif; width: 100px;'>Username:</td>
                                    <td style='padding: 8px 0; color: #1f2937; font-size: 14px; font-weight: 600; font-family: &quot;Courier New&quot;, Courier, monospace; letter-spacing: 0.5px;'>{toEmail}</td>
                                </tr>
                                <tr>
                                    <td style='padding: 8px 0; color: #6b7280; font-size: 13px; font-family: Poppins, Arial, sans-serif;'>Password:</td>
                                    <td style='padding: 8px 0; color: #1f2937; font-size: 14px; font-weight: 600; font-family: &quot;Courier New&quot;, Courier, monospace; letter-spacing: 1px;'>{plainPassword}</td>
                                </tr>
                            </table>
                        </div>
                        
                        <p style='font-family: Poppins, Arial, Helvetica, sans-serif; color: #6b7280; font-size: 13px; margin: 0 0 20px 0;'>Please use these credentials to access your specific dashboard. Change your password after your first login for security purposes.</p>
                        
                        <a href='{loginUrl}' style='display: inline-block; background-color: #2563eb; color: #ffffff; text-decoration: none; padding: 12px 28px; border-radius: 8px; font-size: 14px; font-weight: 600; font-family: Poppins, Arial, Helvetica, sans-serif;'>
                            Login to BookEase
                        </a>
                        
                        <hr style='border: none; border-top: 1px solid #e5e7eb; margin: 28px 0 16px 0;' />
                        <p style='font-family: Poppins, Arial, Helvetica, sans-serif; color: #9ca3af; font-size: 11px; margin: 0;'>This is an automated message from BookEase. Please do not reply to this email.</p>
                    </div>
                </div>"
            };

            message.Body = bodyBuilder.ToMessageBody();

            using var client = new SmtpClient();
            client.Timeout = 30000; // 30-second timeout
            try
            {
                // Step 1: Connect to smtp.gmail.com:587 with STARTTLS
                _logger.LogInformation("Step 1/3 — Connecting to {Host}:{Port} with StartTls...", smtpHost, smtpPort);
                await client.ConnectAsync(smtpHost, smtpPort, SecureSocketOptions.StartTls);
                _logger.LogInformation("Connected successfully.");

                // Step 2: Authenticate with SenderEmail + AppPassword
                _logger.LogInformation("Step 2/3 — Authenticating as {Email}...", senderEmail);
                await client.AuthenticateAsync(senderEmail, appPassword);
                _logger.LogInformation("Authenticated successfully.");

                // Step 3: Send the email
                _logger.LogInformation("Step 3/3 — Sending email to {Recipient}...", toEmail);
                await client.SendAsync(message);
                _logger.LogInformation("Email sent successfully to {Email}.", toEmail);
            }
            catch (MailKit.Security.AuthenticationException authEx)
            {
                _logger.LogError(authEx,
                    "SMTP AUTH FAILED for '{Email}'. Gmail rejected the credentials. " +
                    "Verify: (1) SenderEmail matches the Gmail that generated the App Password, " +
                    "(2) App Password is exactly 16 characters, (3) 2-Step Verification is ON for that Gmail account.",
                    senderEmail);
                throw new InvalidOperationException(
                    $"Gmail rejected login for '{senderEmail}'. Ensure your App Password is correct (16 chars, no spaces) " +
                    $"and that it belongs to this exact Gmail address. Current password length: {appPassword.Length} chars.", authEx);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email send failed for {Email}. Error: {Message}", toEmail, ex.Message);
                throw new InvalidOperationException($"Failed to send email to {toEmail}. Error: {ex.Message}", ex);
            }
            finally
            {
                if (client.IsConnected)
                    await client.DisconnectAsync(true);
            }
        }

        public async Task SendPasswordResetEmailAsync(string toEmail, string fullName, string resetUrl)
        {
            var smtpHost = _configuration["SmtpSettings:Host"]?.Trim()
                ?? throw new InvalidOperationException("SMTP Host is not configured in appsettings.json.");
            var smtpPort = int.Parse(_configuration["SmtpSettings:Port"] ?? "587");
            var senderEmail = _configuration["SmtpSettings:SenderEmail"]?.Trim()
                ?? throw new InvalidOperationException("SMTP SenderEmail is not configured in appsettings.json.");
            var appPassword = (_configuration["SmtpSettings:AppPassword"]
                ?? throw new InvalidOperationException("SMTP AppPassword is not configured in appsettings.json."))
                .Replace(" ", "");
            var senderName = _configuration["SmtpSettings:SenderName"]?.Trim() ?? "BookEase";

            var fromAddress = new MailboxAddress(senderName, senderEmail);

            var message = new MimeMessage();
            message.From.Add(fromAddress);
            message.Sender = fromAddress;
            message.To.Add(new MailboxAddress(fullName, toEmail));
            message.Subject = "BookEase Password Reset Request";

            var bodyBuilder = new BodyBuilder
            {
                HtmlBody = $@"
                <style>
                    @@import url('https://fonts.googleapis.com/css2?family=Poppins:wght@300;400;600;700&display=swap');
                </style>
                <div style='font-family: Poppins, Arial, Helvetica, sans-serif; max-width: 600px; margin: 0 auto; background-color: #fef3c7; padding: 32px; border-radius: 12px;'>
                    <div style='background-color: #ffffff; padding: 32px; border-radius: 8px; box-shadow: 0 1px 3px rgba(0,0,0,0.1);'>
                        <h1 style='font-family: Poppins, Arial, Helvetica, sans-serif; color: #1e40af; font-size: 22px; font-weight: 700; margin: 0 0 8px 0;'>Reset Your Password</h1>
                        <p style='font-family: Poppins, Arial, Helvetica, sans-serif; color: #6b7280; font-size: 14px; margin: 0 0 20px 0;'>Hi {fullName}, we received a request to reset your BookEase password.</p>

                        <a href='{resetUrl}' style='display: inline-block; background-color: #2563eb; color: #ffffff; text-decoration: none; padding: 12px 28px; border-radius: 8px; font-size: 14px; font-weight: 600; font-family: Poppins, Arial, Helvetica, sans-serif;'>
                            Reset Password
                        </a>

                        <p style='font-family: Poppins, Arial, Helvetica, sans-serif; color: #6b7280; font-size: 13px; margin: 20px 0 0 0;'>This link will expire in 30 minutes. If you did not request this, you can safely ignore this email.</p>

                        <hr style='border: none; border-top: 1px solid #e5e7eb; margin: 28px 0 16px 0;' />
                        <p style='font-family: Poppins, Arial, Helvetica, sans-serif; color: #9ca3af; font-size: 11px; margin: 0;'>This is an automated message from BookEase. Please do not reply to this email.</p>
                    </div>
                </div>"
            };

            message.Body = bodyBuilder.ToMessageBody();

            using var client = new SmtpClient();
            client.Timeout = 30000;

            try
            {
                await client.ConnectAsync(smtpHost, smtpPort, SecureSocketOptions.StartTls);
                await client.AuthenticateAsync(senderEmail, appPassword);
                await client.SendAsync(message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send password reset email to {Email}", toEmail);
                throw;
            }
            finally
            {
                if (client.IsConnected)
                    await client.DisconnectAsync(true);
            }
        }
    }
}
