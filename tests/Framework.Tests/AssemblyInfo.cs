using NUnit.Framework;

// ── Parallel execution ──────────────────────────────────────────────────────
// Children = scenarios run in parallel (also scenarios of the same feature). Every scenario gets its own browser
// context from BrowserPool, so scenarios never share state. Tag a feature or scenario @nonparallel to run it on its own
// (reqnroll.json → addNonParallelizableMarkerForTags).
//
// The NUMBER of workers is not set here: it comes from config, Execution__Workers in Config/appsettings.env
// (or AF_Execution__Workers / .env), and is applied when the project is built (see Framework.Tests.csproj).
[assembly: Parallelizable(ParallelScope.Children)]
