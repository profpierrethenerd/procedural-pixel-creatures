// Procedural Pixel Creatures - engine independent test suite (runs in the console harness and inside
// Godot via --self-test). Everything here is deterministic.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using PixelCreatures.Core;
using PixelCreatures.Core.Anatomy;
using PixelCreatures.Core.Content;
using PixelCreatures.Core.Genetics;
using PixelCreatures.Core.Motion;
using PixelCreatures.Core.Rendering;
using PixelCreatures.Core.Serialization;

namespace PixelCreatures.Tests
{
    public static class CoreTests
    {
        public static void RunAll(TestRunner r, CreatureRegistry registry, int seedsPerFamily = 100)
        {
            ContentBootstrap.EnsureLoaded(registry);
            var factory = new CreatureFactory(registry);
            r.Run("math.deterministic_kernels", ctx => DeterministicMath(ctx));
            r.Run("random.golden_sequences", ctx => RandomGolden(ctx));
            r.Run("genome.sampling_is_deterministic", ctx => SamplingDeterminism(ctx, registry));
            r.Run("genome.streams_are_independent", ctx => StreamIndependence(ctx, registry, factory));
            r.Run("genome.quantized_json_roundtrip", ctx => JsonRoundTrip(ctx, registry));
            r.Run("serializer.rejects_invalid_input", ctx => SerializerValidation(ctx, registry));
            r.Run("serializer.migration_chain", ctx => MigrationChain(ctx, registry));
            r.Run("genetics.mutation_deterministic_and_locked", ctx => MutationTests(ctx, registry));
            r.Run("genetics.crossover_and_compatibility", ctx => CrossoverTests(ctx, registry));
            r.Run("genetics.regenerate_respects_locks", ctx => RegenerateTests(ctx, registry));
            r.Run("genetics.set_all_gene_percent", ctx => SetAllGenePercentTests(ctx, registry));
            r.Run("genetics.locks_round_trip_through_presets", ctx => LockPersistenceTests(ctx, registry));
            r.Run($"anatomy.valid_for_{seedsPerFamily}_seeds_per_family", ctx => AnatomyValidity(ctx, registry, factory, seedsPerFamily));
            r.Run("render.deterministic_and_golden", ctx => RenderDeterminism(ctx, registry, factory));
            r.Run("motion.framerate_independent", ctx => MotionFramerateIndependence(ctx, registry, factory));
            r.Run("motion.planted_feet_do_not_slide", ctx => FootSliding(ctx, registry, factory));
            r.Run("motion.states_and_directions_stay_in_canvas", ctx => CanvasSafety(ctx, registry, factory));
            r.Run("motion.turning_in_place_reorients_body", ctx => TurnInPlace(ctx, registry, factory));
            r.Run("anatomy.extreme_genes_build_move_and_render", ctx => ExtremeGenes(ctx, registry, factory));
            r.Run("motion.tuning_keys_are_declared_and_in_range", ctx => TuneKeyCoverage(ctx, registry, factory));
            r.Run("genome.archetype_sampling_golden", ctx => SamplingGolden(ctx, registry));
            r.Run("content.packs_round_trip_and_reject_nonsense", ctx => ContentPacks(ctx, registry));
            r.Run("motion.action_catalogue_and_availability", ctx => ActionCatalogue(ctx, registry, factory));
        }

        // ------------------------------------------------------------------ math & random

        private static void DeterministicMath(TestContext ctx)
        {
            // Bit exact reference values of the DMath kernels. They must be identical on every OS/CPU.
            ctx.Equal(0x3FEAED548F090CEEL, BitConverter.DoubleToInt64Bits(DMath.Sin(1.0)), "sin(1)");
            ctx.Equal(0x3FE14A280FB5068CL, BitConverter.DoubleToInt64Bits(DMath.Cos(1.0)), "cos(1)");
            // DMath.Exp(1) is one ulp above the correctly rounded value; determinism, not rounding, is what matters
            ctx.Equal(0x4005BF0A8B14576AL, BitConverter.DoubleToInt64Bits(DMath.Exp(1.0)), "exp(1)");
            ctx.Equal(0x3FE62E42FEFA39EFL, BitConverter.DoubleToInt64Bits(DMath.Log(2.0)), "log(2)");
            ctx.Equal(0x3FE921FB54442D18L, BitConverter.DoubleToInt64Bits(DMath.Atan2(1.0, 1.0)), "atan2(1,1)");
            double maxErr = 0;
            for (int i = -2000; i <= 2000; i++)
            {
                double x = i * 0.0137;
                maxErr = Math.Max(maxErr, Math.Abs(DMath.Sin(x) - Math.Sin(x)));
                maxErr = Math.Max(maxErr, Math.Abs(DMath.Cos(x) - Math.Cos(x)));
            }
            ctx.True(maxErr < 1e-15, $"sin/cos accuracy {maxErr}");
            ctx.Metric("maxTrigError", maxErr);
        }

        private static void RandomGolden(TestContext ctx)
        {
            var rng = new Rng(42);
            var seq = new uint[] { rng.NextUInt(), rng.NextUInt(), rng.NextUInt(), rng.NextUInt() };
            ctx.Note("pcg32(42): " + string.Join(",", seq));
            ctx.Equal(Golden.Pcg42[0], seq[0], "pcg32[0]");
            ctx.Equal(Golden.Pcg42[1], seq[1], "pcg32[1]");
            ctx.Equal(Golden.Pcg42[2], seq[2], "pcg32[2]");
            ctx.Equal(Golden.Pcg42[3], seq[3], "pcg32[3]");
            ctx.Equal(Golden.Fnv, StableHash.Fnv1a64("Procedural Pixel Creatures"), "fnv1a64");
            ctx.Equal(Golden.Derived, StableHash.Derive(123456789UL, "stream.anatomy"), "derive");
            // unbiased bounded ints stay in range
            var r2 = new Rng(7);
            for (int i = 0; i < 10000; i++)
            {
                int v = r2.NextInt(37);
                ctx.True(v >= 0 && v < 37, "NextInt range");
            }
        }

        // ------------------------------------------------------------------ genome

        private static void SamplingDeterminism(TestContext ctx, CreatureRegistry reg)
        {
            foreach (var f in reg.Families)
            {
                var a = GenomeFactory.Sample(f, 424242);
                var b = GenomeFactory.Sample(f, 424242);
                var c = GenomeFactory.Sample(f, 424243);
                ctx.True(a.ContentEquals(b), $"{f.Id}: same seed must give same genome");
                ctx.True(!a.ContentEquals(c), $"{f.Id}: different seed should differ");
                ctx.Equal(a.ContentHash, b.ContentHash, $"{f.Id}: content hash");
            }
        }

        private static void StreamIndependence(TestContext ctx, CreatureRegistry reg, CreatureFactory factory)
        {
            foreach (var f in reg.Families)
            {
                var g = GenomeFactory.Sample(f, 99);
                var colored = g.With("color.hue", (g.Get("color.hue") + 137) % 360).With("color.saturation", 1 - g.Get("color.saturation"));
                ctx.Equal(g.AnatomyKey, colored.AnatomyKey, $"{f.Id}: anatomy key must ignore colour genes");
                ctx.Equal(g.PatternKey, colored.PatternKey, $"{f.Id}: pattern key must ignore colour genes");
                ctx.True(g.ColorKey != colored.ColorKey, $"{f.Id}: colour key must change");
                var a1 = f.BuildAnatomy(g, reg);
                var a2 = f.BuildAnatomy(colored, reg);
                ctx.Equal(AnatomyHash(a1), AnatomyHash(a2), $"{f.Id}: anatomy geometry after colour change");
                var patterned = g.With("pattern.density", 1 - g.Get("pattern.density"));
                ctx.Equal(AnatomyHash(a1), AnatomyHash(f.BuildAnatomy(patterned, reg)), $"{f.Id}: anatomy after pattern change");
                var moved = g.With("motion.energy", 1 - g.Get("motion.energy"));
                ctx.Equal(g.AnatomyKey, moved.AnatomyKey, $"{f.Id}: anatomy key must ignore motion genes");
            }
        }

        public static ulong AnatomyHash(CreatureAnatomy a)
        {
            ulong h = 17;
            void D(double v) => h = StableHash.Combine(h, (ulong)BitConverter.DoubleToInt64Bits(v));
            foreach (var b in a.Skeleton.Bones)
            {
                h = StableHash.Combine(h, (ulong)(b.Parent + 7));
                D(b.RestOffset.X); D(b.RestOffset.Y); D(b.RestOffset.Z);
                D(b.RestRotation.X); D(b.RestRotation.Y); D(b.RestRotation.Z); D(b.RestRotation.W);
            }
            foreach (var p in a.Primitives)
            {
                h = StableHash.Combine(h, (ulong)p.Kind * 31 + (ulong)p.Material);
                D(p.LocalA.X); D(p.LocalA.Y); D(p.LocalA.Z); D(p.LocalB.X); D(p.LocalB.Y); D(p.LocalB.Z);
                D(p.RadiusA); D(p.RadiusB); D(p.Radii.X); D(p.Radii.Y); D(p.Radii.Z);
            }
            foreach (var fe in a.Features) { D(fe.LocalPosition.X); D(fe.LocalPosition.Y); D(fe.LocalPosition.Z); D(fe.Size); }
            return h;
        }

