using Xunit;

// "Échec : Discord (0x8A150101)" told nothing: winget's codes are said in plain words, and an
// install that only waits for a restart counts as done.
public sealed class WingetResultsTests
{
    [Fact]
    public void A_restart_to_finish_is_a_success() =>
        Assert.Equal(WingetOutcome.DoneRestart, WingetResults.Of(unchecked((int)0x8A150109)).Outcome);

    [Fact]
    public void Already_installed_is_not_a_failure() =>
        Assert.Equal(WingetOutcome.AlreadyThere, WingetResults.Of(unchecked((int)0x8A15010D)).Outcome);

    [Fact]
    public void An_open_program_is_said_in_words() =>
        Assert.Equal("Discord (le programme est ouvert\u00A0: fermez-le puis réessayez)",
            WingetResults.Failure("Discord", unchecked((int)0x8A150101)));

    [Fact]
    public void An_unknown_code_stays_a_failure_with_its_code() =>
        Assert.Equal(("Truc (0x8A150006)", WingetOutcome.Failed),
            (WingetResults.Failure("Truc", unchecked((int)0x8A150006)), WingetResults.Of(unchecked((int)0x8A150006)).Outcome));

    [Theory]
    [InlineData(0u)]
    [InlineData(0x8A150014u)] // no installed program found
    [InlineData(0x8A15002Bu)] // no newer version for this PC
    public void A_search_that_found_nothing_is_up_to_date(uint code) =>
        Assert.Empty(WingetResults.Listed(unchecked((int)code), new([], 0)).Updates);

    [Fact]
    public void A_search_that_failed_is_not_up_to_date()
    {
        var failed = Assert.Throws<InvalidOperationException>(() => WingetResults.Listed(unchecked((int)0x8A15000F), new([], 0)));
        Assert.Contains("0x8A15000F", failed.Message);
        // One source out of two answered: what it gave still counts.
        Assert.Equal(1, WingetResults.Listed(unchecked((int)0x8A15000F), new([], 1)).Unreadable);
    }

    [Theory]
    [InlineData(0u, true)]
    [InlineData(0x8A150063u, true)] // taken off by hand meanwhile
    [InlineData(0x8A150061u, false)]
    public void A_pin_already_gone_counts_as_removed(uint code, bool gone) =>
        Assert.Equal(gone, WingetResults.Unpinned(unchecked((int)code)));

    [Fact]
    public void Zero_is_done() => Assert.Equal(WingetOutcome.Done, WingetResults.Of(0).Outcome);
}
