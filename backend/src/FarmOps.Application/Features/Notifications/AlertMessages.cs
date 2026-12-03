using System.Globalization;
using System.Text;
using FarmOps.Application.Features.Alerts;

namespace FarmOps.Application.Features.Notifications;

public sealed record FarmAlerts(string FarmName, IReadOnlyList<AlertDto> Alerts);

/// <summary>
/// Words the day's alerts as a short text message in English or Bangla. The app words the same alerts on screen, so the two
/// say the same thing. Kept as plain functions so it can be tested without a database.
/// </summary>
public static class AlertMessages
{
    private const int MaxLines = 8;
    private const int MaxLength = 700;
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");
    private static readonly CultureInfo Bangla = CultureInfo.GetCultureInfo("bn-BD");

    public static int Count(IReadOnlyList<FarmAlerts> farms) => farms.Sum(f => f.Alerts.Count);

    public static string Compose(string language, string business, DateOnly date, IReadOnlyList<FarmAlerts> farms)
    {
        var bn = language == "bn";
        var total = Count(farms);
        var sb = new StringBuilder();
        sb.Append("FarmOps - ").Append(business).Append(", ").AppendLine(date.ToString("d MMM", bn ? Bangla : English));
        sb.AppendLine(bn ? $"নজর দেওয়া দরকার ({total}টি):" : total == 1 ? "1 thing needs attention:" : $"{total} things need attention:");

        var lines = 0;
        var showFarm = farms.Count(f => f.Alerts.Count > 0) > 1;
        foreach (var farm in farms.Where(f => f.Alerts.Count > 0))
        {
            if (showFarm) sb.AppendLine(farm.FarmName);
            foreach (var a in farm.Alerts)
            {
                if (lines == MaxLines) break;
                sb.Append(a.Severity == "critical" ? "! " : "- ").AppendLine(Line(a, bn));
                lines++;
            }
        }
        if (total > lines) sb.AppendLine(bn ? $"আরও {total - lines}টি অ্যাপে দেখুন।" : $"and {total - lines} more in the app.");

        var text = sb.ToString().TrimEnd();
        return text.Length <= MaxLength ? text : text[..(MaxLength - 1)] + "…";
    }

    public static string Test(string language) => language == "bn"
        ? "FarmOps: এটি একটি পরীক্ষামূলক বার্তা। প্রতিদিন এখানে নজর দেওয়ার মতো বিষয়ের সারসংক্ষেপ পাবেন।"
        : "FarmOps: this is a test message. You will get a daily summary of what needs attention here.";

    private static string Line(AlertDto a, bool bn)
    {
        var who = a.Subject ?? "";
        var amount = a.Amount is { } m ? m.ToString("0.##", CultureInfo.InvariantCulture) : "";
        var days = a.Days?.ToString(CultureInfo.InvariantCulture) ?? "";
        var money = a.Amount is { } d ? decimal.Round(d, 0).ToString("0", CultureInfo.InvariantCulture) : "";

        return a.Kind switch
        {
            "routine-missed" => bn ? $"\"{who}\" {a.Detail}-এর মধ্যে করার কথা ছিল, এখনো হয়নি।" : $"\"{who}\" was due by {a.Detail} and is not done yet.",
            "stock-low" when (a.Amount ?? 0) <= 0 => bn ? $"{who} শেষ হয়ে গেছে।" : $"{who} has run out.",
            "stock-low" => bn ? $"{who} কমে এসেছে: আর {amount} {a.Detail} আছে।" : $"{who} is running low: {amount} {a.Detail} left.",
            "mortality-high" => bn ? $"{who}: গত ১৪ দিনে {days}টি মারা গেছে ({amount}%)।" : $"{who}: {days} died in the last 14 days ({amount}% of the animals).",
            "cycle-overdue" => bn ? $"{who} প্রত্যাশিত শেষের তারিখ পেরিয়ে {days} দিন হয়ে গেছে।" : $"{who} is {days} days past its expected end date.",
            "buyer-due" => bn ? $"{who}-এর কাছে {money} টাকা পাওনা, {days} দিন ধরে কিছু দেননি।" : $"{who} owes {money} Tk and has not paid for {days} days.",
            "wages-due" => bn ? $"{who}-কে মজুরি বাবদ {money} টাকা দিতে হবে।" : $"{who} is owed {money} Tk in wages.",
            "supplier-due" => bn ? $"{who}-কে {money} টাকা দেওয়া বাকি, {days} দিন ধরে কিছু দেননি।" : $"You owe {who} {money} Tk and have not paid for {days} days.",
            "calving-soon" when (a.Days ?? 0) < 0 => bn ? $"{who}-এর বাচ্চা হওয়ার সম্ভাব্য তারিখ {-(a.Days ?? 0)} দিন আগে পেরিয়ে গেছে।" : $"{who} is {-(a.Days ?? 0)} days past its expected calving date.",
            "calving-soon" => bn ? $"{who}-এর বাচ্চা হওয়ার সম্ভাব্য সময় {days} দিনের মধ্যে।" : $"{who} is expected to calve in {days} days.",
            "weigh-due" => bn ? $"{amount}টি পশুর ওজন ৩০ দিনের বেশি নেওয়া হয়নি।" : $"{amount} animals have not been weighed for over 30 days.",
            _ => who
        };
    }
}
