using QuickFiller.Domain;

namespace QuickFiller.Domain.Tests;

public sealed class BrazilianDateTests
{
    [Fact]
    public void Parses_a_valid_calendar_date()
    {
        var date = BrazilianDate.Parse("21/05/2019");

        Assert.Equal(21, date.Day);
        Assert.Equal(5, date.Month);
        Assert.Equal(2019, date.Year);
        Assert.True(date.IsValid);
    }

    [Fact]
    public void Impossible_day_is_kept_raw_and_marked_invalid()
    {
        var date = BrazilianDate.Parse("38/05/2019");

        Assert.Equal(38, date.Day);
        Assert.Equal(5, date.Month);
        Assert.Equal(2019, date.Year);
        Assert.False(date.IsValid);
    }

    [Fact]
    public void Impossible_month_is_kept_raw_and_marked_invalid()
    {
        var date = BrazilianDate.Parse("15/13/2019");

        Assert.Equal(15, date.Day);
        Assert.Equal(13, date.Month);
        Assert.Equal(2019, date.Year);
        Assert.False(date.IsValid);
    }

    [Fact]
    public void February_29_on_a_non_leap_year_is_invalid()
    {
        var date = BrazilianDate.Parse("29/02/2019");

        Assert.Equal(29, date.Day);
        Assert.Equal(2, date.Month);
        Assert.Equal(2019, date.Year);
        Assert.False(date.IsValid);
    }

    [Fact]
    public void February_29_on_a_leap_year_is_valid()
    {
        var date = BrazilianDate.Parse("29/02/2020");

        Assert.True(date.IsValid);
    }

    [Fact]
    public void Unreadable_character_makes_the_date_invalid_without_guessing_a_value()
    {
        var date = BrazilianDate.Parse("0?/05/2019");

        Assert.False(date.IsValid);
    }
}