        private static void JsonRoundTrip(TestContext ctx, CreatureRegistry reg)
        {
            var ser = new GenomeSerializer(reg);
            foreach (var f in reg.Families)
            {
                for (ulong s = 1; s <= 20; s++)
                {
                    var g = GenomeFactory.Sample(f, s * 7919);
                    string json = ser.Serialize(g);
                    var res = ser.Deserialize(json);
                    ctx.True(res.Ok, $"{f.Id}/{s}: reload failed: {res.Describe()}");
                    ctx.True(res.Warnings.Count == 0, $"{f.Id}/{s}: unexpected warnings: {res.Describe()}");
                    ctx.True(res.Genome!.ContentEquals(g), $"{f.Id}/{s}: genome changed by save/load");
                    ctx.Equal(g.Name, res.Genome.Name, "name");
                    // second round trip is byte identical
                    ctx.Equal(json, ser.Serialize(res.Genome), $"{f.Id}/{s}: serializer output stable");
                }
            }
        }

        private static void SerializerValidation(TestContext ctx, CreatureRegistry reg)
        {
            var ser = new GenomeSerializer(reg);
            var f = reg.Families[0];
            var g = GenomeFactory.Sample(f, 5);
            string good = ser.Serialize(g);

            void ExpectError(string json, string contains, string what)
            {
                var r = ser.Deserialize(json);
                ctx.True(!r.Ok, $"{what}: must fail");
                ctx.True(r.Errors.Any(e => e.Contains(contains, StringComparison.OrdinalIgnoreCase)), $"{what}: error should mention '{contains}', got: {r.Describe()}");
            }

            JsonObject Mut(Action<JsonObject> change)
            {
                var o = (JsonObject)JsonNode.Parse(good)!;
                change(o);
                return o;
            }

            ExpectError("{ not json", "Invalid JSON", "broken json");
            ExpectError("[1,2]", "does not contain a JSON object", "array root");
            ExpectError(Mut(o => o["format"] = "something").ToJsonString(), "file format", "wrong format");
            ExpectError(Mut(o => o.Remove("formatVersion")).ToJsonString(), "formatVersion", "missing version");
            ExpectError(Mut(o => o["formatVersion"] = 99).ToJsonString(), "format version 99", "newer format");
            ExpectError(Mut(o => o["generatorVersion"] = 42).ToJsonString(), "generator version 42", "newer generator");
            ExpectError(Mut(o => o["family"] = "dragons-from-mars").ToJsonString(), "Unknown body-plan family", "unknown family");
            ExpectError(Mut(o => o["seeds"]!["color"] = "-5").ToJsonString(), "Seed 'color'", "negative seed");
            ExpectError(Mut(o => o["seeds"]!.AsObject().Remove("motion")).ToJsonString(), "Seed 'motion'", "missing seed");
            ExpectError(Mut(o => o["genes"]!["size"] = "big").ToJsonString(), "Expected a number", "string for float");
            ExpectError(Mut(o => o["genes"]!["pattern.dark"] = 3).ToJsonString(), "Boolean", "number for bool");

            // recoverable problems become warnings
            var w1 = ser.Deserialize(Mut(o => o["genes"]!["size"] = 5.0).ToJsonString());
            ctx.True(w1.Ok && w1.Warnings.Any(x => x.Contains("clamped")), "out of range clamps with warning: " + w1.Describe());
            ctx.Near(1.0, w1.Genome!.Get("size"), 1e-9, "clamped size");
            var w2 = ser.Deserialize(Mut(o => o["genes"]!.AsObject().Remove("mass")).ToJsonString());
            ctx.True(w2.Ok && w2.Warnings.Any(x => x.Contains("'mass'")), "missing gene defaults with warning");
            var w3 = ser.Deserialize(Mut(o => o["genes"]!["legacy.thing"] = 1).ToJsonString());
            ctx.True(w3.Ok && w3.Warnings.Any(x => x.Contains("legacy.thing")), "unknown gene ignored with warning");
            var w4 = ser.Deserialize(Mut(o => o["genes"]!["color.scheme"] = "neon").ToJsonString());
            ctx.True(w4.Ok && w4.Warnings.Any(x => x.Contains("neon")), "unknown option falls back with warning");
        }

        private sealed class TestMigrationV0 : IGenomeMigration
        {
            public int FromVersion => 0;
            public string Description => "Test migration: 'traits' -> 'genes', 'species' -> 'family'";
            public void Apply(JsonObject root)
            {
                if (root["traits"] is JsonNode t) { root.Remove("traits"); root["genes"] = t; }
                if (root["species"] is JsonNode s) { root.Remove("species"); root["family"] = s; }
            }
        }

        private static void MigrationChain(TestContext ctx, CreatureRegistry reg)
        {
            var ser = new GenomeSerializer(reg);
            var f = reg.Families[0];
            var g = GenomeFactory.Sample(f, 77);
            var o = (JsonObject)JsonNode.Parse(ser.Serialize(g))!;
            // build a synthetic legacy (format 0) file
            o["formatVersion"] = 0;
            var genes = o["genes"]!;
            o.Remove("genes");
            o["traits"] = genes;
            var fam = o["family"]!;
            o.Remove("family");
            o["species"] = fam;
            string legacy = o.ToJsonString();
            var noMigration = ser.Deserialize(legacy);
            ctx.True(!noMigration.Ok && noMigration.Errors.Any(e => e.Contains("No migration")), "missing migration must be an explicit error");
            ser.RegisterMigration(new TestMigrationV0());
            var migrated = ser.Deserialize(legacy);
            ctx.True(migrated.Ok, "migrated load: " + migrated.Describe());
            ctx.True(migrated.Migrations.Count == 1, "one migration step recorded");
            ctx.True(migrated.Genome!.ContentEquals(g), "migration preserves the creature");
            // gene alias (renamed gene)
            var ser2 = new GenomeSerializer(reg);
            ser2.RegisterGeneAlias(f.Id, "bodySize", "size");
            var o2 = (JsonObject)JsonNode.Parse(ser2.Serialize(g))!;
            var size = o2["genes"]!["size"]!.DeepClone();
            o2["genes"]!.AsObject().Remove("size");
            o2["genes"]!["bodySize"] = size;
            var aliased = ser2.Deserialize(o2.ToJsonString());
            ctx.True(aliased.Ok && aliased.Genome!.ContentEquals(g), "gene alias migration: " + aliased.Describe());
        }

        // ------------------------------------------------------------------ genetics

        private static void MutationTests(TestContext ctx, CreatureRegistry reg)
        {
            foreach (var f in reg.Families)
            {
                var parent = GenomeFactory.Sample(f, 1234);
                var settings = new MutationSettings { Strength = 0.5 };
                var a = GenomeOps.Mutate(parent, settings, 55);
                var b = GenomeOps.Mutate(parent, settings, 55);
                ctx.True(a.ContentEquals(b), $"{f.Id}: mutation deterministic");
                ctx.True(!a.ContentEquals(parent), $"{f.Id}: mutation changes something");
                var locks = new GeneLocks();
                locks.SetGroup("palette", true);
                locks.SetGene("size", true);
                var c = GenomeOps.Mutate(parent, new MutationSettings { Strength = 1.0 }, 56, locks);
                foreach (var def in f.Schema.Genes)
                {
                    if (def.Group == "palette" || def.Id == "size")
                        ctx.Equal(parent.Get(def.Id), c.Get(def.Id), $"{f.Id}: locked gene {def.Id}");
                }
                ctx.Equal(parent.ColorSeed, c.ColorSeed, $"{f.Id}: locked colour stream seed");
                var only = GenomeOps.Mutate(parent, new MutationSettings { Strength = 1.0, Anatomy = false, Pattern = false, Motion = false }, 57);
                ctx.Equal(parent.AnatomyKey, only.AnatomyKey, $"{f.Id}: colour-only mutation keeps anatomy");
                // strength 0 is identity for genes
                var zero = GenomeOps.Mutate(parent, new MutationSettings { Strength = 0 }, 58);
                ctx.True(zero.CopyValues().SequenceEqual(parent.CopyValues()), $"{f.Id}: zero strength keeps genes");
            }
        }

