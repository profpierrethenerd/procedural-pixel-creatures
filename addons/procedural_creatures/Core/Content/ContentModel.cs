// ---------------------------------------------------------------------------
// SHARED: used by both the workshop editor and the test area.
// ---------------------------------------------------------------------------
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
        private readonly Dictionary<string, string> _fixedChoices;
        private readonly Dictionary<string, double> _chances;

        public ArchetypeData(string id, Dictionary<string, double> values,
            Dictionary<string, WeightedChoice> choices, Dictionary<string, double>? spreads = null,
            Dictionary<string, string>? fixedChoices = null, Dictionary<string, double>? chances = null)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            _values = values ?? throw new ArgumentNullException(nameof(values));
            _choices = choices ?? throw new ArgumentNullException(nameof(choices));
            _spreads = spreads ?? new Dictionary<string, double>(StringComparer.Ordinal);
            _fixedChoices = fixedChoices ?? new Dictionary<string, string>(StringComparer.Ordinal);
            _chances = chances ?? new Dictionary<string, double>(StringComparer.Ordinal);
        }

        public string Id { get; }

        /// <summary>Gene id to centre value. Ordered as declared in the pack.</summary>
        public IReadOnlyDictionary<string, double> Values => _values;

        /// <summary>Gene id to weighted option distribution.</summary>
        public IReadOnlyDictionary<string, WeightedChoice> Choices => _choices;

        /// <summary>Gene id to sampling spread override (empty when the pack does not override any).</summary>
        public IReadOnlyDictionary<string, double> Spreads => _spreads;

        /// <summary>Gene id to the option every creature of this archetype gets (no random draw).</summary>
        public IReadOnlyDictionary<string, string> FixedChoices => _fixedChoices;

        /// <summary>Named independent chances (0..1) the family's sampling rolls, e.g. "shield".</summary>
        public IReadOnlyDictionary<string, double> Chances => _chances;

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

        public bool HasFixedChoice(string geneId) => _fixedChoices.ContainsKey(geneId);

        /// <summary>The fixed option of a gene, or the fallback when the pack does not define one.</summary>
        public string FixedChoice(string geneId, string fallback) =>
            _fixedChoices.TryGetValue(geneId, out var o) ? o : fallback;

        /// <summary>The fixed option of a gene. Throws when the pack does not define one.</summary>
        public string FixedChoice(string geneId)
        {
            if (!_fixedChoices.TryGetValue(geneId, out var o))
                throw new KeyNotFoundException($"Archetype '{Id}' does not define a fixed option for gene '{geneId}'.");
            return o;
        }

        public bool HasChance(string name) => _chances.ContainsKey(name);

        /// <summary>A named chance, or the fallback when the pack does not define it.</summary>
        public double Chance(string name, double fallback) =>
            _chances.TryGetValue(name, out double v) ? v : fallback;

        /// <summary>A named chance. Throws when the pack does not define it.</summary>
        public double Chance(string name)
        {
            if (!_chances.TryGetValue(name, out double v))
                throw new KeyNotFoundException(
                    $"Archetype '{Id}' does not define the chance '{name}'. Add it to the archetype's \"chances\" object in the content pack.");
            return v;
        }

        public override string ToString() =>
            $"{Id} ({_values.Count} values, {_choices.Count} choices, {_fixedChoices.Count} fixed, {_chances.Count} chances)";
    }

    /// <summary>
    /// One coat of a style hint list: either a known coat library id ("green") or a custom coat
    /// described inline as [id, weight, hue, spread, satMin, satMax, valueMin, valueMax]. Writing
    /// either form is lossless; the writer emits the short pair form for library coats whose ranges
    /// still match the library and the full form for everything else.
    /// </summary>
    public readonly struct CoatSpec
    {
        public string Id { get; }
        public double Weight { get; }
        public double Hue { get; }
        public double HueSpread { get; }
        public double SatMin { get; }
        public double SatMax { get; }
        public double ValueMin { get; }
        public double ValueMax { get; }
        /// <summary>True when the pack wrote the short [id, weight] form for a known coat.</summary>
        public bool IsLibraryShort { get; }

        public CoatSpec(CoatPrior coat, bool isLibraryShort)
        {
            Id = coat.Id; Weight = coat.Weight; Hue = coat.Hue; HueSpread = coat.HueSpread;
            SatMin = coat.SatMin; SatMax = coat.SatMax; ValueMin = coat.ValueMin; ValueMax = coat.ValueMax;
            IsLibraryShort = isLibraryShort;
        }

        public CoatPrior ToPrior() => new CoatPrior(Id, Weight, Hue, HueSpread, SatMin, SatMax, ValueMin, ValueMax);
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
        /// <summary>Coats with weights, in sampling order. Null = not specified.</summary>
        public IReadOnlyList<CoatSpec>? CoatWeights { get; }
        /// <summary>Preferred hue centres (hue, spread, weight). Null = not specified.</summary>
        public IReadOnlyList<(double Hue, double Spread, double Weight)>? HueCentres { get; }
        public IReadOnlyDictionary<string, double>? Materials { get; }
        public IReadOnlyDictionary<string, double>? Patterns { get; }
        public IReadOnlyDictionary<string, double>? Accents { get; }
        public IReadOnlyDictionary<string, double>? Schemes { get; }

        public StyleHintData(
            IReadOnlyDictionary<string, double> numbers,
            IReadOnlyList<CoatSpec>? coatWeights = null,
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
                hints.Coats = CoatWeights.Select(c => c.ToPrior()).ToArray();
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

        /// <summary>Every coat of a hints object as a spec; library coats stay in short form.</summary>
        public static List<CoatSpec> CoatsOf(FamilyStyleHints h)
        {
            var list = new List<CoatSpec>();
            foreach (var c in h.Coats) list.Add(new CoatSpec(c, MatchesLibrary(c)));
            return list;
        }

        /// <summary>True when a coat's ranges are exactly the library coat of the same id.</summary>
        public static bool MatchesLibrary(CoatPrior c)
        {
            if (!Coats.IsKnown(c.Id)) return false;
            var lib = Coats.ById(c.Id, 0);
            return lib.Hue == c.Hue && lib.HueSpread == c.HueSpread &&
                   lib.SatMin == c.SatMin && lib.SatMax == c.SatMax &&
                   lib.ValueMin == c.ValueMin && lib.ValueMax == c.ValueMax;
        }

        /// <summary>The complete hints as a delta (every field set). Used to write a base block.</summary>
        public static StyleHintData FromHints(FamilyStyleHints h)
        {
            var numbers = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var name in ScalarNames) numbers[name] = GetScalar(h, name);
            var coats = CoatsOf(h);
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
            var newCoats = CoatsOf(value);
            var refCoats = CoatsOf(reference);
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

    /// <summary>
    /// The post sampling adjustments of one family, applied by <c>AdjustSample</c> after the colour,
    /// pattern and motion streams have run. Palettes are the weighted HSV tables a family draws its
    /// extra colour genes from (biped cloth dyes and hair, plantfolk caps and leaves); steps are
    /// named rules that rewrite a gene when the sampled option of a gating gene matches. A step that
    /// gates on a chance gene rolls the archetype's own chance table entry of the step's name first
    /// and only then tests the sampled option, which is exactly the order the old code rolled its dice.
    /// </summary>
    public sealed class AdjustmentsData
    {
        /// <summary>Palette name to its weighted HSV entries, in sampling order.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<HsvEntry>> Palettes { get; }
        /// <summary>Post-sampling steps, in application order.</summary>
        public IReadOnlyList<AdjustmentStep> Steps { get; }

        public AdjustmentsData(
            IReadOnlyDictionary<string, IReadOnlyList<HsvEntry>> palettes,
            IReadOnlyList<AdjustmentStep>? steps = null)
        {
            Palettes = palettes ?? throw new ArgumentNullException(nameof(palettes));
            Steps = steps ?? Array.Empty<AdjustmentStep>();
        }

        /// <summary>No adjustments: every pack can omit the block.</summary>
        public static readonly AdjustmentsData Empty =
            new AdjustmentsData(new Dictionary<string, IReadOnlyList<HsvEntry>>(StringComparer.Ordinal));

        /// <summary>One weighted palette entry: a hue centre plus saturation and value ranges.</summary>
        public sealed class HsvEntry
        {
            public double Hue { get; }
            public double SatMin { get; }
            public double SatMax { get; }
            public double ValMin { get; }
            public double ValMax { get; }
            public double Weight { get; }

            public HsvEntry(double hue, double satMin, double satMax, double valMin, double valMax, double weight)
            {
                Hue = hue; SatMin = satMin; SatMax = satMax; ValMin = valMin; ValMax = valMax; Weight = weight;
            }
        }

        /// <summary>
        /// One post sampling rule, keyed by name. <see cref="Gene"/> is the gating gene whose sampled
        /// option is tested, <see cref="When"/> the comma separated option ids that match (a leading
        /// "!" negates one term), and <see cref="Then"/> the option written back into
        /// <see cref="TargetGene"/> (the gating gene when empty). An empty "when" matches every
        /// sampled option; an empty "gene" applies unconditionally.
        /// </summary>
        public sealed class AdjustmentStep
        {
            /// <summary>Step name: "staffRobe", "crownMetal", "glowcap", ...</summary>
            public string Name { get; }
            /// <summary>The gene whose sampled option gates the step. Empty = applies unconditionally.</summary>
            public string Gene { get; }
            /// <summary>Chance entry of the archetype to roll before testing. Empty = no roll.</summary>
            public string ChanceKey { get; }
            /// <summary>Comma separated option ids of the gating gene that match; "!" negates a term.</summary>
            public string When { get; }
            /// <summary>The option written back when the step fires.</summary>
            public string Then { get; }
            /// <summary>Gene written into when the step fires. Empty = the gating gene.</summary>
            public string TargetGene { get; }
            /// <summary>Fixed fallback probability when the pack defines no chance entry.</summary>
            public double Chance { get; }

            public AdjustmentStep(string name, string gene = "", string chanceKey = "", string when = "", string then = "",
                double chance = 0, string targetGene = "")
            {
                Name = name ?? throw new ArgumentNullException(nameof(name));
                Gene = gene ?? ""; ChanceKey = chanceKey ?? ""; When = when ?? ""; Then = then ?? "";
                Chance = chance; TargetGene = targetGene ?? "";
            }
        }

        public bool HasPalette(string name) => Palettes.ContainsKey(name);

        /// <summary>The entries of a palette. Throws when the pack does not define it.</summary>
        public IReadOnlyList<HsvEntry> Palette(string name)
        {
            if (!Palettes.TryGetValue(name, out var entries))
                throw new KeyNotFoundException(
                    $"Content pack defines no adjustment palette '{name}'. Palettes: {string.Join(", ", Palettes.Keys)}.");
            return entries;
        }

        public AdjustmentStep? Step(string name)
        {
            foreach (var step in Steps) if (step.Name == name) return step;
            return null;
        }

        /// <summary>An adjustment step. Throws when the pack does not define it.</summary>
        public AdjustmentStep RequireStep(string name) =>
            Step(name) ?? throw new KeyNotFoundException($"Content pack defines no adjustment step '{name}'.");

        /// <summary>All steps with this name, in pack order.</summary>
        public IEnumerable<AdjustmentStep> StepsNamed(string name)
        {
            foreach (var step in Steps) if (step.Name == name) yield return step;
        }

        /// <summary>
        /// True when a "when" condition holds for the option at the given index of a gene.
        /// The condition names option ids separated by commas, a leading "!" negates a term
        /// ("!golem, !yeti" = neither). An empty condition matches everything.
        /// </summary>
        public static bool MatchesOption(IReadOnlyList<string> optionIds, string when, int optionIndex)
        {
            foreach (var term in when.Split(','))
            {
                string t = term.Trim();
                if (t.Length == 0) continue;
                bool neg = t[0] == '!';
                string name = neg ? t.Substring(1) : t;
                bool hit = false;
                for (int i = 0; i < optionIds.Count; i++)
                    if (optionIds[i] == name) { hit = optionIndex == i; break; }
                if (neg == hit) return false;
            }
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
            Dictionary<string, StyleHintData>? archetypeHints = null,
            IReadOnlyList<string>? chanceGenes = null,
            AdjustmentsData? adjustments = null)
        {
            FamilyId = familyId;
            Source = source;
            DisplayName = displayName;
            Description = description;
            ScalarGenes = scalarGenes;
            ChoiceGenes = choiceGenes;
            ChanceGenes = chanceGenes ?? Array.Empty<string>();
            _archetypes = archetypes;
            BaseHints = baseHints;
            _archetypeHints = archetypeHints ?? new Dictionary<string, StyleHintData>(StringComparer.Ordinal);
            _mergedHints = new Dictionary<string, StyleHintData>(StringComparer.Ordinal);
            foreach (var kv in _archetypeHints) _mergedHints[kv.Key] = baseHints.Over(kv.Value);
            Adjustments = adjustments ?? AdjustmentsData.Empty;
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
        /// <summary>Genes every archetype must supply a fixed option for (no random draw).</summary>
        public IReadOnlyList<string> ChanceGenes { get; }
        /// <summary>Style hints shared by all archetypes.</summary>
        public StyleHintData BaseHints { get; }

        /// <summary>Post sampling colour palettes and steps (empty for packs that do not define any).</summary>
        public AdjustmentsData Adjustments { get; private set; }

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
