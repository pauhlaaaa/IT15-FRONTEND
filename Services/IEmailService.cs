namespace BookEase.Services
{
    public interface IEmailService
    {
        Task SendStaffWelcomeEmailAsync(string toEmail, string fullName, string plainPassword, string loginUrl);
        Task SendPasswordResetEmailAsync(string toEmail, string fullName, string resetUrl);
    }
}