        private static void CrossoverTests(TestContext ctx, CreatureRegistry reg)
        {
            var fams = reg.Families;
            var f = fams[0];
            var a = GenomeFactory.Sample(f, 1);
            var b = GenomeFactory.Sample(f, 2);
            var r1 = GenomeOps.Cross(a, b, 9, new MutationSettings { Strength = 0.1 });
            var r2 = GenomeOps.Cross(a, b, 9, new MutationSettings { Strength = 0.1 });
            ctx.True(r1.Child.ContentEquals(r2.Child), "crossover deterministic");
            ctx.True(r1.Provenance.Count > 0, "provenance recorded");
            ctx.Equal("crossover", r1.Child.Lineage.Origin, "lineage origin");
            ctx.Equal(2, r1.Child.Lineage.ParentIds.Count, "two parents recorded");
            // without mutation every linked group comes from A, B or a blend of both
            var pure = GenomeOps.Cross(a, b, 10, new MutationSettings { Strength = 0 });
            foreach (var def in f.Schema.Genes)
            {
                double va = a.Get(def.Id), vb = b.Get(def.Id), vc = pure.Child.Get(def.Id);
                string src = pure.Provenance[def.Linkage];
                if (src == "A") ctx.Equal(va, vc, $"{def.Id} from A");
                else if (src == "B") ctx.Equal(vb, vc, $"{def.Id} from B");
                else if (def.Inheritance == InheritanceMode.Blend && def.Kind == GeneKind.Float)
                    ctx.True(vc >= Math.Min(va, vb) - 1e-6 && vc <= Math.Max(va, vb) + 1e-6, $"{def.Id} blended within parents");
            }
            // locked crossover: parent A's locked traits (and locked streams' seeds) survive,
            // both without and with mutation
            var locks = new GeneLocks();
            locks.SetGroup("palette", true);
            locks.SetGene("size", true);
            var lockedPure = GenomeOps.Cross(a, b, 11, new MutationSettings { Strength = 0 }, locks);
            foreach (var def in f.Schema.Genes)
            {
                if (locks.IsLocked(def)) ctx.Equal(a.Get(def.Id), lockedPure.Child.Get(def.Id), $"locked cross keeps A: {def.Id}");
            }
            ctx.Equal(a.ColorSeed, lockedPure.Child.ColorSeed, "locked cross keeps A colour seed");
            var lockedMut = GenomeOps.Cross(a, b, 12, new MutationSettings { Strength = 0.6 }, locks);
            foreach (var def in f.Schema.Genes)
            {
                if (locks.IsLocked(def)) ctx.Equal(a.Get(def.Id), lockedMut.Child.Get(def.Id), $"locked+mutated cross keeps A: {def.Id}");
            }
            ctx.Equal(a.ColorSeed, lockedMut.Child.ColorSeed, "locked+mutated cross keeps A colour seed");
            if (fams.Count > 1)
            {
                var other = GenomeFactory.Sample(fams[1], 3);
                ctx.True(!GenomeOps.CanCross(a, other, out string reason) && reason.Length > 0, "different families are incompatible");
            }
        }

        private static void RegenerateTests(TestContext ctx, CreatureRegistry reg)
        {
            foreach (var f in reg.Families)
            {
                var g = GenomeFactory.Sample(f, 31337);
                var locks = new GeneLocks();
                string lockedGroup = f.Schema.Groups.First(x => x.Stream == GeneStream.Anatomy && x.Id != "body").Id;
                locks.SetGroup(lockedGroup, true);
                locks.SetGroup("palette", true);
                var n = GenomeFactory.RegenerateUnlocked(f, g, locks, 777);
                int changed = 0;
                foreach (var def in f.Schema.Genes)
                {
                    if (locks.IsLocked(def)) ctx.Equal(g.Get(def.Id), n.Get(def.Id), $"{f.Id}: locked {def.Id}");
                    else if (g.Get(def.Id) != n.Get(def.Id)) changed++;
                }
                ctx.True(changed > 3, $"{f.Id}: unlocked genes should change ({changed})");
                ctx.Equal(g.ColorSeed, n.ColorSeed, $"{f.Id}: colour seed kept with locked palette");
            }
        }

        private static void SetAllGenePercentTests(TestContext ctx, CreatureRegistry reg)
        {
            double[] steps = { 0.05, 0.20, 0.35, 0.50, 0.65, 0.80, 1.00 };
            foreach (var f in reg.Families)
            {
                var g = GenomeFactory.Sample(f, 5150);
                var locks = new GeneLocks();
                locks.SetGene("size", true);
                var swept = GenomeOps.SetAllGenePercent(g, locks, 0.5);
                ctx.Equal(g.Get("size"), swept.Get("size"), $"{f.Id}: locked size survives the 50% sweep");
                ctx.Equal(g.AnatomySeed, swept.AnatomySeed, $"{f.Id}: sweep keeps the anatomy seed");
                ctx.Equal(g.ColorSeed, swept.ColorSeed, $"{f.Id}: sweep keeps the colour seed");
                ctx.Equal("edited", swept.Lineage.Origin, $"{f.Id}: sweep lineage");
                foreach (var def in f.Schema.Genes)
                {
                    if (def.Id == "size") continue;
                    if (def.Kind == GeneKind.Bool)
                        ctx.Equal(1.0, swept.Get(def.Id), $"{f.Id}: bool {def.Id} is on at 50%");
                    else
                        ctx.Equal(def.Quantize(def.Min + 0.5 * def.Range), swept.Get(def.Id),
                            $"{f.Id}: {def.Id} at the middle of its range after the sweep");
                }
                // deterministic and idempotent; extremes hit the range ends (choice = last option)
                foreach (double p in steps)
                {
                    var a = GenomeOps.SetAllGenePercent(g, locks, p);
                    var b = GenomeOps.SetAllGenePercent(g, locks, p);
                    ctx.True(a.ContentEquals(b), $"{f.Id}: sweep at {p} is deterministic");
                    var again = GenomeOps.SetAllGenePercent(a, locks, p);
                    ctx.True(ReferenceEquals(a, again) || a.ContentEquals(again), $"{f.Id}: sweep at {p} is idempotent");
                }
                var maxed = GenomeOps.SetAllGenePercent(g, locks, 1.0);
                foreach (var def in f.Schema.Genes)
                {
                    if (def.Id == "size") continue;
                    if (def.Inheritance == InheritanceMode.Circular && def.Kind == GeneKind.Float) continue; // hue wraps to its start
                    ctx.Equal(def.Max, maxed.Get(def.Id), $"{f.Id}: {def.Id} at maximum at 100%");
                }
            }
        }

        private static void LockPersistenceTests(TestContext ctx, CreatureRegistry reg)
        {
            foreach (var f in reg.Families)
            {
                var g = GenomeFactory.Sample(f, 4242);
                var ser = new GenomeSerializer(reg);
                // no locks -> nothing extra in the file
                var plain = ser.Deserialize(ser.Serialize(g));
                ctx.True(plain.Ok && plain.Meta.Locks == null, $"{f.Id}: unlocked preset carries no locks");
                var locks = new GeneLocks();
                locks.SetGene("size", true);
                string group = f.Schema.Groups.First(x => x.Stream == GeneStream.Color).Id;
                locks.SetGroup(group, true);
                var meta = new PresetMeta { Locks = locks };
                var loaded = ser.Deserialize(ser.Serialize(g, meta));
                ctx.True(loaded.Ok, $"{f.Id}: locked preset loads: " + loaded.Describe());
                ctx.True(loaded.Meta.Locks != null && loaded.Meta.Locks.IsGeneLocked("size")
                    && loaded.Meta.Locks.IsGroupLocked(group), $"{f.Id}: locks round-trip through JSON");
                // unknown ids in a hand-edited file are pruned, not an error
                string json = ser.Serialize(g, meta).Replace("\"size\"", "\"no_such_gene\"", StringComparison.Ordinal);
                var pruned = ser.Deserialize(json);
                ctx.True(pruned.Ok && pruned.Meta.Locks != null && pruned.Meta.Locks.IsGroupLocked(group)
                    && !pruned.Meta.Locks.IsGeneLocked("no_such_gene"), $"{f.Id}: stale lock ids pruned on load");
            }
        }

        // ------------------------------------------------------------------ anatomy & rendering

        private static void AnatomyValidity(TestContext ctx, CreatureRegistry reg, CreatureFactory factory, int seeds)
        {
            int total = 0, repairs = 0;
            int maxW = 0, maxH = 0;
            foreach (var f in reg.Families)
            {
                for (int i = 0; i < seeds; i++)
                {
                    var g = GenomeFactory.Sample(f, (ulong)(50000 + i * 131));
                    var m = factory.Build(g);
                    var a = m.Anatomy;
                    ctx.True(a.Primitives.Count >= 2, $"{f.Id}#{i}: primitives");
                    ctx.True(a.Skeleton.Count > 2, $"{f.Id}#{i}: bones");
                    foreach (var p in a.Primitives)
                    {
                        ctx.True(p.LocalA.IsFinite && p.LocalB.IsFinite && p.LocalC.IsFinite && p.Radii.IsFinite && DMath.IsFinite(p.RadiusA) && DMath.IsFinite(p.RadiusB), $"{f.Id}#{i}: finite primitive {p.Tag}");
                    }
                    ctx.True(a.Canvas.Width > 8 && a.Canvas.Width <= 320 && a.Canvas.Height > 8 && a.Canvas.Height <= 320, $"{f.Id}#{i}: canvas {a.Canvas}");
                    ctx.True(a.Metrics.BodyLength > 4 && DMath.IsFinite(a.Metrics.WalkSpeed) && a.Metrics.WalkSpeed > 0, $"{f.Id}#{i}: metrics");
                    maxW = Math.Max(maxW, a.Canvas.Width);
                    maxH = Math.Max(maxH, a.Canvas.Height);
                    repairs += a.Repairs.Count;
                    total++;
                }
            }
            ctx.Metric("anatomies", total);
            ctx.Metric("repairs", repairs);
            ctx.Metric("maxCanvasW", maxW);
            ctx.Metric("maxCanvasH", maxH);
        }

