namespace Api.Services.Notifications;

public sealed class EmailOptions
{
    public bool Enabled { get; set; } = true;
    public string FromAddress { get; set; } = "no-reply@el.todo";
    public string FromName { get; set; } = "el.todo";
    public string SpaBaseUrl { get; set; } = "https://app.el.todo";
    public SmtpOptions Smtp { get; set; } = new();
}

public sealed class SmtpOptions
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 25;
    public bool UseSsl { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}
