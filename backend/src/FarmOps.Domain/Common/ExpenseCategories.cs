namespace FarmOps.Domain.Common;

public sealed record ExpenseCategory(string Key, string English, string Bangla);

public static class ExpenseCategories
{
    public const string Other = "Other";

    public static IReadOnlyList<ExpenseCategory> All { get; } =
    [
        new("Feed", "Feed", "খাদ্য"),
        new("Medicine", "Medicine and vaccine", "ওষুধ ও টিকা"),
        new("Seed", "Seed, fry and chicks", "বীজ ও পোনা"),
        new("Fertilizer", "Fertilizer and lime", "সার ও চুন"),
        new("Labor", "Labor and wages", "শ্রমিক মজুরি"),
        new("Electricity", "Electricity", "বিদ্যুৎ"),
        new("Fuel", "Fuel", "জ্বালানি"),
        new("Water", "Water and irrigation", "পানি ও সেচ"),
        new("Repair", "Repair and maintenance", "মেরামত"),
        new("Transport", "Transport", "পরিবহন"),
        new("Rent", "Rent and lease", "ভাড়া"),
        new("Equipment", "Equipment", "যন্ত্রপাতি"),
        new("Packaging", "Packaging", "প্যাকেজিং"),
        new(Other, "Other", "অন্যান্য")
    ];

    public static bool IsValid(string key) => All.Any(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string key) =>
        All.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase))?.Key ?? Other;
}