        public static ulong RenderHash(CreatureModel m, CreaturePose pose, double yaw)
        {
            var r = new CreatureRenderer();
            var c = m.Anatomy.Canvas;
            var f = new PixelFrame(c.Width, c.Height) { OriginX = c.OriginX, OriginY = c.OriginY };
            r.Render(m.Anatomy, m.Palette, m.Surface, pose, ViewSpec.Default(yaw), f);
            return f.ContentHash();
        }

        /// <summary>
        /// Values checked against the golden table: genome content hash of seed 2024, the rest pose
        /// image and an image after 1.5 s of simulated walking (motion + rendering). Keys: family id,
        /// "id:genome", "id:walk".
        /// </summary>
        public static IEnumerable<(string key, ulong value)> GoldenValues(CreatureRegistry reg, CreatureFactory factory)
        {
            foreach (var f in reg.Families)
            {
                var g = GenomeFactory.Sample(f, 2024);
                var m = factory.Build(g);
                yield return ($"{f.Id}:genome", g.ContentHash);
                yield return (f.Id, RenderHash(m, new CreaturePose(m.Anatomy.Skeleton), PixelCamera.DirectionYaw(7)));
                var motor = new CreatureMotor(m, reg);
                double yaw = PixelCamera.DirectionYaw(7);
                motor.Teleport(Vec3.Zero, yaw);
                motor.FacingOverride = yaw;
                motor.DesiredVelocity = new Vec3(DMath.Cos(yaw), 0, -DMath.Sin(yaw)) * m.Motion.WalkSpeed;
                for (int i = 0; i < 90; i++) motor.Step(FixedClock.DefaultStep);
                yield return ($"{f.Id}:walk", RenderHash(m, motor.Pose, motor.Yaw));
            }
        }

        /// <summary>
        /// Digest of everything a family samples: for every archetype, the full genome at several
        /// seeds. Archetype priors and style hints are data (see the content packs), so this pins the
        /// result of sampling them and makes it impossible to move a number out of the code - or edit
        /// a content file - without noticing that a creature changed. Regenerate with: CoreHarness goldens
        /// </summary>
        public static IEnumerable<(string key, ulong value)> SamplingGoldenValues(CreatureRegistry reg)
        {
            ulong[] seeds = { 1, 7, 2024, 99991 };
            foreach (var f in reg.Families)
            {
                var archetypes = f.Archetypes.Select(a => a.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
                foreach (var arch in archetypes)
                {
                    ulong h = StableHash.Fnv1a64(f.Id + "/" + arch);
                    foreach (ulong seed in seeds)
                        h = StableHash.Combine(h, GenomeFactory.Sample(f, seed, arch).ContentHash);
                    yield return ($"sampling:{f.Id}:{arch}", h);
                }
            }
        }

        private static void SamplingGolden(TestContext ctx, CreatureRegistry reg)
        {
            var values = SamplingGoldenValues(reg).ToList();
            int checkedCount = 0;
            foreach (var (key, value) in values)
            {
                if (!Golden.Sampling.TryGetValue(key, out ulong golden)) { ctx.Note($"no golden value for {key}"); continue; }
                ctx.Equal(golden, value, $"golden {key}");
                checkedCount++;
            }
            ctx.Metric("samplingGoldenChecked", checkedCount);
            ctx.Note("values: " + string.Join(" ", values.Select(v => $"{v.key}={v.value:x16}")));
        }

        /// <summary>
        /// Every tuning value a family writes must be a declared key (see TuneKeys) with a value
        /// inside its declared range. This is what catches a misspelled key, which used to be stored
        /// silently under a name no motion module ever reads.
        /// </summary>
        private static void TuneKeyCoverage(TestContext ctx, CreatureRegistry reg, CreatureFactory factory)
        {
            var problems = new List<string>();
            int values = 0;
            ulong[] seeds = { 1, 2024, 777 };
            foreach (var f in reg.Families)
            {
                foreach (ulong seed in seeds)
                {
                    var model = factory.Build(GenomeFactory.Sample(f, seed));
                    foreach (var kv in model.Anatomy.Rig.Tuning)
                    {
                        values++;
                        foreach (var problem in TuneKeys.ValidateAll(new[] { kv }))
                            problems.Add($"{f.Id} seed {seed}: {problem}");
                    }
                }
            }
            ctx.True(values > 0, "no family wrote a tuning value");
            ctx.True(problems.Count == 0, string.Join("; ", problems));
            ctx.Metric("tuningValuesChecked", values);
            ctx.Metric("tuningKeysDeclared", TuneKeys.Count);
        }

        // ------------------------------------------------------------------ content packs

        /// <summary>
        /// Every loaded content pack survives being written out and read back unchanged, and the loader
        /// refuses a pack that names something that does not exist. The second half matters most: an
        /// unknown gene id is dropped in silence by SharedGenes.Set, so without this a typo in a data
        /// file would simply do nothing and nobody would notice.
        /// </summary>
        private static void ContentPacks(TestContext ctx, CreatureRegistry reg)
        {
            ctx.True(CreatureContent.Count > 0, "no content packs were loaded");

            foreach (var familyId in CreatureContent.FamilyIds)
            {
                if (!CreatureContent.TryGet(familyId, out var pack)) continue;
                var family = reg.GetFamily(familyId);
                string json = ContentWriter.ToJson(pack);
                var reloaded = ContentLoader.Load(json, $"{familyId} round trip", family);
                ctx.Equal(pack.ArchetypeIds.Count, reloaded.ArchetypeIds.Count, $"{familyId}: archetype count after a round trip");
                ctx.Equal(pack.ScalarGenes.Count, reloaded.ScalarGenes.Count, $"{familyId}: scalar gene count");
                ctx.Equal(pack.ChoiceGenes.Count, reloaded.ChoiceGenes.Count, $"{familyId}: choice gene count");

                foreach (var arch in pack.ArchetypeIds)
                {
                    var a = pack.Archetype(arch);
                    var b = reloaded.Archetype(arch);
                    foreach (var gene in pack.ScalarGenes)
                        ctx.True(a.Value(gene, double.NaN) == b.Value(gene, double.NaN),
                            $"{familyId}.{arch}.{gene}: the value changed through a write and read");
                    foreach (var gene in pack.ChoiceGenes)
                    {
                        var ca = a.Choice(gene);
                        var cb = b.Choice(gene);
                        ctx.Equal(ca == null, cb == null, $"{familyId}.{arch}.{gene}: the choice appeared or vanished");
                        if (ca == null || cb == null) continue;
                        ctx.Equal(ca.Count, cb.Count, $"{familyId}.{arch}.{gene}: option count");
                        for (int i = 0; i < ca.Count; i++)
                        {
                            ctx.Equal(ca.OptionIds[i], cb.OptionIds[i], $"{familyId}.{arch}.{gene}: option order at {i}");
                            ctx.True(ca.Weights[i] == cb.Weights[i], $"{familyId}.{arch}.{gene}[{i}]: weight changed");
                        }
                    }
                    string? hintDifference = HintsDiffer(pack.StyleHints(arch), reloaded.StyleHints(arch));
                    ctx.True(hintDifference == null, $"{familyId}.{arch}: {hintDifference}");
                }
            }

            // the loader must reject a pack whose keys, options or names are not real
            var quad = reg.GetFamily("quadruped");
            ContentLoader.Load(MinimalPack(quad, "size", "0.5", "head.ears", "[[\"pointed\", 1.0]]"), "valid pack", quad);
            RejectsPack(ctx, quad, "unknown scalar gene", MinimalPack(quad, "sizez", "0.5", "head.ears", "[[\"pointed\",1.0]]"), "sizez");
            RejectsPack(ctx, quad, "unknown choice gene", MinimalPack(quad, "size", "0.5", "head.earz", "[[\"pointed\",1.0]]"), "head.earz");
            RejectsPack(ctx, quad, "unknown option", MinimalPack(quad, "size", "0.5", "head.ears", "[[\"pointy\",1.0]]"), "pointy");
            RejectsPack(ctx, quad, "duplicate option", MinimalPack(quad, "size", "0.5", "head.ears", "[[\"pointed\",1.0],[\"pointed\",1.0]]"), "listed twice");
            RejectsPack(ctx, quad, "all weights zero", MinimalPack(quad, "size", "0.5", "head.ears", "[[\"pointed\",0.0]]"), "all weights are zero");
            RejectsPack(ctx, quad, "choice gene used as a scalar", MinimalPack(quad, "head.ears", "0.5", "size", "[[\"pointed\",1.0]]"), "is a choice gene");
            RejectsPack(ctx, quad, "missing archetype", MinimalPack(quad, "size", "0.5", "head.ears", "[[\"pointed\",1.0]]", skipArchetype: "feline"), "feline");
            RejectsPack(ctx, quad, "unknown family", MinimalPack(quad, "size", "0.5", "head.ears", "[[\"pointed\",1.0]]", familyId: "biped"), "loaded for family");
            RejectsPack(ctx, quad, "unknown coat", MinimalPack(quad, "size", "0.5", "head.ears", "[[\"pointed\",1.0]]",
                extra: "\"styleHints\": {\"base\": {\"coats\": [[\"browne\", 1.0]]}},"), "not a known coat");
            RejectsPack(ctx, quad, "unknown style hint", MinimalPack(quad, "size", "0.5", "head.ears", "[[\"pointed\",1.0]]",
                extra: "\"styleHints\": {\"base\": {\"soxChance\": 0.2}},"), "not a style hint");
            ctx.Metric("packsChecked", CreatureContent.Count);
        }

        /// <summary>A tiny but valid pack: one scalar gene and one choice gene for every archetype.</summary>
        private static string MinimalPack(ICreatureFamily family, string scalarGene, string scalarValue,
            string choiceGene, string choiceOptions, string? familyId = null, string extra = "", string? skipArchetype = null)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"format\": \"").Append(ContentLoader.FormatId).Append("\",\n");
            sb.Append("  \"formatVersion\": ").Append(ContentLoader.FormatVersion).Append(",\n");
            sb.Append("  \"family\": \"").Append(familyId ?? family.Id).Append("\",\n");
            if (extra.Length > 0) sb.Append("  ").Append(extra).Append('\n');
            sb.Append("  \"scalarGenes\": [\"").Append(scalarGene).Append("\"],\n");
            sb.Append("  \"choiceGenes\": [\"").Append(choiceGene).Append("\"],\n");
            sb.Append("  \"archetypes\": {\n");
            foreach (var a in family.Archetypes)
            {
                if (a.Id == skipArchetype) continue;
                sb.Append("    \"").Append(a.Id).Append("\": { \"").Append(scalarGene).Append("\": ").Append(scalarValue)
                  .Append(", \"").Append(choiceGene).Append("\": ").Append(choiceOptions).Append(" },\n");
            }
            sb.Append("  }\n}\n");
            return sb.ToString();
        }

