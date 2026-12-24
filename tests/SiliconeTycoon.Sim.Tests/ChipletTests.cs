using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    /// <summary>Phase 19: chiplets (linked compute dies in one package) and the design house growing multi-block chips.</summary>
    public class ChipletTests
    {
        static GameData D => TestData.Load();

        static ChipDesign Chip(GameState s, string name, string nodeId, string packageId, params string[] blocks)
        {
            var c = new ChipDesign { Name = name, NodeId = nodeId, PackageId = packageId, Cooling = ChipCooling.Fan, PowerGating = true };
            int i = 1;
            foreach (var b in blocks) c.Blocks.Add(new PlacedBlock { Id = "b" + i++, BlockId = b });
            DesignLab.AutoPlace(D, c);
            return c;
        }

        static ChipDesign Release(GameState s, ChipDesign c)
        {
            c.Id = s.NewId("chip");
            c.Stats = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            Assert.True(c.Stats.Valid, $"{c.Name}: {c.Stats.FirstError}");
            c.Stage = DesignStage.Released;
            c.ReleasedTick = s.Tick;
            s.Designs.Add(c);
            return c;
        }

        // a compute chiplet: cores, cache and a link, a small I/O ring for its supply and test pads
        static ChipDesign Ccd(GameState s, string link = "d2d") => Release(s, Chip(s, "CCD", "n5nm", "chiplet", "core_octa", "cache32m", link, "io500"));

        [Fact]
        public void ALinkedComputeDieAddsItsCores()
        {
            var s = TestData.NewGame(year: 2021);
            var ccd = Ccd(s);
            var host = Chip(s, "IOD", "n7nm", "chiplet", "core_octa", "cache32m", "memif_ddr5", "d2d", "io2000");
            var alone = DesignLab.Analyze(D, s, host, ignoreNodeReady: true);
            host.Companions.Add(ccd.Id);
            var paired = DesignLab.Analyze(D, s, host, ignoreNodeReady: true);
            Assert.True(paired.Valid, paired.FirstError);
            Assert.Equal(1, paired.ChipletDies);
            Assert.True(paired.ChipletIpc > 0.8 * ccd.Stats.IpcSum * ccd.Stats.ClockMHz / paired.ClockMHz);
            Assert.True(paired.Compute > 1.3 * alone.Compute, $"{paired.Compute:0} against {alone.Compute:0}");
            Assert.True(paired.PowerW > alone.PowerW);
        }

        [Fact]
        public void WithoutALinkTheCompanionsCoresSitIdle()
        {
            var s = TestData.NewGame(year: 2021);
            var ccd = Ccd(s);
            var host = Chip(s, "IOD", "n7nm", "chiplet", "core_octa", "cache32m", "memif_ddr5", "io2000");   // no link on the host
            var alone = DesignLab.Analyze(D, s, host, ignoreNodeReady: true);
            host.Companions.Add(ccd.Id);
            var paired = DesignLab.Analyze(D, s, host, ignoreNodeReady: true);
            Assert.Equal(0, paired.ChipletDies);
            Assert.Contains(paired.Warnings, w => w.Contains("sit idle"));
            Assert.True(paired.Compute < 1.3 * alone.Compute);   // only the cache die's memory helps
        }

        [Fact]
        public void ShorterLinksKeepMoreOfTheChiplet()
        {
            Assert.True(DesignLab.LinkEfficiency(D.Package("cowos")) > DesignLab.LinkEfficiency(D.Package("chiplet")));
            Assert.True(DesignLab.LinkEfficiency(D.Package("chiplet")) < 1);
        }

        [Fact]
        public void ChipletsGoPastTheReticle()
        {
            var s = TestData.NewGame(year: 2024);
            var gpu = Release(s, Chip(s, "GCD", "n5nm", "cowos", "npu2", "d2d_ucie", "io500"));
            Assert.True(gpu.DieAreaMm2 > 0.3 * DesignLab.ReticleWMm * DesignLab.ReticleHMm, $"{gpu.DieAreaMm2:0} mm²");
            var host = Chip(s, "Host", "n5nm", "cowos", "npu2", "memif_hbm", "d2d_ucie", "io4000");
            host.Companions.Add(gpu.Id);
            var gpu2 = Release(s, Chip(s, "GCD2", "n5nm", "cowos", "npu2", "d2d_ucie", "io500"));
            host.Companions.Add(gpu2.Id);
            var st = DesignLab.Analyze(D, s, host, ignoreNodeReady: true);
            Assert.DoesNotContain(st.Errors, e => e.Contains("exposure"));
            Assert.True(st.FootprintMm2 > DesignLab.ReticleWMm * DesignLab.ReticleHMm, $"{st.FootprintMm2:0} mm² of silicon");
            Assert.Equal(2, st.ChipletDies);
            Assert.True(st.Graphics > 2.5 * st.GraphicsRaw * st.ClockMHz * 0.9);
        }

        [Fact]
        public void AChipletCardChipCountsAsHavingGraphics()
        {
            var s = TestData.NewGame(year: 2024);
            var gcd = Release(s, Chip(s, "GCD", "n5nm", "chiplet", "gfx_rt2", "d2d_ucie", "io500"));
            var host = Chip(s, "MCD", "n7nm", "chiplet", "memif_gddr", "d2d_ucie", "io1000");
            host.Companions.Add(gcd.Id);
            host = Release(s, host);
            var seg = D.Segment("cards");
            var card = Cards.Standard(D, s, host, Binning.BinsFor(host)[0].Name, seg);
            Assert.DoesNotContain(Cards.Analyze(D, s, card, host, seg).Errors, e => e.Contains("no graphics unit"));
        }

        [Fact]
        public void TheDesignHouseGrowsBigChipsInTheModernEra()
        {
            var s = TestData.NewGame(year: 2025);
            var ai = DesignLab.PlanForSpec(D, s, "n2nm", ChipSpec.ForSegment(D.Segment("ai"), s.YearF), "ai", out string why, ignoreNodeReady: true);
            Assert.True(ai != null, why);
            int units = ai.Blocks.Count(p => D.Block(p.BlockId).Kind == BlockKind.Graphics);
            Assert.True(units > 1, $"{units} graphics blocks");
            var st = DesignLab.Analyze(D, s, ai, ignoreNodeReady: true);
            Assert.True(st.Valid, st.FirstError);
            Assert.True(ai.DieW <= DesignLab.ReticleWMm + 1e-6 && ai.DieH <= DesignLab.ReticleHMm + 1e-6);
            Assert.True(st.PowerW <= D.Segment("ai").PowerAt(s.YearF) + 1e-6);
        }

        [Fact]
        public void TheDesignHouseDoesntGrowOldChips()
        {
            var s = TestData.NewGame(year: 1995);
            var pc = DesignLab.PlanForSpec(D, s, "n0_35um", ChipSpec.ForSegment(D.Segment("pc"), s.YearF), "pc", out string why, ignoreNodeReady: true);
            Assert.True(pc != null, why);
            Assert.Equal(1, pc.Blocks.Count(p => D.Block(p.BlockId).Kind == BlockKind.Core));
        }

        [Fact]
        public void APhoneChipStaysInsideItsPowerBudgetWhenGrown()
        {
            var s = TestData.NewGame(year: 2020);
            var c = DesignLab.PlanForSpec(D, s, "n7nm", ChipSpec.ForSegment(D.Segment("mobile"), s.YearF), "phone", out string why, ignoreNodeReady: true);
            Assert.True(c != null, why);
            Assert.True(DesignLab.Analyze(D, s, c, ignoreNodeReady: true).PowerW <= 5 + 1e-6);
        }
    }
}
