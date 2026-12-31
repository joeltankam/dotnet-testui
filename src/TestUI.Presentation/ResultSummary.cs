namespace TestUI.Presentation;

/// <summary>Results of the tests by kind, for the bar that shows their proportions.</summary>
/// <param name="Passed">Tests that passed.</param>
/// <param name="Failed">Tests that failed or were aborted.</param>
/// <param name="Skipped">Tests that were skipped or have no conclusion.</param>
/// <param name="Remaining">Tests without a result.</param>
public readonly record struct ResultSummary(int Passed, int Failed, int Skipped, int Remaining);
