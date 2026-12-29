using System.Globalization;
using System.Text;
using ExpenseTracker.Api.Models;

namespace ExpenseTracker.Api.Infrastructure;

/// <summary>An all-day event. The uid stays the same between exports, so calendar programs update instead of duplicating.</summary>
public sealed record CalendarEvent(string Uid, DateOnly Date, string Summary, string Description);

public static class CalendarExport
{
    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\r\n", "\\n")
        .Replace("\r", "\\n").Replace("\n", "\\n").Replace(";", "\\;").Replace(",", "\\,");

    // RFC 5545: content lines fold at 75 octets without splitting UTF-8 characters.
    private static void Line(StringBuilder output, string value)
    {
        var octets = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (octets + rune.Utf8SequenceLength > 75) { output.Append("\r\n "); octets = 1; }
            output.Append(rune.ToString()); octets += rune.Utf8SequenceLength;
        }
        output.Append("\r\n");
    }

    public static byte[] Build(IEnumerable<SubscriptionItem> subscriptions, DateTime utcNow) => Build(subscriptions
        .Where(s => s.IsActive && s.NextBillingDate != default)
        .Select(s => new CalendarEvent($"{s.Id:D}", s.NextBillingDate, s.Name,
            $"Cost planificat: {s.Cost.ToString("0.00", CultureInfo.InvariantCulture)} {s.Currency}. Nu confirmă efectuarea plății.")), utcNow);

    /// <summary>With a name the file is a calendar to subscribe to, and says how often it is worth reading again.</summary>
    public static byte[] Build(IEnumerable<CalendarEvent> events, DateTime utcNow, string? name = null)
    {
        var output = new StringBuilder();
        Line(output, "BEGIN:VCALENDAR"); Line(output, "VERSION:2.0");
        Line(output, "PRODID:-//Expense Tracker//Subscriptions//RO"); Line(output, "CALSCALE:GREGORIAN");
        if (name is not null)
        {
            Line(output, "NAME:" + Escape(name)); Line(output, "X-WR-CALNAME:" + Escape(name));
            Line(output, "REFRESH-INTERVAL;VALUE=DURATION:PT12H"); Line(output, "X-PUBLISHED-TTL:PT12H");
        }
        foreach (var item in events.Where(e => e.Date.Year < 9999))
        {
            Line(output, "BEGIN:VEVENT"); Line(output, $"UID:{item.Uid}@expense-tracker");
            Line(output, "DTSTAMP:" + utcNow.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture));
            Line(output, "DTSTART;VALUE=DATE:" + item.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            Line(output, "DTEND;VALUE=DATE:" + item.Date.AddDays(1).ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            Line(output, "SUMMARY:" + Escape(item.Summary));
            Line(output, "DESCRIPTION:" + Escape(item.Description));
            Line(output, "TRANSP:TRANSPARENT"); Line(output, "END:VEVENT");
        }
        Line(output, "END:VCALENDAR");
        return Encoding.UTF8.GetBytes(output.ToString());
    }
}
