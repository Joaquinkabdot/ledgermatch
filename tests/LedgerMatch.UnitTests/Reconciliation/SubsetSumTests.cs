using LedgerMatch.Domain.Reconciliation;

namespace LedgerMatch.UnitTests.Reconciliation;

public sealed class SubsetSumTests
{
    [Fact]
    public void Finds_the_pair_that_adds_up_exactly()
    {
        var solutions = SubsetSum.FindExact([100m, 363m, 250m, 484m], 847m, minItems: 2, maxItems: 4, maxSolutions: 2);

        solutions.Should().ContainSingle().Which.Should().Equal(1, 3);
    }

    [Fact]
    public void Works_with_cents_without_floating_point_error()
    {
        // 0.10 + 0.20 == 0.30 holds for decimal (it does not for double).
        SubsetSum.FindExact([0.10m, 0.20m, 5m], 0.30m, 2, 3, 2).Should().ContainSingle().Which.Should().Equal(0, 1);
    }

    [Fact]
    public void Prefers_smaller_combinations_and_reports_ambiguity()
    {
        var solutions = SubsetSum.FindExact([50m, 50m, 25m, 25m], 100m, minItems: 2, maxItems: 4, maxSolutions: 2);

        solutions.Should().HaveCount(2);
        solutions[0].Should().Equal(0, 1);
        solutions[1].Should().HaveCount(3);
    }

    [Fact]
    public void Respects_the_maximum_number_of_items()
    {
        SubsetSum.FindExact([10m, 10m, 10m, 10m], 40m, minItems: 2, maxItems: 3, maxSolutions: 2).Should().BeEmpty();
    }

    [Fact]
    public void Returns_nothing_when_no_combination_matches()
    {
        SubsetSum.FindExact([10m, 20m, 30m], 15m, 2, 3, 2).Should().BeEmpty();
    }

    [Fact]
    public void Stops_after_the_requested_number_of_solutions()
    {
        var values = Enumerable.Repeat(1m, 12).ToList();

        SubsetSum.FindExact(values, 2m, 2, 2, maxSolutions: 2).Should().HaveCount(2);
    }

    [Fact]
    public void Validates_its_bounds()
    {
        var act = () => SubsetSum.FindExact([1m], 1m, minItems: 0, maxItems: 1, maxSolutions: 1);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