        private static void RejectsPack(TestContext ctx, ICreatureFamily family, string what, string json, string expectedText)
        {
            try
            {
                ContentLoader.Load(json, what, family);
            }
            catch (ContentException e)
            {
                string all = string.Join(" | ", e.Problems);
                if (all.IndexOf(expectedText, StringComparison.Ordinal) < 0)
                    throw new TestFailure($"{what}: rejected, but no problem mentions '{expectedText}'. Problems: {all}");
                return;
            }
            throw new TestFailure($"{what}: the pack was accepted but should have been rejected (expected a problem mentioning '{expectedText}')");
        }

        /// <summary>Null when the two hint sets are identical, otherwise what differs.</summary>
        private static string? HintsDiffer(FamilyStyleHints a, FamilyStyleHints b)
        {
            var da = StyleHintData.FromHints(a);
            var db = StyleHintData.FromHints(b);
            foreach (var name in StyleHintData.ScalarNames)
            {
                double x = da.Numbers[name], y = db.Numbers[name];
                if (x != y) return $"style hint '{name}' changed through a write and read: {x} -> {y}";
            }
            var ca = da.CoatWeights;
            var cb = db.CoatWeights;
            if ((ca?.Count ?? 0) != (cb?.Count ?? 0)) return "coat count changed";
            if (ca != null && cb != null)
            {
                for (int i = 0; i < ca.Count; i++)
                {
                    if (ca[i].Id != cb[i].Id) return $"coat {i} changed: {ca[i].Id} -> {cb[i].Id}";
                    if (ca[i].Hue != cb[i].Hue || ca[i].HueSpread != cb[i].HueSpread ||
                        ca[i].SatMin != cb[i].SatMin || ca[i].SatMax != cb[i].SatMax ||
                        ca[i].ValueMin != cb[i].ValueMin || ca[i].ValueMax != cb[i].ValueMax)
                        return $"coat {i} ('{ca[i].Id}') ranges changed through a write and read";
                    if (ca[i].Weight != cb[i].Weight) return $"coat weight {i} changed: {ca[i].Weight} -> {cb[i].Weight}";
                }
            }
            return MapDiffer("materials", da.Materials, db.Materials)
                ?? MapDiffer("patterns", da.Patterns, db.Patterns)
                ?? MapDiffer("accents", da.Accents, db.Accents)
                ?? MapDiffer("schemes", da.Schemes, db.Schemes);
        }

        private static string? MapDiffer(string name, IReadOnlyDictionary<string, double>? a, IReadOnlyDictionary<string, double>? b)
        {
            int countA = a?.Count ?? 0, countB = b?.Count ?? 0;
            if (countA != countB) return $"{name} count changed through a write and read: {countA} -> {countB}";
            if (a == null || b == null) return null;
            foreach (var kv in a)
            {
                if (!b.TryGetValue(kv.Key, out double v)) return $"{name} lost '{kv.Key}'";
                if (v != kv.Value) return $"{name}.{kv.Key} changed: {kv.Value} -> {v}";
            }
            return null;
        }

        private static void RenderDeterminism(TestContext ctx, CreatureRegistry reg, CreatureFactory factory)
        {
            foreach (var f in reg.Families)
            {
                var m = factory.Build(GenomeFactory.Sample(f, 2024));
                var pose = new CreaturePose(m.Anatomy.Skeleton);
                ulong h1 = RenderHash(m, pose, PixelCamera.DirectionYaw(7));
                ulong h2 = RenderHash(m, pose, PixelCamera.DirectionYaw(7));
                ctx.Equal(h1, h2, $"{f.Id}: identical render twice");
                // a fresh factory (cold caches) produces the same image
                var m2 = new CreatureFactory(reg).Build(GenomeFactory.Sample(f, 2024));
                ctx.Equal(h1, RenderHash(m2, new CreaturePose(m2.Anatomy.Skeleton), PixelCamera.DirectionYaw(7)), $"{f.Id}: cold cache render");
            }
            // golden values (produced on Linux x64): identical results on every platform prove that
            // sampling, motion and rasterization are bit-exact (DMath instead of platform libm)
            var values = GoldenValues(reg, new CreatureFactory(reg)).ToList();
            int checkedCount = 0;
            foreach (var (key, value) in values)
            {
                if (!Golden.Values.TryGetValue(key, out ulong golden)) { ctx.Note($"no golden value for {key}"); continue; }
                ctx.Equal(golden, value, $"golden {key}");
                checkedCount++;
            }
            ctx.Metric("goldenChecked", checkedCount);
            ctx.Note("values: " + string.Join(" ", values.Select(v => $"{v.key}={v.value:x16}")));
        }

        private static CreatureMotor Scenario(CreatureRegistry reg, CreatureModel m, Func<int, double> frameDeltas, double seconds, out long steps)
        {
            var motor = new CreatureMotor(m, reg);
            motor.Teleport(Vec3.Zero, 0);
            var clock = new FixedClock();
            double t = 0;
            int frame = 0;
            while (t < seconds)
            {
                double d = frameDeltas(frame++);
                t += d;
                int n = clock.Advance(d);
                for (int i = 0; i < n; i++)
                {
                    double st = motor.Time;
                    motor.DesiredVelocity = st > 0.3 && st < 1.6 ? new Vec3(m.Motion.WalkSpeed, 0, -m.Motion.WalkSpeed * 0.4) : Vec3.Zero;
                    if (Math.Abs(st - 1.9) < 1e-9 || (st >= 1.9 && st < 1.9 + FixedClock.DefaultStep)) motor.TriggerAction();
                    motor.Step(clock.StepSize);
                }
            }
            steps = motor.StepCount;
            return motor;
        }

        private static ulong PoseHash(CreaturePose p)
        {
            ulong h = 1;
            foreach (var x in p.Skeleton.World)
            {
                h = StableHash.Combine(h, (ulong)BitConverter.DoubleToInt64Bits(x.Origin.X));
                h = StableHash.Combine(h, (ulong)BitConverter.DoubleToInt64Bits(x.Origin.Y));
                h = StableHash.Combine(h, (ulong)BitConverter.DoubleToInt64Bits(x.Origin.Z));
                h = StableHash.Combine(h, (ulong)BitConverter.DoubleToInt64Bits(x.Basis.C0.X));
            }
            return h;
        }

