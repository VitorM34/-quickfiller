using QuickFiller.Domain;
using QuickFiller.Domain.Warnings;

namespace QuickFiller.Domain.Tests;

public sealed class TimeCardWarningsTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(4, false)]
    [InlineData(1, true)]
    [InlineData(3, true)]
    public void HasOddPunchCount_flags_only_odd_counts(int punchCount, bool expected)
    {
        Assert.Equal(expected, TimeCardWarnings.HasOddPunchCount(punchCount));
    }

    [Fact]
    public void First_day_in_the_document_has_nothing_to_compare_against()
    {
        var current = BrazilianDate.Parse("21/05/2019");

        Assert.False(TimeCardWarnings.IsDateOutOfSequence(previous: null, current));
    }

    [Fact]
    public void A_date_that_moves_forward_is_not_out_of_sequence()
    {
        var previous = BrazilianDate.Parse("21/05/2019");
        var current = BrazilianDate.Parse("22/05/2019");

        Assert.False(TimeCardWarnings.IsDateOutOfSequence(previous, current));
    }

    [Fact]
    public void A_date_that_jumps_backward_is_out_of_sequence()
    {
        var previous = BrazilianDate.Parse("21/05/2019");
        var current = BrazilianDate.Parse("20/05/2019");

        Assert.True(TimeCardWarnings.IsDateOutOfSequence(previous, current));
    }

    [Fact]
    public void Repeating_the_same_date_is_not_out_of_sequence()
    {
        var previous = BrazilianDate.Parse("21/05/2019");
        var current = BrazilianDate.Parse("21/05/2019");

        Assert.False(TimeCardWarnings.IsDateOutOfSequence(previous, current));
    }

    [Fact]
    public void An_impossible_current_date_is_always_out_of_sequence()
    {
        var previous = BrazilianDate.Parse("21/05/2019");
        var current = BrazilianDate.Parse("38/05/2019");

        Assert.True(TimeCardWarnings.IsDateOutOfSequence(previous, current));
    }

    [Fact]
    public void An_impossible_first_date_is_out_of_sequence_even_without_a_previous_day()
    {
        var current = BrazilianDate.Parse("38/05/2019");

        Assert.True(TimeCardWarnings.IsDateOutOfSequence(previous: null, current));
    }

    [Fact]
    public void A_question_mark_in_the_date_flags_uncertainty()
    {
        Assert.True(TimeCardWarnings.HasUncertainty("2?/05/2019", []));
    }

    [Fact]
    public void A_question_mark_in_any_punch_time_flags_uncertainty()
    {
        Assert.True(TimeCardWarnings.HasUncertainty("21/05/2019", ["08:25", "1?:00"]));
    }

    [Fact]
    public void No_question_marks_anywhere_does_not_flag_uncertainty()
    {
        Assert.False(TimeCardWarnings.HasUncertainty("21/05/2019", ["08:25", "18:25"]));
    }
}
