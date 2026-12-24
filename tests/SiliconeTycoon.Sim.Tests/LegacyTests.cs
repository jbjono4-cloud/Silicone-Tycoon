using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    /// <summary>Phase 24: difficulty, sandbox, the final year and the legacy score, and the guided first steps.</summary>
    public class LegacyTests
    {
        static GameData D => TestData.Load();

        static GameState Game(Difficulty diff = Difficulty.Normal, bool sandbox = false, int endYear = 0, bool tutorial = false, int year = 1970, double cash = 6_000_000) =>
            Simulation.NewGame(D, new NewGameOptions { EventRate = 0, Seed = 1, StartYear = year, StartingCash = cash, Difficulty = diff, Sandbox = sandbox, EndYear = endYear, Tutorial = tutorial });

        [Fact]
        public void DifficultyChangesMoneyRivalsAndLoans()
        {
            var easy = Game(Difficulty.Easy);
            var normal = Game();
            var brutal = Game(Difficulty.Brutal);
            Assert.True(easy.Cash > normal.Cash && normal.Cash > brutal.Cash);
            Assert.True(Finance.InterestRate(brutal) > Finance.InterestRate(normal));
            Assert.True(Finance.InterestRate(easy) < Finance.InterestRate(normal));
            var rn = Rivals.Get(normal, "meridian");
            var rb = Rivals.Get(brutal, "meridian");
            Assert.True(rb.BasePriceFactor < rn.BasePriceFactor);
            Assert.True(rb.NextNodeDue < rn.NextNodeDue, $"{rb.NextNodeDue:0.00} against {rn.NextNodeDue:0.00}");
        }

        [Fact]
        public void NormalIsTheCalibratedGame()
        {
            Assert.Equal(1, Difficulties.CashFactor(Difficulty.Normal));
            Assert.Equal(0, Difficulties.RivalLagYears(Difficulty.Normal));
            Assert.Equal(1, Difficulties.RivalPriceFactor(Difficulty.Normal));
            Assert.Equal(0, Difficulties.InterestExtra(Difficulty.Normal));
        }

        [Fact]
        public void ASandboxCompanyNeverGoesUnder()
        {
            var s = Game(sandbox: true);
            s.Ledger.Cash = -1_000_000_000;
            Simulation.AdvanceMonths(D, s, Simulation.MaxOverdrawnMonths + 3);
            Assert.False(s.GameOver);
            Assert.Equal(0, Legacy.Score(D, s).Total);
        }

        [Fact]
        public void GoingUnderIsJudgedAtHalf()
        {
            var s = Game();
            s.Ledger.Cash = -1_000_000_000;
            Simulation.AdvanceMonths(D, s, Simulation.MaxOverdrawnMonths + 3);
            Assert.True(s.GameOver);
            Assert.NotNull(s.Legacy.Final);
            Assert.True(s.Legacy.Final.WentUnder);
            Assert.Equal(0.5, s.Legacy.Final.Factor, 9);
        }

        [Fact]
        public void TheFinalYearIsJudgedOnceAndYouCanPlayOn()
        {
            var s = Game(endYear: 1970, cash: 50_000_000);
            Simulation.AdvanceMonths(D, s, 13);
            Assert.True(s.Finished);
            Assert.False(s.GameOver);
            Assert.NotNull(s.Legacy.Final);
            Assert.False(string.IsNullOrEmpty(s.Legacy.Final.Title));
            int judged = s.News.Count(n => n.Text.Contains("is over"));
            Simulation.AdvanceMonths(D, s, 3);
            Assert.Equal(judged, s.News.Count(n => n.Text.Contains("is over")));
        }

        [Fact]
        public void TheScoreGrowsWithAchievementsAndDifficulty()
        {
            var s = Game();
            double plain = Legacy.Score(D, s).Subtotal;
            s.Legacy.PeakShare["embedded"] = 0.4;
            s.Legacy.FirstToNode.Add("n8um");
            s.Legacy.PeakYearRevenueReal = 50_000_000;
            var better = Legacy.Score(D, s);
            Assert.True(better.Subtotal > plain + 40 + 40);
            s.Difficulty = Difficulty.Hard;
            Assert.True(Legacy.Score(D, s).Total > better.Total);
            Assert.Equal("Garage start-up", Legacy.TitleFor(0));
            Assert.Equal("Silicon legend", Legacy.TitleFor(5000));
        }

        [Fact]
        public void BeingFirstToAProcessIsNoticed()
        {
            var s = Game(cash: 50_000_000);
            foreach (var r in s.Rivals) r.NodesReady.Remove("n8um");
            s.NodesReady.Add("n8um");
            Simulation.AdvanceMonths(D, s, 1);
            Assert.Contains("n8um", s.Legacy.FirstToNode);
        }

        [Fact]
        public void TheTutorialTicksOffStepsInOrder()
        {
            var s = Game(tutorial: true, cash: 50_000_000);
            Assert.Equal(Tutorial.Steps[0], Tutorial.Current(s));
            var c = DesignLab.PlanForSegment(D, s, "n10um", Metric.Control, "First");
            Assert.NotNull(c);
            Assert.Null(DesignOps.StartDesign(D, s, c, s.DesignTeams[0].Id));
            Tutorial.Update(D, s);
            Assert.Equal(1, s.TutorialStep);
            Assert.Null(FabOps.Build(D, s, "Fab 1", "n10um", "us_ca", 1000));
            Tutorial.Update(D, s);
            Assert.Equal(2, s.TutorialStep);
            Tutorial.Skip(s);
            Assert.Null(Tutorial.Current(s));
        }

        [Fact]
        public void ScenariosTakeADifficulty()
        {
            var sc = D.Scenarios.First(x => x.TakeOver == null);
            var hard = Scenarios.Start(D, sc, "Test", 1, 0, Difficulty.Hard);
            var normal = Scenarios.Start(D, sc, "Test", 1, 0);
            Assert.Equal(Difficulty.Hard, hard.Difficulty);
            Assert.True(hard.Cash < normal.Cash);
        }
    }
}