        private static void MotionFramerateIndependence(TestContext ctx, CreatureRegistry reg, CreatureFactory factory)
        {
            foreach (var f in reg.Families)
            {
                var m = factory.Build(GenomeFactory.Sample(f, 8080));
                // exactly 3 seconds of simulation fed with 60 fps, 144 fps and irregular frame times
                var a = Scenario(reg, m, i => 1.0 / 60.0, 3.0, out long sa);
                var b = Scenario(reg, m, i => 1.0 / 144.0, 3.0, out long sb);
                var c = Scenario(reg, m, i => (i % 3 == 0 ? 0.031 : 0.007), 3.0, out long sc);
                long steps = Math.Min(sa, Math.Min(sb, sc));
                // run all to the same step count
                void Advance(CreatureMotor motor, long have)
                {
                    for (long k = have; k < steps + 3; k++)
                    {
                        motor.DesiredVelocity = Vec3.Zero;
                        motor.Step(FixedClock.DefaultStep);
                    }
                }
                Advance(a, sa); Advance(b, sb); Advance(c, sc);
                ctx.Equal(a.StepCount, b.StepCount, $"{f.Id}: step count");
                ctx.Equal(PoseHash(a.Pose), PoseHash(b.Pose), $"{f.Id}: 60 vs 144 fps pose");
                ctx.Equal(PoseHash(a.Pose), PoseHash(c.Pose), $"{f.Id}: 60 fps vs irregular frames pose");
            }
        }

        private static void FootSliding(TestContext ctx, CreatureRegistry reg, CreatureFactory factory)
        {
            double worst = 0;
            int checkedContacts = 0;
            foreach (var f in reg.Families)
            {
                for (int s = 0; s < 6; s++)
                {
                    var m = factory.Build(GenomeFactory.Sample(f, (ulong)(300 + s)));
                    if (m.Anatomy.Rig.Locomotion != LocomotionKind.Legged || m.Anatomy.Rig.Legs.Count == 0) continue;
                    var motor = new CreatureMotor(m, reg);
                    motor.Teleport(Vec3.Zero, 0);
                    var prev = new Dictionary<int, Vec3>();
                    for (int i = 0; i < 360; i++)
                    {
                        double t = i / 60.0;
                        // walk, run, turn and stop
                        double speed = t < 2 ? m.Motion.WalkSpeed : (t < 4 ? m.Motion.RunSpeed : 0);
                        double yaw = t < 3 ? 0 : 1.2;
                        motor.DesiredVelocity = new Vec3(DMath.Cos(yaw), 0, -DMath.Sin(yaw)) * speed;
                        motor.Step(FixedClock.DefaultStep);
                        var ctxM = motor.Context;
                        foreach (var c in motor.Pose.Contacts)
                        {
                            if (!c.Planted) { prev.Remove(c.Leg); continue; }
                            Vec3 w = ctxM.CreatureToWorld(c.Position);
                            if (prev.TryGetValue(c.Leg, out Vec3 pw))
                            {
                                double slide = new Vec2(w.X - pw.X, w.Z - pw.Z).Length;
                                worst = Math.Max(worst, slide);
                                checkedContacts++;
                            }
                            prev[c.Leg] = w;
                        }
                    }
                }
            }
            ctx.Metric("maxPlantedSlidePx", worst);
            ctx.Metric("contactSamples", checkedContacts);
            ctx.True(worst < 0.05, $"planted feet slid by {worst:0.000} px");
            // A shallow world-space slope must also meet each planted foot when the root moves.
            var slopeModel = factory.Build(GenomeFactory.Sample(reg.GetFamily("quadruped"), 26));
            var slopeMotor = new CreatureMotor(slopeModel, reg);
            slopeMotor.Context.GroundHeightAt = (x, z) => x * 0.04 + z * 0.03;
            slopeMotor.DesiredVelocity = new Vec3(slopeModel.Motion.WalkSpeed, 0, 0);
            double worstHeight = 0;
            int slopeContacts = 0;
            for (int i = 0; i < 180; i++)
            {
                slopeMotor.Step(FixedClock.DefaultStep);
                var context = slopeMotor.Context;
                foreach (var c in slopeMotor.Pose.Contacts.Where(c => c.Planted))
                {
                    var world = context.CreatureToWorld(c.Position);
                    double rootHeight = context.GroundHeightAt(context.Position.X, context.Position.Z);
                    double groundHeight = context.GroundHeightAt(world.X, world.Z);
                    worstHeight = Math.Max(worstHeight, Math.Abs(world.Y + rootHeight - groundHeight));
                    slopeContacts++;
                }
            }
            ctx.Metric("maxSlopeContactErrorPx", worstHeight);
            ctx.True(slopeContacts > 100 && worstHeight < 0.05, $"feet must follow a shallow slope: {worstHeight:0.000} px");
        }

        private static void CanvasSafety(TestContext ctx, CreatureRegistry reg, CreatureFactory factory)
        {
            var renderer = new CreatureRenderer();
            int overflow = 0, frames = 0;
            var problems = new List<string>();
            foreach (var f in reg.Families)
            {
                for (int s = 0; s < 8; s++)
                {
                    var m = factory.Build(GenomeFactory.Sample(f, (ulong)(900 + s * 17)));
                    var c = m.Anatomy.Canvas;
                    var frame = new PixelFrame(c.Width, c.Height) { OriginX = c.OriginX, OriginY = c.OriginY };
                    var motor = new CreatureMotor(m, reg);
                    for (int i = 0; i < 60 * 7; i++)
                    {
                        double t = i / 60.0;
                        int dir = (int)(t * 1.5) % 8;
                        motor.FacingOverride = PixelCamera.DirectionYaw(dir);
                        motor.DesiredVelocity = t > 1 && t < 2.5 ? new Vec3(DMath.Cos(dir * 0.785), 0, -DMath.Sin(dir * 0.785)) * m.Motion.RunSpeed : Vec3.Zero;
                        if (i == 60 * 3) motor.TriggerAction();
                        if (i == 60 * 4) motor.TriggerHit(new Vec3(1, 0, 0));
                        motor.Resting = t > 4.6 && t < 6.2;
                        motor.Step(FixedClock.DefaultStep);
                        if (i % 6 != 0) continue;
                        var st = renderer.Render(m.Anatomy, m.Palette, m.Surface, motor.Pose, ViewSpec.Default(motor.Yaw), frame);
                        frames++;
                        if (st.Overflow)
                        {
                            overflow++;
                            if (problems.Count < 6) problems.Add($"{f.Id}/{s} t={t:0.0} L{st.OverflowLeft} R{st.OverflowRight} T{st.OverflowTop} B{st.OverflowBottom}");
                        }
                    }
                }
            }
            ctx.Metric("framesChecked", frames);
            ctx.Metric("overflowFrames", overflow);
            ctx.True(overflow == 0, "parts left the canvas: " + string.Join("; ", problems));
        }

        /// <summary>
        /// Every gene at its extremes (all minimum, all maximum, alternating) and every option of every
        /// choice gene: the creature must build, stay finite, move through all states without leaving
        /// its canvas and render visible pixels. Extremes are legal genomes (the editor allows them).
        /// </summary>
        /// <summary>
        /// The action catalogue: every family offers its default plus its own styles; availability is
        /// derived from the built anatomy, unavailable actions name the missing body part, Spray/Sting
        /// are explicit capabilities, and the default stays available and unchanged for Space/NPCs/exports.
        /// Also triggers every catalogue action once through the motor, extreme genomes included.
        /// </summary>
        private static void ActionCatalogue(TestContext ctx, CreatureRegistry reg, CreatureFactory factory)
        {
            var renderer = new CreatureRenderer();
            int checkedCreatures = 0, availableActions = 0;
            foreach (var f in reg.Families)
            {
                // 12 sampled + 3 extreme variants per family cover the trait combinations that gate actions
                var genomes = new List<CreatureGenome>();
                for (int s = 0; s < 12; s++) genomes.Add(GenomeFactory.Sample(f, (ulong)(5000 + s * 131)));
                for (int v = 0; v < 3; v++) genomes.Add(ExtremeGenome(f, v));
                foreach (var g in genomes)
                {
                    var m = factory.Build(g);
                    var rig = m.Anatomy.Rig;
                    var catalogue = rig.ActionCatalogue();
                    checkedCreatures++;
                    // the default is always present and always available (Space/NPCs/exports rely on it)
                    ctx.True(catalogue.Any(a => a.Style == rig.Action && a.Available),
                        $"{f.Id}: default action {rig.Action} missing or unavailable in its own catalogue");
                    // no duplicate styles, and each style appears at most once
                    ctx.True(catalogue.Select(a => a.Style).Distinct().Count() == catalogue.Count,
                        $"{f.Id}: duplicate styles in action catalogue");
                    foreach (var entry in catalogue)
                    {
                        if (entry.Available)
                        {
                            availableActions++;
                            ctx.True(entry.MissingPart == null, $"{f.Id}: available {entry.Style} still names a missing part");
                            // every available action must actually run through the motor and render
                            var motor = new CreatureMotor(m, reg);
                            motor.TriggerAction(entry.Style);
                            ctx.True(motor.ActionActive, $"{f.Id}: TriggerAction({entry.Style}) did not start");
                            for (int i = 0; i < 120; i++) motor.Step(FixedClock.DefaultStep);
                            var c = m.Anatomy.Canvas;
                            var frame = new PixelFrame(c.Width, c.Height) { OriginX = c.OriginX, OriginY = c.OriginY };
                            var st = renderer.Render(m.Anatomy, m.Palette, m.Surface, motor.Pose, ViewSpec.Default(motor.Yaw), frame);
                            ctx.True(!st.Overflow, $"{f.Id}: {entry.Style} left the canvas (anatomySeed {g.AnatomySeed}, form {g.GetChoice("form")}, L{st.OverflowLeft} R{st.OverflowRight} T{st.OverflowTop} B{st.OverflowBottom}, canvas {c.Width}x{c.Height})");
                        }
                        else
                        {
                            ctx.True(!string.IsNullOrEmpty(entry.MissingPart),
                                $"{f.Id}: unavailable {entry.Style} does not name the missing body part");
                        }
                    }
                    // Slam is the shared head-charge: offered wherever the family lists it
                    if (rig.ActionCatalogueStyles.Contains(ActionStyle.Slam) && (rig.Head >= 0 || rig.Chest >= 0))
                        ctx.True(catalogue.Any(a => a.Style == ActionStyle.Slam && a.Available),
                            $"{f.Id}: Slam is in the catalogue but unavailable despite a head/chest");
                    // explicit capabilities gate Spray/Sting, never a heuristic
                    ctx.True(rig.Describe(ActionStyle.Sting).Available == rig.CanSting,
                        $"{f.Id}: Sting availability disagrees with the explicit CanSting capability");
                    ctx.True(rig.Describe(ActionStyle.Spray).Available == rig.CanSpray,
                        $"{f.Id}: Spray availability disagrees with the explicit CanSpray capability");
                    // jaw-driven actions agree with the built jaw bone
                    ctx.True(rig.Describe(ActionStyle.Bite).Available == (rig.Jaw >= 0 || rig.Action == ActionStyle.Bite),
                        $"{f.Id}: Bite availability disagrees with the jaw bone");
                    ctx.True(rig.Describe(ActionStyle.Roar).Available == (rig.Jaw >= 0 || rig.Action == ActionStyle.Roar),
                        $"{f.Id}: Roar availability disagrees with the jaw bone");
                }
            }
            ctx.Metric("creaturesChecked", checkedCreatures);
            ctx.Metric("availableActionsTriggered", availableActions);
            ctx.True(availableActions > checkedCreatures, "no catalogue action was ever available");
        }

