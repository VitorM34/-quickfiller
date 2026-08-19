using QuickFiller.Domain.Warnings;

namespace QuickFiller.Domain.Tests;

public sealed class PayslipWarningsTests
{
    [Fact]
    public void A_page_with_no_fields_and_no_bases_is_empty()
    {
        Assert.True(PayslipWarnings.IsPageEmpty(fieldsCount: 0, basesCount: 0));
    }

    [Fact]
    public void A_page_with_fields_is_not_empty()
    {
        Assert.False(PayslipWarnings.IsPageEmpty(fieldsCount: 1, basesCount: 0));
    }

    [Fact]
    public void A_page_with_only_bases_is_not_empty()
    {
        Assert.False(PayslipWarnings.IsPageEmpty(fieldsCount: 0, basesCount: 1));
    }

    [Fact]
    public void Parses_a_valid_competency()
    {
        var competency = MonthCompetency.Parse("2020", "01");

        Assert.Equal(2020, competency.Year);
        Assert.Equal(1, competency.Month);
        Assert.True(competency.IsValid);
    }

    [Fact]
    public void Month_13_is_kept_raw_and_marked_invalid()
    {
        var competency = MonthCompetency.Parse("2020", "13");

        Assert.Equal(13, competency.Month);
        Assert.False(competency.IsValid);
    }

    [Fact]
    public void December_rolls_over_to_january_of_the_next_year()
    {
        var december = MonthCompetency.Parse("2020", "12");
        var next = december.NextExpected();

        Assert.Equal(2021, next.Year);
        Assert.Equal(1, next.Month);
    }

    [Fact]
    public void First_valid_page_has_nothing_to_compare_against()
    {
        var current = MonthCompetency.Parse("2020", "01");

        Assert.False(PayslipWarnings.IsMonthOutOfSequence(previousValid: null, current));
    }

    [Fact]
    public void The_immediately_following_month_is_sequential()
    {
        var previous = MonthCompetency.Parse("2020", "01");
        var current = MonthCompetency.Parse("2020", "02");

        Assert.False(PayslipWarnings.IsMonthOutOfSequence(previous, current));
    }

    [Fact]
    public void December_to_january_counts_as_sequential()
    {
        var previous = MonthCompetency.Parse("2020", "12");
        var current = MonthCompetency.Parse("2021", "01");

        Assert.False(PayslipWarnings.IsMonthOutOfSequence(previous, current));
    }

    [Fact]
    public void Skipping_a_month_is_out_of_sequence()
    {
        var previous = MonthCompetency.Parse("2020", "01");
        var current = MonthCompetency.Parse("2020", "03");

        Assert.True(PayslipWarnings.IsMonthOutOfSequence(previous, current));
    }

    [Fact]
    public void Repeating_the_same_competency_does_not_break_the_sequence()
    {
        // payroll-02: MÊS e ACERTO viram duas entradas em pages[] com a mesma competência.
        var mes = MonthCompetency.Parse("2018", "08");
        var acerto = MonthCompetency.Parse("2018", "08");

        Assert.False(PayslipWarnings.IsMonthOutOfSequence(mes, acerto));
    }

    [Fact]
    public void An_illegible_competency_does_not_break_the_chain()
    {
        var previous = MonthCompetency.Parse("2020", "05");
        var current = MonthCompetency.Parse("2020", "13");

        Assert.False(PayslipWarnings.IsMonthOutOfSequence(previous, current));
    }

    [Fact]
    public void A_question_mark_in_any_raw_value_flags_uncertainty()
    {
        Assert.True(PayslipWarnings.HasUncertainty(["0010", "Salário Base", "220,00", "2.3?9,77"]));
    }

    [Fact]
    public void No_question_marks_anywhere_does_not_flag_uncertainty()
    {
        Assert.False(PayslipWarnings.HasUncertainty(["0010", "Salário Base", "220,00", "2.389,77"]));
    }
}
