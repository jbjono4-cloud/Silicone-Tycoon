using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    /// <summary>Phase 18: leakage power, its temperature feedback, power gating and the end of Dennard scaling.</summary>
    public class LeakageTests
    {
        static GameData D => TestData.Load();

        static ChipDesign Chip(string nodeId, string packageId, ChipCooling cooling, params string[] blocks)
        {
            var c = new ChipDesign { Name = "Leaky", NodeId = nodeId, PackageId = packageId, Cooling = cooling };
            int i = 1;
            foreach (var b in blocks) c.Blocks.Add(new PlacedBlock { Id = "b" + i++, BlockId = b });
            DesignLab.AutoPlace(D, c);
            return c;
        }

        static DesignStats Analyze(GameState s, ChipDesign c) => DesignLab.Analyze(D, s, c, ignoreNodeReady: true);

        [Fact]
        public void OldNodesDontLeak()
        {
            Assert.All(D.Nodes.Where(n => n.Year < 1997), n => Assert.Equal(0, n.LeakageNw));
            var s = TestData.NewGame(year: 1990);
            var st = Analyze(s, Chip("n1um", "pga168", ChipCooling.None, "core32c", "memif_32", "io196"));
            Assert.Equal(0, st.LeakageW);
            Assert.Equal(st.DynamicW, st.DiePowerW, 9);
        }

        [Fact]
        public void LeakagePeaksAt90nmThenHighKAndFinFetCutIt()
        {
            double Leak(string id) => D.Node(id).LeakageNw;
            Assert.True(Leak("n90nm") > Leak("n130nm"));
            Assert.True(Leak("n45nm") < Leak("n65nm") / 2, "high-k metal gate");
            Assert.True(Leak("n22nm") < Leak("n32nm") / 2, "FinFET");
        }

        [Fact]
        public void HotterSiliconLeaksMore()
        {
            var s = TestData.NewGame(year: 2005);
            var hot = Analyze(s, Chip("n90nm", "lga775", ChipCooling.Heatsink, "core_ooo2", "cache256k", "memif_ddr", "io1000"));
            var cool = Analyze(s, Chip("n90nm", "lga775", ChipCooling.Tower, "core_ooo2", "cache256k", "memif_ddr", "io1000"));
            Assert.True(hot.LeakageW > 0);
            Assert.True(hot.JunctionC > cool.JunctionC);
            Assert.True(hot.LeakageW > cool.LeakageW, $"{hot.LeakageW:0.00} W at {hot.JunctionC:0} °C against {cool.LeakageW:0.00} W at {cool.JunctionC:0} °C");
        }

        [Fact]
        public void LeakageDoesntFallWithTheClock()
        {
            var s = TestData.NewGame(year: 2005);
            var c = Chip("n90nm", "lga775", ChipCooling.Fan, "core_ooo2", "cache256k", "memif_ddr", "io1000");
            var fast = Analyze(s, c);
            c.TargetClockMHz = Math.Round(fast.ClockMHz / 2, 2);
            var slow = Analyze(s, c);
            Assert.Equal(fast.DynamicW / 2, slow.DynamicW, 3);
            Assert.True(slow.LeakageW > 0.5 * fast.LeakageW, "only the cooler die leaks a little less");
            Assert.True(slow.PowerW > fast.PowerW / 2);
        }

        [Fact]
        public void ClockForPowerHitsTheBudget()
        {
            var s = TestData.NewGame(year: 2005);
            var c = Chip("n90nm", "lga775", ChipCooling.Fan, "core_ooo2", "cache2m", "memif_ddr", "io1000");
            var st = Analyze(s, c);
            double budget = st.PowerW * 0.6;
            c.TargetClockMHz = Math.Floor(DesignLab.ClockForPower(st, budget) * 100) / 100;
            Assert.True(c.TargetClockMHz > 0);
            Assert.True(Analyze(s, c).PowerW <= budget + 1e-6);
        }

        [Fact]
        public void PowerGatingCutsLeakageForMoreDesignWork()
        {
            var s = TestData.NewGame(year: 2010);
            var c = Chip("n32nm", "lga775", ChipCooling.Fan, "core_quad", "cache8m", "memif_ddr3", "io1000");
            var plain = Analyze(s, c);
            double plainMonths = DesignOps.EngineerMonths(c, plain, s.YearF);
            c.PowerGating = true;
            var gated = Analyze(s, c);
            Assert.True(gated.LeakageW < plain.LeakageW);
            Assert.True(DesignOps.EngineerMonths(c, gated, s.YearF) > plainMonths);

            var early = TestData.NewGame(year: 2005);
            Assert.Contains(DesignLab.Analyze(D, early, c, ignoreNodeReady: true).Errors, e => e.Contains("Power gating arrives"));
        }

        [Fact]
        public void TheDesignHouseGatesPowerWhenItCan()
        {
            var s = TestData.NewGame(year: 2012);
            var c = DesignLab.PlanForSpec(D, s, "n22nm", ChipSpec.ForSegment(D.Segment("pc"), s.YearF), "pc", out string why, ignoreNodeReady: true);
            Assert.True(c != null, why);
            Assert.True(c.PowerGating);
        }

        [Fact]
        public void ALeakyDieInASmallPackageRunsAway()
        {
            var s = TestData.NewGame(year: 2005);
            var c = Chip("n90nm", "pga168", ChipCooling.None, "core_ooo2", "cache2m", "memif_ddr", "io196");   // 8 W bare
            c.TargetClockMHz = 1;   // switching power out of the picture: leakage alone
            var st = Analyze(s, c);
            Assert.True(st.ThermalRunaway, $"{st.LeakageW:0.0} W leakage, {st.JunctionC:0} °C");
            Assert.Contains(st.Errors, e => e.Contains("runaway"));
        }

        [Fact]
        public void ASlowerBinStillLeaks()
        {
            var s = TestData.NewGame(year: 2005);
            var c = Chip("n90nm", "lga775", ChipCooling.Fan, "core_ooo2", "cache256k", "memif_ddr", "io1000");
            c.Stats = Analyze(s, c);
            c.Bins.Clear();
            c.Bins.Add(new BinDef { Name = "Fast", MinClockMHz = c.Stats.ClockMHz });
            c.Bins.Add(new BinDef { Name = "Slow", MinClockMHz = Math.Round(c.Stats.ClockMHz / 2, 2) });
            double slow = Market.Power(c, "Slow");
            double fast = Market.Power(c, "Fast");
            Assert.True(slow > fast / 2);
            Assert.True(slow >= c.Stats.LeakageW);
        }
    }
}