        /// <summary>Variant 0: all genes minimal, 1: all maximal, 2+: alternating; choices cycle through all options.</summary>
        public static CreatureGenome ExtremeGenome(ICreatureFamily f, int variant)
        {
            var schema = f.Schema;
            var baseGenome = GenomeFactory.Sample(f, (ulong)(900 + variant));
            var values = baseGenome.CopyValues();
            for (int gi = 0; gi < schema.Count; gi++)
            {
                var def = schema.Genes[gi];
                bool high = (variant % 3) switch { 0 => false, 1 => true, _ => ((gi + variant) & 1) == 0 };
                switch (def.Kind)
                {
                    case GeneKind.Float:
                    case GeneKind.Int:
                        values[gi] = high ? def.Max : def.Min;
                        break;
                    case GeneKind.Bool:
                        values[gi] = high ? 1 : 0;
                        break;
                    case GeneKind.Choice:
                        values[gi] = (variant + gi) % def.Options.Count;
                        break;
                }
            }
            return baseGenome.WithValues(values).WithName($"Extrem {variant}");
        }

        private static void ExtremeGenes(TestContext ctx, CreatureRegistry reg, CreatureFactory factory)
        {
            var renderer = new CreatureRenderer();
            var problems = new List<string>();
            int cases = 0, frames = 0, maxCanvas = 0;
            foreach (var f in reg.Families)
            {
                var schema = f.Schema;
                int maxOptions = schema.Genes.Where(d => d.Kind == GeneKind.Choice).Select(d => d.Options.Count).DefaultIfEmpty(1).Max();
                int variants = Math.Max(6, maxOptions);
                for (int variant = 0; variant < variants; variant++)
                {
                    var genome = ExtremeGenome(f, variant);
                    string label = $"{f.Id}/v{variant}({genome.GetChoice("form")})";
                    cases++;
                    try
                    {
                        var m = factory.Build(genome);
                        var a = m.Anatomy;
                        bool finite = a.Primitives.All(p => p.LocalA.IsFinite && p.LocalB.IsFinite && p.LocalC.IsFinite && p.Radii.IsFinite && DMath.IsFinite(p.RadiusA) && DMath.IsFinite(p.RadiusB));
                        if (!finite) { problems.Add(label + ": non-finite primitive"); continue; }
                        // all-maximum genomes are allowed to be larger than sampled creatures, but bounded
                        maxCanvas = Math.Max(maxCanvas, Math.Max(a.Canvas.Width, a.Canvas.Height));
                        if (a.Canvas.Width > 400 || a.Canvas.Height > 400) { problems.Add($"{label}: canvas {a.Canvas.Width}x{a.Canvas.Height}"); continue; }
                        var c = a.Canvas;
                        var frame = new PixelFrame(c.Width, c.Height) { OriginX = c.OriginX, OriginY = c.OriginY };
                        var motor = new CreatureMotor(m, reg);
                        double yaw = PixelCamera.DirectionYaw(variant % 8);
                        motor.Teleport(Vec3.Zero, yaw);
                        bool visible = false;
                        string? issue = null;
                        for (int i = 0; i < 60 * 6 && issue == null; i++)
                        {
                            double t = i / 60.0;
                            int dir = (variant + (int)(t * 2)) % 8;
                            double dyaw = PixelCamera.DirectionYaw(dir);
                            motor.FacingOverride = dyaw;
                            double speed = t < 1 ? 0 : (t < 2 ? m.Motion.WalkSpeed : (t < 3 ? m.Motion.RunSpeed : 0));
                            motor.DesiredVelocity = new Vec3(DMath.Cos(dyaw), 0, -DMath.Sin(dyaw)) * speed;
                            if (i == 60 * 3) motor.TriggerAction();
                            if (i == 60 * 4) motor.TriggerHit(new Vec3(1, 0, 0));
                            motor.Resting = t > 4.4 && t < 5.6;
                            motor.Step(FixedClock.DefaultStep);
                            if (i % 10 != 0) continue;
                            var world = motor.Pose.Skeleton.World;
                            for (int b = 0; b < world.Length; b++)
                                if (!world[b].Origin.IsFinite) { issue = $"non-finite bone at t={t:0.00}"; break; }
                            if (issue != null) break;
                            var st = renderer.Render(a, m.Palette, m.Surface, motor.Pose, ViewSpec.Default(motor.Yaw), frame);
                            frames++;
                            if (st.Overflow) issue = $"left the canvas at t={t:0.00} (L{st.OverflowLeft} R{st.OverflowRight} T{st.OverflowTop} B{st.OverflowBottom})";
                            if (frame.ContentBounds(out _, out _, out _, out _)) visible = true;
                        }
                        if (issue == null && !visible) issue = "no visible pixels";
                        if (issue != null) problems.Add(label + ": " + issue);
                    }
                    catch (Exception e)
                    {
                        problems.Add($"{label}: {e.GetType().Name} {e.Message}");
                    }
                }
            }
            ctx.Metric("cases", cases);
            ctx.Metric("framesChecked", frames);
            ctx.Metric("maxCanvas", maxCanvas);
            ctx.True(problems.Count == 0, $"{problems.Count} of {cases} extreme genomes failed: " + string.Join("; ", problems.Take(12)));
        }

