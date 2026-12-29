using System.Text;

namespace ExpenseTracker.Api.Services;

/// <summary>
/// Rejects passwords that guessing tools try first. Listed words, keyboard runs, repeated characters
/// and the username add nothing: what remains without them must still be varied enough.
/// </summary>
public static class PasswordStrength
{
    public const int MinimumLength = 10;
    // Either is enough: words need few distinct letters, a random string has many distinct characters.
    private const int DistinctLetters = 4;
    private const int DistinctCharacters = 8;

    private static readonly string[] Guessable =
    [
        "1234567890", "0123456789", "123456789", "987654321", "12345678", "1234567", "123456", "654321", "12345", "1234", "123",
        "!@#$%^&*()", "!@#$%^&*", "!@#$%", "password", "parola", "passw", "contul", "expensetracker", "expense", "tracker", "micutu", "administrator", "admin",
        "welcome", "letmein", "iloveyou", "teiubesc", "iubire", "dragoste", "secret", "changeme", "schimba", "qwertyuiop",
        "qwerty", "azerty", "asdfghjkl", "asdfgh", "asdf", "zxcvbnm", "zxcvbn", "qazwsx", "monkey", "dragon", "master", "football",
        "fotbal", "baseball", "superman", "batman", "princess", "printesa", "sunshine", "shadow", "michael", "jordan", "steaua",
        "dinamo", "rapid", "romania", "bucuresti", "bogdan", "andrei", "alexandru", "alexandra", "maria", "elena", "mihai",
        "cristina", "daniel", "gabriel", "google", "facebook", "samsung", "iphone", "internet", "computer", "abcdefghij", "abcdef",
        "abcd", "abc", "user", "test", "login", "root", "guest", "default", "ianuarie", "februarie", "martie", "aprilie", "iunie",
        "iulie", "august", "septembrie", "octombrie", "noiembrie", "decembrie", "primavara", "toamna", "iarna", "summer", "winter"
    ];

    /// <summary>The reason to refuse the password, or null.</summary>
    public static string? Problem(string password, string username)
    {
        if (password.Length < MinimumLength) return $"Parola trebuie să aibă cel puțin {MinimumLength} caractere.";
        if (Encoding.UTF8.GetByteCount(password) > 72) return "Parola depășește limita de 72 de octeți UTF-8.";
        return IsGuessable(password, username)
            ? "Parola este ușor de ghicit. Folosește câteva cuvinte fără legătură între ele, nu nume, date sau șiruri de pe tastatură."
            : null;
    }

    private static bool IsGuessable(string password, string username)
    {
        var text = new string(password.ToLowerInvariant().Select(c => c switch
        {
            '@' or '4' => 'a', '0' => 'o', '1' or '!' => 'i', '3' => 'e', '$' or '5' => 's', '7' => 't', _ => c
        }).ToArray());
        var name = username.Trim().ToLowerInvariant();
        // Both spellings count, or "p4rola" would hide behind digits and "1234567890" behind letters.
        return !Varied(text, name) || !Varied(password.ToLowerInvariant(), name);
    }

    private static bool Varied(string text, string name)
    {
        foreach (var word in name.Length >= 4 ? Guessable.Prepend(name) : Guessable)
            text = text.Replace(word, " ", StringComparison.Ordinal);
        var left = text.Where(c => !char.IsWhiteSpace(c)).Distinct().ToList();
        return left.Count >= DistinctCharacters || left.Count(char.IsLetter) >= DistinctLetters;
    }
}
