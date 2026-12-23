using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    public class PackagingTests
    {
        static GameData D => TestData.Load();

        static ChipDesign Release(GameState s, ChipDesign c, bool ignoreNode = true)
        {
            c.Id = s.NewId("chip");
            c.Stats = DesignLab.Analyze(D, s, c, ignoreNodeReady: ignoreNode);
            Assert.True(c.Stats.Valid, c.Stats.FirstError);
            c.Stage = DesignStage.Released;
            c.ReleasedTick = s.Tick;
            s.Designs.Add(c);
            return c;
        }

        static ChipDesign PlanPc(GameState s, string node = "n0_35um")
        {
            var c = DesignLab.PlanForSpec(D, s, node, ChipSpec.ForSegment(D.Segment("pc"), s.YearF), "P-" + s.NextId, out string why, ignoreNodeReady: true);
            Assert.True(c != null, why);
            return c;
        }

        [Fact]
        public void PackagesSpanTheEras()
        {
            foreach (var fam in new[] { "DIP", "PLCC", "QFP", "PGA", "SOJ", "TSOP", "BGA", "MCM" })
                Assert.Contains(D.Packages, p => p.Family == fam);
            Assert.Contains(D.Packages, p => p.FlipChip);
            Assert.Contains(D.Packages, p => p.MaxDies > 1 && !p.Stacked);
            Assert.Contains(D.Packages, p => p.MaxDies > 1 && p.Stacked);
            Assert.All(D.Packages, p => Assert.True(p.TjMaxC > DesignLab.BoxTempC));
        }

        [Fact]
        public void OldChipsAreUnchanged()
        {
            var s = TestData.NewGame(year: 1976);
            var c = DesignLab.Starter(D, "T", "n6um", "dip40c", "core8", "rom512", "memif", "io40");
            var st = DesignLab.Analyze(D, s, c);
            Assert.True(st.Valid, st.FirstError);
            Assert.Equal(2, st.SupplyPins);
            Assert.Equal(st.ClockMHz, st.BusMHz, 9);
            Assert.Equal(D.Package("dip40c").MaxPowerW, st.PowerLimitW, 9);
            Assert.Equal(st.DiePowerW, st.PowerW, 9);
        }

        [Fact]
        public void CoolingRaisesWhatThePackageSheds()
        {
            var s = TestData.NewGame(year: 1980);
            var c = DesignLab.Starter(D, "T", "n3um", "dip40p", "core8", "rom512", "memif", "io40");
            var bare = DesignLab.Analyze(D, s, c);
            c.Cooling = ChipCooling.Heatsink;
            var sink = DesignLab.Analyze(D, s, c);
            Assert.Equal(bare.PowerLimitW * DesignLab.CoolingFactor(ChipCooling.Heatsink), sink.PowerLimitW, 9);
            Assert.True(sink.JunctionC < bare.JunctionC);
            Assert.True(sink.HeatLimit > bare.HeatLimit);
            Assert.True(sink.CostPerGoodDie > bare.CostPerGoodDie);
            c.Cooling = ChipCooling.Fan;
            Assert.Contains(DesignLab.Analyze(D, s, c).Notes, n => n.Severity == 2 && n.Text.Contains("1989"));
        }

        [Fact]
        public void HungryChipsNeedPowerPins()
        {
            var s = TestData.NewGame(year: 1995);
            var c = PlanPc(s);
            var st = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            Assert.True(st.Valid, st.FirstError);
            double amps = st.PowerW / D.Node(c.NodeId).Voltage;
            Assert.Equal(2 * Math.Max(1, (int)Math.Ceiling(amps / D.Package(c.PackageId).AmpsPerPin)), st.SupplyPins);
            Assert.True(st.SupplyPins > 2, $"{st.PowerW:0.#} W at {D.Node(c.NodeId).Voltage} V");
            Assert.True(st.PinsNeeded <= D.Package(c.PackageId).Pins);
        }

        [Fact]
        public void PackageLeadsLimitTheBus()
        {
            var s = TestData.NewGame(year: 1995);
            var c = PlanPc(s);
            var st = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            var pkg = D.Package(c.PackageId);
            Assert.True(pkg.MaxBusMHz > 0);
            Assert.Equal(Math.Min(st.ClockMHz, pkg.MaxBusMHz), st.BusMHz, 9);
            if (st.ClockMHz > pkg.MaxBusMHz) Assert.Contains(st.Notes, n => n.Text.Contains("the bus"));
        }

        [Fact]
        public void FlipChipLetsTheIoSitAnywhere()
        {
            var s = TestData.NewGame(year: 1995);
            var c = DesignLab.Starter(D, "F", "n0_35um", "pga387", "core32c", "memif_32", "io196");
            var io = c.Blocks.First(p => D.Block(p.BlockId).Kind == BlockKind.Io);
            DesignLab.Analyze(D, s, c, ignoreNodeReady: true);   // lays the blocks out
            io.X = Math.Max(0.01, (c.DieW - io.W) / 2);
            io.Y = Math.Max(0.01, (c.DieH - io.H) / 2);
            Assert.Contains(DesignLab.Analyze(D, s, c, ignoreNodeReady: true).Notes, n => n.Text.Contains("must touch the die edge"));
            c.PackageId = "fcbga479";
            Assert.DoesNotContain(DesignLab.Analyze(D, s, c, ignoreNodeReady: true).Notes, n => n.Text.Contains("must touch the die edge") || n.Text.Contains("Pad-limited"));
        }

        static (GameState s, ChipDesign cpu, ChipDesign cache) Module()
        {
            var s = TestData.NewGame(year: 1995, cash: 100_000_000);
            var cacheDie = DesignLab.Starter(D, "C-64", "n0_35um", "pga168", "cache64k", "io24");
            cacheDie.TargetClockMHz = 66;
            var cache = Release(s, cacheDie);
            var cpu = PlanPc(s);
            cpu.PackageId = "mcm387";
            cpu.Cooling = ChipCooling.Fan;
            return (s, cpu, cache);
        }

        [Fact]
        public void AMultiChipModuleAddsTheCacheDie()
        {
            var (s, cpu, cache) = Module();
            var alone = DesignLab.Analyze(D, s, cpu, ignoreNodeReady: true);
            cpu.Companions.Add(cache.Id);
            var module = DesignLab.Analyze(D, s, cpu, ignoreNodeReady: true);
            Assert.True(module.Valid, module.FirstError);
            Assert.Equal(alone.RamBytes + cache.Stats.RamBytes, module.RamBytes);
            Assert.True(module.Compute > alone.Compute);
            Assert.True(module.CostPerGoodDie > alone.CostPerGoodDie);
            Assert.Equal(alone.DiePowerW + cache.Stats.PowerW, module.PowerW, 6);
            Assert.Equal(cpu.DieAreaMm2 + cache.DieAreaMm2, module.FootprintMm2, 6);

            cpu.PackageId = "pga387";
            Assert.Contains(DesignLab.Analyze(D, s, cpu, ignoreNodeReady: true).Notes, n => n.Severity == 2 && n.Text.Contains("holds 1 die"));
        }

        [Fact]
        public void ModulesUseCompanionDiesFromStock()
        {
            var (s, cpu, cache) = Module();
            cpu.Companions.Add(cache.Id);
            Release(s, cpu);
            Market.AddStock(s, cache.Id, "Standard", 100);
            Market.Assemble(s, cpu.Id, "Standard", 150);
            Assert.Equal(100, Market.Stock(s, cpu.Id, "Standard"), 6);
            Assert.Equal(0, Market.Stock(s, cache.Id, "Standard"), 6);
            Assert.Equal(50, s.DieBank.Single().Units, 6);

            Market.AddStock(s, cache.Id, "Standard", 30);
            Simulation.AdvanceMonths(D, s, 1);
            Assert.Equal(130, Market.Stock(s, cpu.Id, "Standard"), 6);
            Assert.Equal(20, s.DieBank.Sum(x => x.Units), 6);
        }

        [Fact]
        public void AStackedPackageDoublesAMemoryPart()
        {
            var s = TestData.NewGame(year: 1998);
            ChipDesign Dram()
            {
                var c = DesignLab.PlanForSpec(D, s, "n0_35um", ChipSpec.ForSegment(D.Segment("dram16m"), s.YearF), "D-" + s.NextId, out string why, ignoreNodeReady: true);
                Assert.True(c != null, why);
                return c;
            }
            var lower = Release(s, Dram());
            var upper = Dram();
            upper.PackageId = "stsop32";
            upper.Companions.Add(lower.Id);
            var st = DesignLab.Analyze(D, s, upper, ignoreNodeReady: true);
            Assert.True(st.Valid, st.FirstError);
            Assert.Equal(2 * lower.Stats.DramKbits, st.DramKbits, 6);
            Assert.Equal(Math.Max(upper.DieAreaMm2, lower.DieAreaMm2), st.FootprintMm2, 6);
        }
    }
}
