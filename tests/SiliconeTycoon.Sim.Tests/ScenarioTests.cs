using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    public class ScenarioTests
    {
        static GameData D => TestData.Load();

        [Fact]
        public void ScenariosLoad()
        {
            Assert.True(D.Scenarios.Count >= 5);
            Assert.Contains(D.Scenarios, x => x.TakeOver != null);
            Assert.Contains(D.Scenarios, x => x.StartType == StartType.Foundry);
            Assert.All(D.Scenarios, x => Assert.NotEmpty(x.Goals));
        }

        public static IEnumerable<object[]> AllScenarios() => TestData.Load().Scenarios.Select(x => new object[] { x.Id });

        [Theory]
        [MemberData(nameof(AllScenarios))]
        public void EveryScenarioStartsAndRuns(string id)
        {
            var sc = D.Scenarios.Single(x => x.Id == id);
            var s = Scenarios.Start(D, sc, "Test Co", 1, 0);
            Assert.Equal(sc.Year, s.Year);
            Assert.Same(sc, s.Scenario);
            if (sc.TakeOver != null)
            {
                Assert.Null(Rivals.Get(s, sc.TakeOver));
                Assert.Equal(D.Rival(sc.TakeOver).Name, s.CompanyName);
                Assert.NotEmpty(s.Designs);
            }
            else
            {
                Assert.Equal(sc.StartType, s.StartType);
                Assert.Equal(sc.Fabs.Count, s.Fabs.Count(f => !f.External));
                Assert.Equal(sc.Chips.Count, s.Designs.Count(c => c.Stage == DesignStage.Released));
            }
            Assert.Contains(s.Rivals, r => r.Products.Count > 0);   // the world isn't empty
            Simulation.AdvanceMonths(D, s, 6);
            Assert.False(s.GameOver, s.EndText);
            foreach (var g in sc.Goals) Assert.NotNull(Scenarios.Progress(D, s, g).Text);
        }

        [Fact]
        public void TakingOverARivalInheritsItsBusiness()
        {
            var s = Simulation.NewGame(D, new NewGameOptions { Seed = 3, EventRate = 0, StartYear = 1984, StartingCash = 10_000_000, StartAdjustments = false, SeedWorld = true, TakeOverRivalId = "cascade" });
            Assert.Null(Rivals.Get(s, "cascade"));
            Assert.Contains("cascade", s.RemovedRivals);
            Assert.Equal("Cascade Memories", s.CompanyName);
            Assert.NotEmpty(s.Designs);
            Assert.All(s.Designs, c => Assert.Equal(DesignStage.Released, c.Stage));
            Assert.Contains(s.Fabs, f => f.Producing && f.PlannedStarts > 0);
            Assert.DoesNotContain(s.Contracts, k => k.SupplierId == "cascade");
            Assert.True(s.Inventory.Sum(x => x.Units) > 0);
            Simulation.AdvanceMonths(D, s, 3);
            Assert.Null(Rivals.Get(s, "cascade"));   // it doesn't come back
        }

        [Fact]
        public void TakingOverMeridianClosesItsWaferService()
        {
            var s = Simulation.NewGame(D, new NewGameOptions { Seed = 3, EventRate = 0, StartYear = 1980, StartingCash = 10_000_000, StartAdjustments = false, SeedWorld = true, TakeOverRivalId = "meridian" });
            Assert.DoesNotContain(Foundry.OpenFoundries(D, s), f => f.RivalId == "meridian");
        }

        [Fact]
        public void ASeededWorldHasRivalChipsOnSale()
        {
            var s = Simulation.NewGame(D, new NewGameOptions { Seed = 1, EventRate = 0, StartYear = 1985, SeedWorld = true });
            foreach (var r in s.Rivals)
            {
                var def = D.Rival(r.Id);
                if (def.Segments.Any(id => D.Segment(id).Active(s.YearF)))
                    Assert.True(r.Products.Count > 0, $"{r.Name} has nothing on sale");
            }
            var plain = Simulation.NewGame(D, new NewGameOptions { Seed = 1, EventRate = 0, StartYear = 1985 });
            Assert.All(plain.Rivals, r => Assert.Empty(r.Products));   // without seeding, nothing changes
        }

        static ScenarioDef Tiny(params ScenarioGoal[] goals) => new ScenarioDef
        {
            Id = "tiny", Name = "Tiny", Text = "A test.", Year = 1980, EndYear = 1980, Cash = 20_000_000, Engineers = 6, Goals = goals.ToList(),
        };

        [Fact]
        public void GoalsAreJudgedAtTheEndOfTheLastYear()
        {
            var win = Scenarios.Start(D, Tiny(new ScenarioGoal { Kind = GoalKind.Survive }, new ScenarioGoal { Kind = GoalKind.Cash, Value = 1 }), "A", 1, 0);
            Simulation.AdvanceMonths(D, win, 11);
            Assert.Null(win.ScenarioResult);
            Simulation.AdvanceMonths(D, win, 1);
            Assert.Equal("won", win.ScenarioResult);

            var lose = Scenarios.Start(D, Tiny(new ScenarioGoal { Kind = GoalKind.Revenue, Value = 1e12 }), "B", 1, 0);
            Simulation.AdvanceMonths(D, lose, 12);
            Assert.Equal("lost", lose.ScenarioResult);
            Assert.Contains(lose.News, n => n.Kind == NewsKinds.Scenario && n.Text.Contains("not this time"));
            Simulation.AdvanceMonths(D, lose, 2);   // play on
            Assert.False(lose.GameOver);
        }

        [Fact]
        public void ScenariosSurviveSaveAndLoad()
        {
            var sc = D.Scenarios.First(x => x.TakeOver == null);
            var s = Scenarios.Start(D, sc, "Test Co", 1, 0);
            var loaded = SaveGame.Deserialize(SaveGame.Serialize(s));
            Assert.Equal(sc.Id, loaded.Scenario.Id);
            Assert.Equal(sc.Goals.Count, loaded.Scenario.Goals.Count);
            Simulation.AdvanceMonths(D, loaded, 1);
        }
    }
}
