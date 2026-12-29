namespace ExpenseTracker.Api.Services;

/// <summary>
/// "Firefox · Windows" from a User-Agent. Only fixed names are returned, so nothing that the client
/// sends is stored or shown. Browsers can lie: this helps the owner to recognise a session, nothing else.
/// </summary>
public static class DeviceLabel
{
    public const int MaxLength = 60;

    // Order matters: most browsers also claim to be Chrome and Safari.
    private static readonly (string Token, string Name)[] Browsers =
    [
        ("Edg", "Edge"), ("OPR/", "Opera"), ("SamsungBrowser/", "Samsung Internet"), ("Firefox/", "Firefox"),
        ("FxiOS/", "Firefox"), ("CriOS/", "Chrome"), ("Chrome/", "Chrome"), ("Safari/", "Safari")
    ];
    private static readonly (string Token, string Name)[] Systems =
    [
        ("iPhone", "iPhone"), ("iPad", "iPad"), ("Android", "Android"), ("Windows", "Windows"),
        ("Mac OS X", "macOS"), ("CrOS", "ChromeOS"), ("Linux", "Linux")
    ];

    public static string From(string? userAgent)
    {
        if (string.IsNullOrEmpty(userAgent)) return "";
        string? Find((string Token, string Name)[] known) =>
            known.FirstOrDefault(k => userAgent.Contains(k.Token, StringComparison.Ordinal)).Name;
        return string.Join(" · ", new[] { Find(Browsers), Find(Systems) }.OfType<string>());
    }
}
