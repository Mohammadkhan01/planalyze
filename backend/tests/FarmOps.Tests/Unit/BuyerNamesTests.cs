using FarmOps.Application.Features.Buyers;
using FarmOps.Application.Features.Exports;

namespace FarmOps.Tests.Unit;

public sealed class BuyerNamesTests
{
    [Theory]
    [InlineData("Rahim", "rahim", true)]
    [InlineData("Rahim", "Rahim Bepary", true)]
    [InlineData("Rahim Vai", "Rahim", true)]
    [InlineData("Karimullah", "Karimulah", true)]
    [InlineData("Karim", "Salam", false)]
    [InlineData("Rahim", "Rahman", false)]
    [InlineData("Ali", "Alim", false)]
    public void Looks_alike_only_for_probable_duplicates(string a, string b, bool expected) =>
        Assert.Equal(expected, BuyerNames.LookAlike(a, b));

    [Theory]
    [InlineData("hello", "hello")]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("-5.00", "-5.00")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    public void Csv_cells_are_escaped(string input, string expected) => Assert.Equal(expected, ExportService.Cell(input));
}
