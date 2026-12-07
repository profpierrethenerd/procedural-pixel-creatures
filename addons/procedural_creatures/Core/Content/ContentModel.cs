// Procedural Pixel Creatures - the parsed, validated shape of a content pack.
//
// A content pack carries the sampling data of one family: the archetype priors (the centre value of
// every anatomy gene per archetype, plus the weighted option distributions) and the style hints that
// steer colour, pattern and motion sampling. This file is the in-memory form of that data: plain
// fields and small immutable structures, built once at load time and only read afterwards.
//
// Deliberately not indexed or flattened: a genome is sampled once per creature and the result is
// cached by CreatureFactory, so sampling is a cold path. Nothing here is read per frame, per step or
// per pixel, which is why readability wins over micro-optimisation. See docs/CONTENT.md.
//
// Note on ordering: Rng.Weighted walks a weight list and subtracts cumulatively, so the ORDER of a
// weighted choice decides which option a random draw picks. Option order is therefore part of the
// result of sampling, and is preserved exactly as written in the pack.

using System;
using System.Collections.Generic;
using System.Linq;
using PixelCreatures.Core.Genetics;

namespace PixelCreatures.Core.Content
{
    /// <summary>Raised when a content pack cannot be parsed or fails validation.</summary>
    public sealed class ContentException : Exception
    {
        /// <summary>Where the pack came from (a path or a label), for the error message.</summary>
        public string Origin { get; }
        public IReadOnlyList<string> Problems { get; }

        public ContentException(string origin, IReadOnlyList<string> problems)
            : base($"{origin}: {problems.Count} problem(s) in the content pack:\n  - " + string.Join("\n  - ", problems))
        {
            Origin = origin;
            Problems = problems;
        }
    }

    /// <summary>A weighted choice of gene options, in sampling order.</summary>
    public sealed class WeightedChoice
    {
        public string GeneId { get; }
        /// <summary>Option ids in sampling order. The order is significant (see the file header).</summary>
        public IReadOnlyList<string> OptionIds { get; }
        public IReadOnlyList<double> Weights { get; }

        public WeightedChoice(string geneId, IReadOnlyList<string> optionIds, IReadOnlyList<double> weights)
        {
            if (optionIds.Count != weights.Count)
                throw new ArgumentException($"'{geneId}': {optionIds.Count} options but {weights.Count} weights.");
            GeneId = geneId;
            OptionIds = optionIds;
            Weights = weights;
        }

        public int Count => OptionIds.Count;
        public bool IsEmpty => OptionIds.Count == 0;
        public double Weight(int index) => Weights[index];

        public override string ToString() => $"{GeneId} ({Count} options)";
    }

    /// <summary>The sampling data of a single archetype.</summary>
    public sealed class ArchetypeData
    {
        private readonly Dictionary<string, double> _values;
        private readonly Dictionary<string, double> _spreads;
        private readonly Dictionary<string, WeightedChoice> _choices;

        public ArchetypeData(string id, Dictionary<string, double> values,
            Dictionary<string, WeightedChoice> choices, Dictionary<string, double>? spreads = null)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            _values = values ?? throw new ArgumentNullException(nameof(values));
            _choices = choices ?? throw new ArgumentNullException(nameof(choices));
            _spreads = spreads ?? new Dictionary<string, double>(StringComparer.Ordinal);
        }

        public string Id { get; }

        /// <summary>Gene id to centre value. Ordered as declared in the pack.</summary>
        public IReadOnlyDictionary<string, double> Values => _values;

        /// <summary>Gene id to weighted option distribution.</summary>
        public IReadOnlyDictionary<string, WeightedChoice> Choices => _choices;

        /// <summary>Gene id to sampling spread override (empty when the pack does not override any).</summary>
        public IReadOnlyDictionary<string, double> Spreads => _spreads;

        public bool HasValue(string geneId) => _values.ContainsKey(geneId);

        /// <summary>Centre value of a gene, or the fallback when the pack does not define it.</summary>
        public double Value(string geneId, double fallback) =>
            _values.TryGetValue(geneId, out double v) ? v : fallback;

        /// <summary>Centre value of a gene. Throws when the pack does not define it.</summary>
        public double Value(string geneId)
        {
            if (!_values.TryGetValue(geneId, out double v))
                throw new KeyNotFoundException($"Archetype '{Id}' does not define a value for gene '{geneId}'.");
            return v;
        }

