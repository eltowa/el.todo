namespace Api.Services.Notifications;

public static class NotificationTextComposer
{
    public static (string Title, string Body) Compose(
        string textKey,
        IReadOnlyDictionary<string, string> args)
    {
        string title = Truncate(Render(textKey, args), 200);
        string body = args.TryGetValue("body", out string? bodyTemplate)
            ? Truncate(Render(bodyTemplate, args), 2000)
            : title;

        return (title, body);
    }

    private static string Render(string template, IReadOnlyDictionary<string, string> args)
    {
        string rendered = template;
        foreach ((string key, string value) in args)
        {
            rendered = rendered.Replace($"{{{key}}}", value, StringComparison.Ordinal);
        }

        return rendered.Trim();
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
