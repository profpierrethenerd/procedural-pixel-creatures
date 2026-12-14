// ---------------------------------------------------------------------------
// SHARED: used by both the workshop editor and the test area.
// ---------------------------------------------------------------------------
// Procedural Pixel Creatures - the registry of motion tuning keys.
//
// Families steer the motion modules through MotionRig.Tuning, a string keyed bag of doubles
// (gait duty cycles, wingbeat frequency, serpentine wavelength ...). Nothing recorded what a key
// means or which values are sensible, and a misspelled key failed silently: the value was stored
// under a name no module ever reads, so the creature quietly lost the feature.
//
// This registry declares every key exactly once - id, display label, description, unit, the module
// that reads it and the range a value must stay inside. Reading stays free and unchanged
// (MotionRig.Tune falls back to the call site's own default), so nothing here is on a hot path.
// Writing goes through MotionRig.SetTune, which rejects an unknown key or an out of range value,
// turning a typo into an exception with a suggestion instead of a mystery.
//
// The ranges are deliberately wide: they catch nonsense (a negative wingbeat frequency, a duty
// cycle of 3), not fine tuning. A key is only written by the families that need it.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PixelCreatures.Core.Motion
{
    /// <summary>Unit of a tuning value, for display in editors and reports.</summary>
    public enum TuneUnit
    {
        /// <summary>Dimensionless amount or blend, normally 0..1.</summary>
        Ratio,
        /// <summary>Logical pixels.</summary>
        Pixels,
        /// <summary>Cycles per second.</summary>
        Hertz,
        /// <summary>A discrete mode index (see the constants of the owning module).</summary>
        Mode,
        /// <summary>A plain number without a unit.</summary>
        Plain,
    }

    /// <summary>One declared tuning key. Immutable.</summary>
    public sealed class TuneKeyDef
    {
        public string Id { get; }
        public string Label { get; }
        public string Description { get; }
        public TuneUnit Unit { get; }
        public double Min { get; }
        public double Max { get; }
        /// <summary>Module that reads the key (documentation; not enforced).</summary>
        public string Reader { get; }

        internal TuneKeyDef(string id, string label, string description, TuneUnit unit, double min, double max, string reader)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A tuning key needs an id.", nameof(id));
            Id = id;
            Label = label;
            Description = description;
            Unit = unit;
            Min = min;
            Max = max;
            Reader = reader;
        }

        public string UnitSuffix => Unit switch
        {
            TuneUnit.Pixels => " px",
            TuneUnit.Hertz => " Hz",
            _ => string.Empty,
        };

        /// <summary>Null when the value is acceptable, otherwise a readable problem description.</summary>
        public string? Problem(double value)
        {
            if (double.IsNaN(value)) return $"'{Id}' is NaN";
            if (double.IsInfinity(value)) return $"'{Id}' is infinite";
            if (value < Min) return $"'{Id}' is {Format(value)}, below the minimum of {Format(Min)}";
            if (value > Max) return $"'{Id}' is {Format(value)}, above the maximum of {Format(Max)}";
            return null;
        }

        public string Format(double value) =>
            value.ToString("0.###", CultureInfo.InvariantCulture) + UnitSuffix;

        /// <summary>Documented range, e.g. "0 - 400 px".</summary>
        public string RangeText() => Format(Min) + " - " + Format(Max);

        public override string ToString() => Id;
    }

    public static class TuneKeys
    {
        private static readonly List<TuneKeyDef> AllKeys = new List<TuneKeyDef>();
        private static readonly Dictionary<string, int> Index = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>
        /// Relaxes the write check so a third party extension can use its own keys. Core and the
        /// shipped families always use declared keys; turn this on only if you cannot declare yours.
        /// </summary>
        public static bool AllowUnknown { get; set; }

        static TuneKeys()
        {
            Add("action.armSide", "Action arm side",
                "Which arm leads a two armed action: -1 for the left arm, 1 for the right, 0 for a symmetric move. Scales the body twist that accompanies the action.",
                TuneUnit.Ratio, -1, 1, "Behaviors");
            Add("flight.flapHz", "Flap frequency",
                "Wingbeats per second while flying. Insects beat fastest, then bats, then birds; large fliers are slowest.",
                TuneUnit.Hertz, 0.1, 20, "FlightLocomotion");
            Add("flight.hover", "Hovering flight",
                "1 for a flier that hovers on the spot (insects, hummingbirds), 0 for one that must keep moving forward.",
                TuneUnit.Ratio, 0, 1, "FlightLocomotion");
            Add("float.bob", "Float bob",
                "Vertical bobbing amplitude of a hovering body such as a jellyfish or a wisp.",
                TuneUnit.Pixels, 0, 200, "FloatLocomotion");
            Add("float.pulse", "Float pulse",
                "Above 0.5 the floater drives itself with a bell pulse (jellyfish) instead of gliding.",
                TuneUnit.Ratio, 0, 1, "FloatLocomotion");
            Add("gait.gallop", "Gallop amount",
                "Strength of the gallop gait blend at high run speeds. 0 removes the gallop, 1 is the full four beat gallop.",
                TuneUnit.Ratio, 0, 2, "LeggedLocomotion");
            Add("gait.runDuty", "Run stance duty",
                "Fraction of a stride a foot stays planted while running. Lower values leave the ground longer, as in a sprint.",
                TuneUnit.Ratio, 0.05, 0.95, "LeggedLocomotion");
            Add("gait.walkDuty", "Walk stance duty",
                "Fraction of a stride a foot stays planted while walking. High values keep several feet down, as in a slow sprawl.",
                TuneUnit.Ratio, 0.05, 0.95, "LeggedLocomotion");
            Add("hop.height", "Hop height",
                "Peak height of a hop above the ground.",
                TuneUnit.Pixels, 0, 400, "HopLocomotion");
            Add("hop.length", "Hop distance",
                "Horizontal distance covered by one hop.",
                TuneUnit.Pixels, 0, 400, "HopLocomotion");
            Add("idle.jaw", "Resting jaw opening",
                "Jaw opening a creature keeps while idle, from 0 to 1 of its maximum. Gives maws and anglerfish their permanently open mouth; it closes while sleeping.",
                TuneUnit.Ratio, 0, 1, "Behaviors");
            Add("rest.bodyHeight", "Rest body height",
                "Height of the body above the ground while resting: how far a lying, perching or coiled creature sinks.",
                TuneUnit.Pixels, 0, 400, "RigDriver");
            Add("serpent.amplitude", "Serpentine amplitude",
                "Sideways amplitude of the travelling body wave of a snake or worm.",
                TuneUnit.Pixels, 0, 400, "SerpentineLocomotion");
            Add("serpent.raise", "Serpentine raise",
                "Height the head is lifted above the ground while travelling.",
                TuneUnit.Pixels, 0, 400, "SerpentineLocomotion");
            Add("serpent.raiseLength", "Serpentine raised length",
                "Length of the body section that participates in the raised pose.",
                TuneUnit.Pixels, 0, 400, "SerpentineLocomotion");
            Add("serpent.rear", "Serpentine rear up",
                "0 to 1 amount of rearing up while standing still. High values give a cobra or a sandworm its tower.",
                TuneUnit.Ratio, 0, 1, "SerpentineLocomotion");
            Add("serpent.style", "Serpentine mode",
                "Mode index of the serpentine module: see SerpentineLocomotion.Lateral and Rectilinear.",
                TuneUnit.Mode, 0, 16, "SerpentineLocomotion");
            Add("serpent.wavelength", "Serpentine wavelength",
                "Length of one full period of the body wave. Shorter waves look more frantic.",
                TuneUnit.Pixels, 0, 800, "SerpentineLocomotion");
            Add("swim.bob", "Swim bob",
                "Vertical bobbing amplitude of a swimmer in the water column.",
                TuneUnit.Pixels, 0, 200, "SwimLocomotion");
            Add("swim.style", "Swim mode",
                "Mode index of the swim module: see SwimLocomotion.Carangiform, Anguilliform and Rajiform.",
                TuneUnit.Mode, 0, 16, "SwimLocomotion");
            Add("tail.gravity", "Tail gravity",
                "Spring gravity pulling a tail chain down. Swimmers and fliers set it near 0 so the tail floats instead of hanging.",
                TuneUnit.Plain, 0, 400, "RigDriver");
        }

        /// <summary>Every declared key, in declaration order (alphabetical by id).</summary>
        public static IReadOnlyList<TuneKeyDef> All => AllKeys;

        public static int Count => AllKeys.Count;

        /// <summary>Declares a key. Throws on a duplicate id or an empty range.</summary>
        public static TuneKeyDef Add(string id, string label, string description, TuneUnit unit, double min, double max, string reader)
        {
            if (Index.ContainsKey(id)) throw new InvalidOperationException($"Tuning key '{id}' is declared twice.");
            if (!(min < max)) throw new ArgumentException($"Tuning key '{id}' needs min < max, got {min} and {max}.", nameof(min));
            var def = new TuneKeyDef(id, label, description, unit, min, max, reader);
            Index[id] = AllKeys.Count;
            AllKeys.Add(def);
            return def;
        }

        public static bool IsKnown(string id) => id != null && Index.ContainsKey(id);

        public static bool TryGet(string id, out TuneKeyDef def)
        {
            if (id != null && Index.TryGetValue(id, out int i))
            {
                def = AllKeys[i];
                return true;
            }
            def = null!;
            return false;
        }

        public static TuneKeyDef Get(string id)
        {
            if (!TryGet(id, out var def)) throw new KeyNotFoundException($"Unknown tuning key '{id}'.{Suggestion(id)}");
            return def;
        }

        /// <summary>Throws when the key is unknown or the value lies outside its declared range.</summary>
        public static void Check(string id, double value)
        {
            if (!TryGet(id, out var def)) throw new KeyNotFoundException($"Unknown tuning key '{id}'.{Suggestion(id)}");
            string? problem = def.Problem(value);
            if (problem != null)
                throw new ArgumentOutOfRangeException(nameof(value), problem + $" (declared range {def.RangeText()}, read by {def.Reader}).");
        }

        /// <summary>Collects every problem of a set of values. Empty when all of them are fine.</summary>
        public static List<string> ValidateAll(IEnumerable<KeyValuePair<string, double>> values)
        {
            var problems = new List<string>();
            foreach (var kv in values)
            {
                if (!TryGet(kv.Key, out var def)) problems.Add($"unknown key '{kv.Key}'.{Suggestion(kv.Key)}");
                else
                {
                    string? problem = def.Problem(kv.Value);
                    if (problem != null) problems.Add(problem);
                }
            }
            return problems;
        }

        /// <summary>A "did you mean" hint for an unknown key, or an empty string when nothing is close.</summary>
        public static string Suggestion(string id)
        {
            if (string.IsNullOrEmpty(id)) return " See TuneKeys.All for the declared keys.";
            string? best = null;
            int bestCost = int.MaxValue;
            foreach (var def in AllKeys)
            {
                int cost = Distance(id, def.Id);
                if (cost < bestCost) { bestCost = cost; best = def.Id; }
            }
            // only suggest when the typo is plausible: at most a third of the key differing
            if (best == null || bestCost > Math.Max(2, best.Length / 3)) return " See TuneKeys.All for the declared keys.";
            return $" Did you mean '{best}'?";
        }

        /// <summary>Levenshtein distance, used only for error messages.</summary>
        private static int Distance(string a, string b)
        {
            int[] previous = new int[b.Length + 1];
            int[] current = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) previous[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                current[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    int del = previous[j] + 1;
                    int ins = current[j - 1] + 1;
                    int sub = previous[j - 1] + cost;
                    int m = del < ins ? del : ins;
                    current[j] = m < sub ? m : sub;
                }
                var swap = previous;
                previous = current;
                current = swap;
            }
            return previous[b.Length];
        }

        /// <summary>Readable listing of every declared key, for documents and tools.</summary>
        public static string Describe()
        {
            var sb = new StringBuilder();
            sb.Append(AllKeys.Count).Append(" tuning keys\n");
            foreach (var d in AllKeys)
                sb.Append("  ").Append(d.Id.PadRight(24)).Append(d.RangeText().PadRight(14))
                  .Append(d.Reader.PadRight(22)).Append(d.Label).Append('\n');
            return sb.ToString();
        }
    }
}