        /// <summary>Sampling spread of a gene, or the fallback when the pack does not override it.</summary>
        public double Spread(string geneId, double fallback) =>
            _spreads.TryGetValue(geneId, out double v) ? v : fallback;

        /// <summary>The weighted options of a gene, or null when the pack does not define them.</summary>
        public WeightedChoice? Choice(string geneId) =>
            _choices.TryGetValue(geneId, out var c) ? c : null;

        public override string ToString() => $"{Id} ({_values.Count} values, {_choices.Count} choices)";
    }

    /// <summary>
    /// A partial set of style hints. Fields left unset keep whatever they were merged into, which is
    /// how a pack shares one base block between archetypes: a base block plus a per archetype delta is
    /// exactly the "base hints, then override for this archetype" structure the families used in code.
    /// </summary>
    public sealed class StyleHintData
    {
        /// <summary>Scalar hints by FamilyStyleHints field name (socksChance, energyMin, ...).</summary>
        public IReadOnlyDictionary<string, double> Numbers { get; }
        /// <summary>Coat ids with weights, in sampling order. Null = not specified.</summary>
        public IReadOnlyList<(string Coat, double Weight)>? CoatWeights { get; }
        /// <summary>Preferred hue centres (hue, spread, weight). Null = not specified.</summary>
        public IReadOnlyList<(double Hue, double Spread, double Weight)>? HueCentres { get; }
        public IReadOnlyDictionary<string, double>? Materials { get; }
        public IReadOnlyDictionary<string, double>? Patterns { get; }
        public IReadOnlyDictionary<string, double>? Accents { get; }
        public IReadOnlyDictionary<string, double>? Schemes { get; }

        public StyleHintData(
            IReadOnlyDictionary<string, double> numbers,
            IReadOnlyList<(string Coat, double Weight)>? coatWeights = null,
            IReadOnlyList<(double Hue, double Spread, double Weight)>? hueCentres = null,
            IReadOnlyDictionary<string, double>? materials = null,
            IReadOnlyDictionary<string, double>? patterns = null,
            IReadOnlyDictionary<string, double>? accents = null,
            IReadOnlyDictionary<string, double>? schemes = null)
        {
            Numbers = numbers;
            CoatWeights = coatWeights;
            HueCentres = hueCentres;
            Materials = materials;
            Patterns = patterns;
            Accents = accents;
            Schemes = schemes;
        }

        /// <summary>An empty delta that changes nothing.</summary>
        public static readonly StyleHintData Empty = new StyleHintData(new Dictionary<string, double>(StringComparer.Ordinal));

        /// <summary>
        /// This delta laid over a base: every field set here wins, the rest comes from the base. Doing
        /// this once at load time means a sample applies a single hint set instead of two.
        /// </summary>
        public StyleHintData Over(StyleHintData child)
        {
            var numbers = new Dictionary<string, double>(Numbers, StringComparer.Ordinal);
            foreach (var kv in child.Numbers) numbers[kv.Key] = kv.Value;
            return new StyleHintData(numbers,
                child.CoatWeights ?? CoatWeights,
                child.HueCentres ?? HueCentres,
                child.Materials ?? Materials,
                child.Patterns ?? Patterns,
                child.Accents ?? Accents,
                child.Schemes ?? Schemes);
        }

        /// <summary>Every scalar hint name a pack may set, in a stable order.</summary>
        public static readonly string[] ScalarNames =
        {
            "socksChance", "maskChance", "piebaldChance", "glowChance",
            "saturationMin", "saturationMax", "valueMin", "valueMax",
            "countershadeMin", "countershadeMax", "energyMin", "energyMax", "weightMin", "weightMax",
        };

        public bool IsEmpty =>
            Numbers.Count == 0 && CoatWeights == null && HueCentres == null &&
            Materials == null && Patterns == null && Accents == null && Schemes == null;

        /// <summary>Writes this delta onto a hints object. Unset fields are left untouched.</summary>
        public void ApplyTo(FamilyStyleHints hints)
        {
            foreach (var kv in Numbers) SetScalar(hints, kv.Key, kv.Value);
            if (CoatWeights != null)
                hints.Coats = CoatWeights.Select(c => Coats.ById(c.Coat, c.Weight)).ToArray();
            if (HueCentres != null)
                hints.Hues = HueCentres.Select(h => (h.Hue, h.Spread, h.Weight)).ToArray();
            if (Materials != null) hints.Materials = new Dictionary<string, double>(Materials);
            if (Patterns != null) hints.Patterns = new Dictionary<string, double>(Patterns);
            if (Accents != null) hints.Accents = new Dictionary<string, double>(Accents);
            if (Schemes != null) hints.Schemes = new Dictionary<string, double>(Schemes);
        }

        /// <summary>Reads one scalar hint field. Throws on an unknown name.</summary>
        public static double GetScalar(FamilyStyleHints hints, string name) => name switch
        {
            "socksChance" => hints.SocksChance,
            "maskChance" => hints.MaskChance,
            "piebaldChance" => hints.PiebaldChance,
            "glowChance" => hints.GlowChance,
            "saturationMin" => hints.SaturationMin,
            "saturationMax" => hints.SaturationMax,
            "valueMin" => hints.ValueMin,
            "valueMax" => hints.ValueMax,
            "countershadeMin" => hints.CountershadeMin,
            "countershadeMax" => hints.CountershadeMax,
            "energyMin" => hints.EnergyMin,
            "energyMax" => hints.EnergyMax,
            "weightMin" => hints.WeightMin,
            "weightMax" => hints.WeightMax,
            _ => throw new ArgumentException($"Unknown style hint '{name}'. Known: {string.Join(", ", ScalarNames)}."),
        };

        /// <summary>Writes one scalar hint field. Throws on an unknown name.</summary>
        public static void SetScalar(FamilyStyleHints hints, string name, double value)
        {
            switch (name)
            {
                case "socksChance": hints.SocksChance = value; break;
                case "maskChance": hints.MaskChance = value; break;
                case "piebaldChance": hints.PiebaldChance = value; break;
                case "glowChance": hints.GlowChance = value; break;
                case "saturationMin": hints.SaturationMin = value; break;
                case "saturationMax": hints.SaturationMax = value; break;
                case "valueMin": hints.ValueMin = value; break;
                case "valueMax": hints.ValueMax = value; break;
                case "countershadeMin": hints.CountershadeMin = value; break;
                case "countershadeMax": hints.CountershadeMax = value; break;
                case "energyMin": hints.EnergyMin = value; break;
                case "energyMax": hints.EnergyMax = value; break;
                case "weightMin": hints.WeightMin = value; break;
                case "weightMax": hints.WeightMax = value; break;
                default: throw new ArgumentException($"Unknown style hint '{name}'. Known: {string.Join(", ", ScalarNames)}.");
            }
        }

        public static bool IsKnownScalar(string name)
        {
            foreach (var n in ScalarNames) if (n == name) return true;
            return false;
        }

        /// <summary>The complete hints as a delta (every field set). Used to write a base block.</summary>
        public static StyleHintData FromHints(FamilyStyleHints h)
        {
            var numbers = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var name in ScalarNames) numbers[name] = GetScalar(h, name);
            var coats = h.Coats.Select(c => (c.Id, c.Weight)).ToList();
            var hues = h.Hues.Select(x => (x.hue, x.spread, x.weight)).ToList();
            return new StyleHintData(numbers,
                coats.Count > 0 ? coats : null,
                hues.Count > 0 ? hues : null,
                new Dictionary<string, double>(h.Materials),
                new Dictionary<string, double>(h.Patterns),
                new Dictionary<string, double>(h.Accents),
                new Dictionary<string, double>(h.Schemes));
        }

        /// <summary>
        /// Only the fields of 'value' that differ from 'reference'. This is what keeps a pack readable:
        /// the base block carries what all archetypes share and each archetype carries its differences.
        /// </summary>
        public static StyleHintData Delta(FamilyStyleHints reference, FamilyStyleHints value)
        {
            var numbers = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var name in ScalarNames)
            {
                double a = GetScalar(reference, name);
                double b = GetScalar(value, name);
                if (a != b) numbers[name] = b;
            }
            var newCoats = value.Coats.Select(c => (c.Id, c.Weight)).ToList();
            var refCoats = reference.Coats.Select(c => (c.Id, c.Weight)).ToList();
            var newHues = value.Hues.Select(x => (x.hue, x.spread, x.weight)).ToList();
            var refHues = reference.Hues.Select(x => (x.hue, x.spread, x.weight)).ToList();
            return new StyleHintData(numbers,
                SameSequence(refCoats, newCoats) ? null : newCoats,
                SameSequence(refHues, newHues) ? null : newHues,
                SameMap(reference.Materials, value.Materials) ? null : new Dictionary<string, double>(value.Materials),
                SameMap(reference.Patterns, value.Patterns) ? null : new Dictionary<string, double>(value.Patterns),
                SameMap(reference.Accents, value.Accents) ? null : new Dictionary<string, double>(value.Accents),
                SameMap(reference.Schemes, value.Schemes) ? null : new Dictionary<string, double>(value.Schemes));
        }

        private static bool SameSequence<T>(List<T> a, List<T> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!EqualityComparer<T>.Default.Equals(a[i], b[i])) return false;
            return true;
        }

        private static bool SameMap(Dictionary<string, double> a, Dictionary<string, double> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var kv in a)
                if (!b.TryGetValue(kv.Key, out double v) || v != kv.Value) return false;
            return true;
        }
    }

    /// <summary>One family's parsed content pack.</summary>
    public sealed class FamilyContent
    {
        private readonly Dictionary<string, ArchetypeData> _archetypes;
        private readonly Dictionary<string, StyleHintData> _archetypeHints;
        private readonly Dictionary<string, StyleHintData> _mergedHints;

        public FamilyContent(string familyId, string source, string displayName, string description,
            IReadOnlyList<string> scalarGenes, IReadOnlyList<string> choiceGenes,
            Dictionary<string, ArchetypeData> archetypes,
            StyleHintData baseHints,
            Dictionary<string, StyleHintData>? archetypeHints = null)
        {
            FamilyId = familyId;
            Source = source;
            DisplayName = displayName;
            Description = description;
            ScalarGenes = scalarGenes;
            ChoiceGenes = choiceGenes;
            _archetypes = archetypes;
            BaseHints = baseHints;
            _archetypeHints = archetypeHints ?? new Dictionary<string, StyleHintData>(StringComparer.Ordinal);
            // the base and the per archetype delta are merged once here, not on every sample
            _mergedHints = new Dictionary<string, StyleHintData>(StringComparer.Ordinal);
            foreach (var kv in _archetypeHints) _mergedHints[kv.Key] = baseHints.Over(kv.Value);
        }

        public string FamilyId { get; }
        /// <summary>Where the pack was read from, for error messages.</summary>
        public string Source { get; }
        public string DisplayName { get; }
        public string Description { get; }
        /// <summary>Genes every archetype must supply a plain value for.</summary>
        public IReadOnlyList<string> ScalarGenes { get; }
        /// <summary>Genes every archetype must supply a weighted option distribution for.</summary>
        public IReadOnlyList<string> ChoiceGenes { get; }
        /// <summary>Style hints shared by all archetypes.</summary>
        public StyleHintData BaseHints { get; }

        public IReadOnlyList<string> ArchetypeIds => _archetypes.Keys.ToList();
        public int ArchetypeCount => _archetypes.Count;

        /// <summary>The per archetype style hint delta, without the base applied.</summary>
        public StyleHintData HintsDelta(string archetype) =>
            _archetypeHints.TryGetValue(archetype, out var d) ? d : StyleHintData.Empty;

        public bool TryGetArchetype(string id, out ArchetypeData data) => _archetypes.TryGetValue(id, out data!);

        /// <summary>The sampling data of an archetype. Throws when the pack does not define it.</summary>
        public ArchetypeData Archetype(string id)
        {
            if (!_archetypes.TryGetValue(id, out var data))
                throw new KeyNotFoundException(
                    $"Content pack '{Source}' has no archetype '{id}'. It defines: {string.Join(", ", ArchetypeIds)}.");
            return data;
        }

        /// <summary>The style hints of an archetype: the base block with the archetype delta applied.</summary>
        public FamilyStyleHints StyleHints(string archetype)
        {
            var hints = new FamilyStyleHints();
            var merged = _mergedHints.TryGetValue(archetype, out var m) ? m : BaseHints;
            merged.ApplyTo(hints);
            return hints;
        }

        public override string ToString() => $"{FamilyId} ({_archetypes.Count} archetypes) from {Source}";
    }
}