        /// <summary>
        /// Facing changes while standing still must turn the whole creature. Trail based bodies
        /// (snakes, worms) cannot pivot, their head has to crawl around and the body must follow.
        /// </summary>
        private static void TurnInPlace(TestContext ctx, CreatureRegistry reg, CreatureFactory factory)
        {
            var problems = new List<string>();
            int creatures = 0, trailBodies = 0;
            Vec3 want = PixelCamera.YawRotation(DMath.Pi).Mul(Vec3.UnitX);
            foreach (var f in reg.Families)
            {
                for (int s = 0; s < 4; s++)
                {
                    var m = factory.Build(GenomeFactory.Sample(f, (ulong)(500 + s * 13)));
                    var rig = m.Anatomy.Rig;
                    var motor = new CreatureMotor(m, reg);
                    motor.Teleport(Vec3.Zero, 0);
                    motor.FacingOverride = 0;
                    for (int i = 0; i < 60; i++) motor.Step(FixedClock.DefaultStep);
                    motor.FacingOverride = DMath.Pi;
                    for (int i = 0; i < 60 * 6; i++) motor.Step(FixedClock.DefaultStep);
                    creatures++;
                    if (Math.Abs(DMath.WrapAngle(motor.Yaw - DMath.Pi)) > 0.05)
                        problems.Add($"{f.Id}/{s}: yaw {motor.Yaw:0.00}");
                    if (rig.LocomotionModule == "serpentine" && rig.Body != null && rig.Body.Bones.Length > 2)
                    {
                        trailBodies++;
                        var yawM = PixelCamera.YawRotation(motor.Yaw);
                        var world = motor.Pose.Skeleton.World;
                        Vec3 head = yawM.Mul(world[rig.Body.Bones[0]].Origin);
                        Vec3 mid = yawM.Mul(world[rig.Body.Bones[rig.Body.Bones.Length / 2]].Origin);
                        Vec3 d = new Vec3(head.X - mid.X, 0, head.Z - mid.Z).NormalizedOr(Vec3.Zero);
                        double dot = Vec3.Dot(d, want);
                        if (dot < 0.6) problems.Add($"{f.Id}/{s}: body not turned (dot {dot:0.00})");
                    }
                }
            }
            ctx.Metric("creatures", creatures);
            ctx.Metric("trailBodies", trailBodies);
            ctx.True(trailBodies > 0, "no trail based body was checked");
            ctx.True(problems.Count == 0, string.Join("; ", problems));
        }
    }

    /// <summary>Golden reference values (produced on Linux x64; must match on every platform).</summary>
    public static class Golden
    {
        public static readonly uint[] Pcg42 = { 1210624746u, 4125136630u, 2074946571u, 3309376910u };
        public static readonly ulong Fnv = 114984965007321940UL;
        public static readonly ulong Derived = 16299427822044037963UL;
        /// <summary>
        /// Archetype sampling digest per family (all archetypes, four seeds each). Guards the content
        /// packs: regenerate with "CoreHarness goldens" after an intended change of a prior.
        /// </summary>
        public static readonly Dictionary<string, ulong> Sampling = new Dictionary<string, ulong>(StringComparer.Ordinal)
        {
            ["sampling:quadruped:beast"] = 0x71604886a1604053UL,
            ["sampling:quadruped:boar"] = 0xdb3e3b41bfa6706aUL,
            ["sampling:quadruped:bovine"] = 0x592a5a17bf43777aUL,
            ["sampling:quadruped:canine"] = 0x1ec3ff7230e44f1fUL,
            ["sampling:quadruped:cervine"] = 0x675cde61464fa4b0UL,
            ["sampling:quadruped:equine"] = 0x9197391ef5d004bdUL,
            ["sampling:quadruped:feline"] = 0xb8fd142bd3cd6209UL,
            ["sampling:quadruped:rodent"] = 0xde107681d7e89992UL,
            ["sampling:quadruped:ursine"] = 0x3d066a3d76f4baa0UL,
            ["sampling:biped:dwarf"] = 0x36bac0ffa2213c16UL,
            ["sampling:biped:goblin"] = 0xfd1b828680c0b41cUL,
            ["sampling:biped:golem"] = 0x80fba96eeb37bd25UL,
            ["sampling:biped:imp"] = 0xd77ec69feb8af713UL,
            ["sampling:biped:kobold"] = 0x49cc4b22b50b216fUL,
            ["sampling:biped:ogre"] = 0x81ed695d8570339cUL,
            ["sampling:biped:orc"] = 0x3adc6ea6020ca07eUL,
            ["sampling:biped:troll"] = 0xac5808926f5a5345UL,
            ["sampling:biped:yeti"] = 0xe47693e70c8f2911UL,
            ["sampling:reptile:crocodile"] = 0x7de0f8c5977fc97aUL,
            ["sampling:reptile:dragon"] = 0xfed94138e1bbff61UL,
            ["sampling:reptile:drake"] = 0xaf4abc376c5624faUL,
            ["sampling:reptile:lizard"] = 0x344fc37785401357UL,
            ["sampling:reptile:salamander"] = 0x342b0a6cdaeb3a2fUL,
            ["sampling:reptile:tortoise"] = 0x17e94af41e5fd2a3UL,
            ["sampling:arthropod:ant"] = 0x4201b5a725c1a6b6UL,
            ["sampling:arthropod:beetle"] = 0x3719f06b555004beUL,
            ["sampling:arthropod:crab"] = 0x17b00bea894d7b73UL,
            ["sampling:arthropod:mantis"] = 0x2468757c7c673472UL,
            ["sampling:arthropod:scorpion"] = 0x7f426b076ac8c518UL,
            ["sampling:arthropod:spider"] = 0xe8cf8b1b33f3b7c5UL,
            ["sampling:winged:bat"] = 0x470a5c8915c294abUL,
            ["sampling:winged:dragonfly"] = 0xa0219ae671a01176UL,
            ["sampling:winged:moth"] = 0x2383e0166969753bUL,
            ["sampling:winged:owl"] = 0xe996b281081e6d65UL,
            ["sampling:winged:raptor"] = 0x4d4ca1bc81cd5acaUL,
            ["sampling:winged:songbird"] = 0x977cd307bb4f9997UL,
            ["sampling:serpent:cobra"] = 0xa363ce876472f350UL,
            ["sampling:serpent:constrictor"] = 0xd7e1e103359d424cUL,
            ["sampling:serpent:sandworm"] = 0x74f66f336622ee1fUL,
            ["sampling:serpent:snake"] = 0x68f5fb565b83bfecUL,
            ["sampling:serpent:viper"] = 0x735d6a65ee50b28aUL,
            ["sampling:serpent:worm"] = 0xcc69012adb97aa48UL,
            ["sampling:aquatic:angler"] = 0x41d14ad69834f4c6UL,
            ["sampling:aquatic:eel"] = 0x39743ad03bfe5f96UL,
            ["sampling:aquatic:puffer"] = 0xcbb2d12448fb0520UL,
            ["sampling:aquatic:ray"] = 0xe7d6f9e4a588dda8UL,
            ["sampling:aquatic:reef"] = 0x761dbfe9db0779f8UL,
            ["sampling:aquatic:shark"] = 0x2acdc77be1f3853cUL,
            ["sampling:amorphous:beholder"] = 0x7112ddd7c33c4f21UL,
            ["sampling:amorphous:jelly"] = 0x48c503dd4335481dUL,
            ["sampling:amorphous:octopus"] = 0xbd7879be830e2393UL,
            ["sampling:amorphous:ooze"] = 0x9d4c0e8fe166bdb4UL,
            ["sampling:amorphous:slime"] = 0xb4783fb9f65d381fUL,
            ["sampling:amorphous:wisp"] = 0x54fb39e00d582ac3UL,
            ["sampling:plantfolk:bloom"] = 0x41af156930ae14eaUL,
            ["sampling:plantfolk:cactus"] = 0x25c52c3bab8e96b7UL,
            ["sampling:plantfolk:flytrap"] = 0x30168ebd611f287aUL,
            ["sampling:plantfolk:mandrake"] = 0x8fff7ec06ab1e0adUL,
            ["sampling:plantfolk:mushroom"] = 0x6c957a8b462ad6ebUL,
            ["sampling:plantfolk:sapling"] = 0x875e264793372b97UL,
        };
        /// <summary>Regenerate with: CoreHarness goldens (after an intended change of generation rules).</summary>
        public static readonly Dictionary<string, ulong> Values = new Dictionary<string, ulong>(StringComparer.Ordinal)
        {
            ["quadruped:genome"] = 0xb347eafec5ed47edUL,
            ["quadruped"] = 0xc24f96a97be5a1f5UL,
            ["quadruped:walk"] = 0x37257c62ce5e5420UL,
            ["biped:genome"] = 0x5ef08293f551f95aUL,
            ["biped"] = 0x9d5f6ba037ea81f1UL,
            ["biped:walk"] = 0x5f13d3534d41b54fUL,
            ["reptile:genome"] = 0x53993ac7a73b23b3UL,
            ["reptile"] = 0x5207d3574a0a7b7bUL,
            ["reptile:walk"] = 0x56604dac7c734731UL,
            ["arthropod:genome"] = 0x17a527c0f16e660eUL,
            ["arthropod"] = 0x653189d69a32ee55UL,
            ["arthropod:walk"] = 0xa4df8330c029a0a1UL,
            ["winged:genome"] = 0x773625d175b173b9UL,
            ["winged"] = 0x1ddf0f2d627a3dc8UL,
            ["winged:walk"] = 0xd1ba207325472d3fUL,
            ["serpent:genome"] = 0xb6bd6dcb29822ee6UL,
            ["serpent"] = 0x76e6faaf990bc548UL,
            ["serpent:walk"] = 0x228b7ca9a57b9021UL,
            ["aquatic:genome"] = 0x44b268859a62d96fUL,
            ["aquatic"] = 0xd8ea4b1e8583f131UL,
            ["aquatic:walk"] = 0x52c411ea737c831eUL,
            ["amorphous:genome"] = 0x96fa889d3f873a1eUL,
            ["amorphous"] = 0x29545e9a6eb3f823UL,
            ["amorphous:walk"] = 0x62f57528386e2cbbUL,
            ["plantfolk:genome"] = 0x5e86703c03aa3251UL,
            ["plantfolk"] = 0x0365c2d8cc0518cbUL,
            ["plantfolk:walk"] = 0xacc0ea74aee3ec28UL,
        };
    }
}
