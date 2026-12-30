namespace SD.API.Services
{
    internal class EmailService(IHttpClientFactory factory)
    {
        public void SendWelcomeEmail(string userId, string email, string displayName, CancellationToken cancellationToken)
        {
            var zepto = new ZeptoMailClient(factory, ApiStartup.Configurations.ZeptoMail!.ApiKey!);

            if (email.NotEmpty()) _ = zepto.SendWelcomeTemplate(userId, email, displayName, cancellationToken);
        }
    }
}