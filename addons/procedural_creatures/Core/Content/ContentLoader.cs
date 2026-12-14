// ---------------------------------------------------------------------------
// SHARED: used by both the workshop editor and the test area.
// ---------------------------------------------------------------------------
// Procedural Pixel Creatures - reads and validates a content pack.
//
// Validation is strict, and deliberately collects every problem before throwing. A silently ignored
// typo is the whole reason this layer exists: SharedGenes.Set drops a gene id it does not know
// without a word, so a misspelled key in a data file would have done nothing at all. A pack that
// loads here is a pack whose every gene id, option, archetype and coat name is real.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PixelCreatures.Core.Genetics;

namespace PixelCreatures.Core.Content
{
    public static class ContentLoader
    {
        public const string FormatId = "ppc.content";
        public const int FormatVersion = 1;

        /// <summary>Reserved key inside an archetype block: sampling spread overrides.</summary>
        public const string SpreadsKey = "spreads";

        /// <summary>Reserved key inside an archetype block: named independent chances, e.g. "shield".</summary>
        public const string ChancesKey = "chances";

        /// <summary>Reads and validates a pack, then returns it. Throws ContentException listing every problem.</summary>
        public static FamilyContent Load(string json, string source, ICreatureFamily family)
        {
            var problems = new List<string>();
            JsonObject root = ParseObject(json, source, problems);
            var schema = family.Schema;

            string format = ReadString(root, "format", "the document", source, problems) ?? string.Empty;
            if (format != FormatId) problems.Add($"format must be '{FormatId}', found '{(format.Length == 0 ? "(missing)" : format)}'");

            int version = (int)(ReadNumber(root, "formatVersion", "the document", source, problems) ?? 0);
            if (version == 0) { /* already reported */ }
            else if (version > FormatVersion) problems.Add($"formatVersion {version} is newer than this build understands ({FormatVersion})");
            else if (version < 1) problems.Add($"formatVersion must be at least 1, found {version}");

            string familyId = ReadString(root, "family", "the document", source, problems) ?? string.Empty;
            if (familyId.Length > 0 && familyId != family.Id)
                problems.Add($"family is '{familyId}' but the pack is being loaded for family '{family.Id}'");

            if (schema.Contains(SpreadsKey))
                problems.Add($"the schema has a gene named '{SpreadsKey}', which is reserved inside an archetype block");
            if (schema.Contains(ChancesKey))
                problems.Add($"the schema has a gene named '{ChancesKey}', which is reserved inside an archetype block");

            var declaredScalars = ReadGeneList(root, "scalarGenes", source, problems, required: true);
            var declaredChoices = ReadGeneList(root, "choiceGenes", source, problems, required: true);
            var declaredChances = ReadGeneList(root, "chanceGenes", source, problems, required: false);

            // Keep only the entries that are usable. A gene that does not exist, or has the wrong kind,
            // has been reported; dropping it here keeps the archetype pass from tripping over it and
            // keeps the "no value for ..." messages about real genes only.
            var scalarGenes = new List<string>();
            foreach (var id in declaredScalars)
            {
                if (!schema.Contains(id)) { problems.Add($"scalarGenes: '{id}' is not a gene of family '{family.Id}'"); continue; }
                if (schema.Get(id).Kind == GeneKind.Choice) { problems.Add($"scalarGenes: '{id}' is a choice gene; list it under choiceGenes or chanceGenes"); continue; }
                if (declaredChoices.Contains(id)) { problems.Add($"'{id}' is listed as both a scalar and a choice gene"); continue; }
                if (declaredChances.Contains(id)) { problems.Add($"'{id}' is listed as both a scalar and a chance gene"); continue; }
                scalarGenes.Add(id);
            }
            var choiceGenes = new List<string>();
            foreach (var id in declaredChoices)
            {
                if (!schema.Contains(id)) { problems.Add($"choiceGenes: '{id}' is not a gene of family '{family.Id}'"); continue; }
                if (schema.Get(id).Kind != GeneKind.Choice) { problems.Add($"choiceGenes: '{id}' is a {schema.Get(id).Kind} gene; list it under scalarGenes"); continue; }
                if (declaredChances.Contains(id)) { problems.Add($"'{id}' is listed as both a choice and a chance gene"); continue; }
                choiceGenes.Add(id);
            }
            var chanceGenes = new List<string>();
            foreach (var id in declaredChances)
            {
                if (!schema.Contains(id)) { problems.Add($"chanceGenes: '{id}' is not a gene of family '{family.Id}'"); continue; }
                if (schema.Get(id).Kind != GeneKind.Choice) { problems.Add($"chanceGenes: '{id}' is a {schema.Get(id).Kind} gene; only choice genes can be fixed options"); continue; }
                chanceGenes.Add(id);
            }

            var archetypes = new Dictionary<string, ArchetypeData>(StringComparer.Ordinal);
            var knownArchetypes = new List<string>();
            foreach (var a in family.Archetypes) knownArchetypes.Add(a.Id);

            var archetypeNode = root["archetypes"] as JsonObject;
            if (archetypeNode == null)
            {
                problems.Add("'archetypes' is missing or is not an object");
            }
            else
            {
                foreach (var entry in archetypeNode)
                {
                    if (!knownArchetypes.Contains(entry.Key))
                    {
                        problems.Add($"archetypes: '{entry.Key}' is not an archetype of family '{family.Id}' (known: {string.Join(", ", knownArchetypes)})");
                        continue;
                    }
                    var data = ReadArchetype(entry.Key, entry.Value as JsonObject, entry.Key, source, schema, scalarGenes, choiceGenes, chanceGenes, problems);
                    if (data != null) archetypes[entry.Key] = data;
                }
                // every archetype of the family must be described, so that none can silently fall back
                foreach (var id in knownArchetypes)
                    if (!archetypes.ContainsKey(id)) problems.Add($"archetypes: '{id}' is missing; every archetype of the family needs a block");
            }

            var hints = ReadStyleHints(root["styleHints"] as JsonObject, source, problems);
            var adjustments = ReadAdjustments(root["adjustments"] as JsonObject, schema, source, problems);

            if (problems.Count > 0) throw new ContentException(source, problems);

            return new FamilyContent(
                familyId.Length > 0 ? familyId : family.Id,
                source,
                ReadString(root, "displayName", "the document", source, problems) ?? family.DisplayName,
                ReadString(root, "description", "the document", source, problems) ?? family.Description,
                scalarGenes, choiceGenes, archetypes, hints.Base, hints.Archetypes, chanceGenes, adjustments);
        }

        /// <summary>Reads just the 'family' field, so a host can find the right family for a file.</summary>
        public static string PeekFamilyId(string json, string source)
        {
            var problems = new List<string>();
            var root = ParseObject(json, source, problems);
            string id = ReadString(root, "family", "the document", source, problems) ?? string.Empty;
            if (problems.Count > 0) throw new ContentException(source, problems);
            if (id.Length == 0) throw new ContentException(source, new[] { "'family' is missing or empty" });
            return id;
        }

        // ------------------------------------------------------------------ pieces

        private static ArchetypeData? ReadArchetype(string archetypeId, JsonObject? node, string where, string source,
            GeneSchema schema, List<string> scalarGenes, List<string> choiceGenes, List<string> chanceGenes, List<string> problems)
        {
            if (node == null)
            {
                problems.Add($"archetypes.{archetypeId}: expected an object");
                return null;
            }

            var values = new Dictionary<string, double>(StringComparer.Ordinal);
            var choices = new Dictionary<string, WeightedChoice>(StringComparer.Ordinal);
            var spreads = new Dictionary<string, double>(StringComparer.Ordinal);
            var fixedChoices = new Dictionary<string, string>(StringComparer.Ordinal);
            var chances = new Dictionary<string, double>(StringComparer.Ordinal);

            foreach (var entry in node)
            {
                string key = entry.Key;
                string at = $"archetypes.{archetypeId}.{key}";
                if (key == SpreadsKey)
                {
                    if (entry.Value is JsonObject spreadNode)
                    {
                        foreach (var s in spreadNode)
                        {
                            if (!schema.Contains(s.Key)) { problems.Add($"{at}.{s.Key}: not a gene of family '{schema.FamilyId}'"); continue; }
                            if (TryNumber(s.Value, out double sv)) spreads[s.Key] = sv;
                            else problems.Add($"{at}.{s.Key}: expected a number");
                        }
                    }
                    else problems.Add($"{at}: expected an object of gene id to spread");
                    continue;
                }
                if (key == ChancesKey)
                {
                    if (entry.Value is JsonObject chanceNode)
                    {
                        foreach (var s in chanceNode)
                        {
                            if (s.Key.Length == 0) { problems.Add($"{at}: a chance name must not be empty"); continue; }
                            if (TryNumber(s.Value, out double sv) && !double.IsNaN(sv) && !double.IsInfinity(sv) && sv >= 0 && sv <= 1)
                                chances[s.Key] = sv;
                            else problems.Add($"{at}.{s.Key}: expected a probability between 0 and 1");
                        }
                    }
                    else problems.Add($"{at}: expected an object of chance name to probability");
                    continue;
                }

                if (!scalarGenes.Contains(key) && !choiceGenes.Contains(key) && !chanceGenes.Contains(key))
                {
                    problems.Add($"{at}: '{key}' is not listed in scalarGenes, choiceGenes or chanceGenes of this pack");
                    continue;
                }

                if (scalarGenes.Contains(key))
                {
                    if (TryNumber(entry.Value, out double v)) values[key] = v;
                    else problems.Add($"{at}: expected a number");
                }
                else if (chanceGenes.Contains(key))
                {
                    if (TryString(entry.Value, out string? optionId) && optionId != null)
                    {
                        if (schema.Get(key).OptionIndex(optionId) < 0)
                            problems.Add($"{at}: '{optionId}' is not an option of '{key}' (known: {OptionIds(schema.Get(key))})");
                        else fixedChoices[key] = optionId;
                    }
                    else problems.Add($"{at}: expected a single option id string");
                }
                else
                {
                    var choice = ReadChoice(key, entry.Value, at, source, schema, problems);
                    if (choice != null) choices[key] = choice;
                }
            }

            foreach (var gene in scalarGenes)
                if (!values.ContainsKey(gene)) problems.Add($"archetypes.{archetypeId}: no value for scalar gene '{gene}'");
            foreach (var gene in choiceGenes)
                if (!choices.ContainsKey(gene)) problems.Add($"archetypes.{archetypeId}: no options for choice gene '{gene}'");
            foreach (var gene in chanceGenes)
                if (!fixedChoices.ContainsKey(gene)) problems.Add($"archetypes.{archetypeId}: no fixed option for chance gene '{gene}'");

            return new ArchetypeData(archetypeId, values, choices, spreads, fixedChoices, chances);
        }

        private static WeightedChoice? ReadChoice(string geneId, JsonNode? node, string where, string source,
            GeneSchema schema, List<string> problems)
        {
            if (!schema.Contains(geneId))
            {
                problems.Add($"{where}: '{geneId}' is not a gene of family '{schema.FamilyId}'");
                return null;
            }
            var def = schema.Get(geneId);
            var array = node as JsonArray;
            if (array == null)
            {
                problems.Add($"{where}: expected a list of [option, weight] pairs");
                return null;
            }
            var ids = new List<string>();
            var weights = new List<double>();
            if (array.Count == 0) problems.Add($"{where}: the option list is empty");
            for (int i = 0; i < array.Count; i++)
            {
                var pair = array[i] as JsonArray;
                if (pair == null || pair.Count != 2)
                {
                    problems.Add($"{where}[{i}]: expected a pair [option, weight]");
                    continue;
                }
                if (pair[0] is not JsonValue optionValue || !optionValue.TryGetValue(out string? id) || string.IsNullOrEmpty(id))
                {
                    problems.Add($"{where}[{i}]: the option must be a string");
                    continue;
                }
                string optionId = id!;
                if (def.OptionIndex(optionId) < 0)
                {
                    problems.Add($"{where}[{i}]: '{optionId}' is not an option of '{geneId}' (known: {OptionIds(def)})");
                    continue;
                }
                if (!TryNumber(pair[1], out double weight) || double.IsNaN(weight) || double.IsInfinity(weight) || weight < 0)
                {
                    problems.Add($"{where}[{i}]: '{optionId}' needs a finite weight of at least 0");
                    continue;
                }
                if (ids.Contains(optionId)) { problems.Add($"{where}[{i}]: option '{optionId}' is listed twice"); continue; }
                ids.Add(optionId);
                weights.Add(weight);
            }
            double total = 0;
            foreach (var w in weights) total += w;
            if (ids.Count > 0 && total <= 0) problems.Add($"{where}: all weights are zero, so the choice can never be sampled");
            return new WeightedChoice(geneId, ids, weights);
        }

        private sealed class HintsResult
        {
            public StyleHintData Base = StyleHintData.Empty;
            public readonly Dictionary<string, StyleHintData> Archetypes = new Dictionary<string, StyleHintData>(StringComparer.Ordinal);
        }

        private static HintsResult ReadStyleHints(JsonObject? node, string source, List<string> problems)
        {
            var result = new HintsResult();
            if (node == null) return result; // style hints are optional; the family defaults stand
            foreach (var entry in node)
            {
                if (entry.Key == "base")
                {
                    var b = ReadHints(entry.Value as JsonObject, "styleHints.base", source, problems);
                    if (b != null) result.Base = b;
                }
                else if (entry.Key == "archetypes")
                {
                    if (entry.Value is not JsonObject perArch)
                    {
                        problems.Add("styleHints.archetypes: expected an object of archetype id to hints");
                        continue;
                    }
                    foreach (var a in perArch)
                    {
                        var h = ReadHints(a.Value as JsonObject, $"styleHints.archetypes.{a.Key}", source, problems);
                        if (h != null) result.Archetypes[a.Key] = h;
                    }
                }
                else problems.Add($"styleHints.{entry.Key}: expected 'base' or 'archetypes'");
            }
            return result;
        }

        private static StyleHintData? ReadHints(JsonObject? node, string where, string source, List<string> problems)
        {
            if (node == null) { problems.Add($"{where}: expected an object"); return null; }

            var numbers = new Dictionary<string, double>(StringComparer.Ordinal);
            List<CoatSpec>? coats = null;
            List<(double Hue, double Spread, double Weight)>? hues = null;
            Dictionary<string, double>? materials = null, patterns = null, accents = null, schemes = null;

            foreach (var entry in node)
            {
                string key = entry.Key;
                string at = $"{where}.{key}";
                switch (key)
                {
                    case "coats":
                        coats = ReadCoatList(entry.Value, at, problems);
                        break;
                    case "hues":
                        hues = ReadHueList(entry.Value, at, problems);
                        break;
                    case "materials":
                        materials = ReadOptionMap(entry.Value, at, SharedGenes.Materials, problems);
                        break;
                    case "patterns":
                        patterns = ReadOptionMap(entry.Value, at, SharedGenes.Patterns, problems);
                        break;
                    case "accents":
                        accents = ReadOptionMap(entry.Value, at, SharedGenes.Accents, problems);
                        break;
                    case "schemes":
                        schemes = ReadOptionMap(entry.Value, at, SharedGenes.Schemes, problems);
                        break;
                    default:
                        if (!StyleHintData.IsKnownScalar(key))
                        {
                            problems.Add($"{at}: not a style hint (known: {string.Join(", ", StyleHintData.ScalarNames)}, " +
                                         "coats, hues, materials, patterns, accents, schemes)");
                            break;
                        }
                        if (TryNumber(entry.Value, out double v)) numbers[key] = v;
                        else problems.Add($"{at}: expected a number");
                        break;
                }
            }

            return new StyleHintData(numbers, coats, hues, materials, patterns, accents, schemes);
        }

        /// <summary>
        /// Reads coats as specs. Short entries are [id, weight] for a library coat; full entries are
        /// [id, weight, hue, spread, satMin, satMax, valueMin, valueMax] for a custom coat. A full
        /// entry whose ranges exactly match the library coat of the same id is flagged short, so the
        /// writer writes it back in the short form.
        /// </summary>
        private static List<CoatSpec>? ReadCoatList(JsonNode? node, string where, List<string> problems)
        {
            var array = node as JsonArray;
            if (array == null) { problems.Add($"{where}: expected a list of [coat, weight] pairs"); return null; }
            var list = new List<CoatSpec>();
            if (array.Count == 0) problems.Add($"{where}: the list is empty");
            for (int i = 0; i < array.Count; i++)
            {
                var pair = array[i] as JsonArray;
                if (pair == null || (pair.Count != 2 && pair.Count != 8))
                {
                    problems.Add($"{where}[{i}]: expected [id, weight] or [id, weight, hue, spread, satMin, satMax, valueMin, valueMax]");
                    continue;
                }
                if (pair[0] is not JsonValue v || !v.TryGetValue(out string? id) || string.IsNullOrEmpty(id))
                {
                    problems.Add($"{where}[{i}]: the coat must be a string");
                    continue;
                }
                if (!TryNumber(pair[1], out double w) || w < 0)
                {
                    problems.Add($"{where}[{i}]: '{id}' needs a finite weight of at least 0");
                    continue;
                }
                if (pair.Count == 2)
                {
                    if (!Coats.IsKnown(id!)) { problems.Add($"{where}[{i}]: '{id}' is not a known coat"); continue; }
                    list.Add(new CoatSpec(Coats.ById(id!, w), true));
                }
                else
                {
                    bool ok = true;
                    var nums = new double[6];
                    for (int k = 0; k < 6; k++)
                        if (!TryNumber(pair[2 + k], out nums[k])) { ok = false; break; }
                    if (!ok) { problems.Add($"{where}[{i}]: '{id}' needs numeric hue, spread and ranges"); continue; }
                    var prior = new CoatPrior(id!, w, nums[0], nums[1], nums[2], nums[3], nums[4], nums[5]);
                    list.Add(new CoatSpec(prior, StyleHintData.MatchesLibrary(prior)));
                }
            }
            double total = 0;
            foreach (var c in list) total += c.Weight;
            if (list.Count > 0 && total <= 0) problems.Add($"{where}: all weights are zero, so no coat can be sampled");
            return list;
        }

        private static List<(double Hue, double Spread, double Weight)>? ReadHueList(JsonNode? node, string where, List<string> problems)
        {
            var array = node as JsonArray;
            if (array == null) { problems.Add($"{where}: expected a list of [hue, spread, weight] triples"); return null; }
            var list = new List<(double, double, double)>();
            for (int i = 0; i < array.Count; i++)
            {
                var triple = array[i] as JsonArray;
                if (triple == null || triple.Count != 3) { problems.Add($"{where}[{i}]: expected a triple [hue, spread, weight]"); continue; }
                if (!TryNumber(triple[0], out double hue) || !TryNumber(triple[1], out double spread) || !TryNumber(triple[2], out double weight))
                {
                    problems.Add($"{where}[{i}]: hue, spread and weight must be numbers");
                    continue;
                }
                list.Add((hue, spread, weight));
            }
            return list;
        }

        private static Dictionary<string, double>? ReadOptionMap(JsonNode? node, string where,
            (string id, string label)[] known, List<string> problems)
        {
            var obj = node as JsonObject;
            if (obj == null) { problems.Add($"{where}: expected an object of option id to weight"); return null; }
            var map = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var entry in obj)
            {
                if (!HasOption(known, entry.Key))
                {
                    problems.Add($"{where}.{entry.Key}: not a known option (known: {KnownIds(known)})");
                    continue;
                }
                if (!TryNumber(entry.Value, out double w) || w < 0) { problems.Add($"{where}.{entry.Key}: expected a finite weight of at least 0"); continue; }
                map[entry.Key] = w;
            }
            if (map.Count == 0) problems.Add($"{where}: no options (an empty map would make the choice impossible)");
            return map;
        }

        private static List<string> ReadGeneList(JsonObject root, string field, string source, List<string> problems, bool required = true)
        {
            var list = new List<string>();
            if (root[field] == null && !required) return list;
            if (root[field] is not JsonArray array)
            {
                problems.Add($"'{field}' is missing or is not a list of gene ids");
                return list;
            }
            for (int i = 0; i < array.Count; i++)
            {
                if (array[i] is JsonValue v && v.TryGetValue(out string? id) && !string.IsNullOrEmpty(id))
                {
                    if (!list.Contains(id!)) list.Add(id!);
                    else problems.Add($"{field}[{i}]: '{id}' is listed twice");
                }
                else problems.Add($"{field}[{i}]: expected a gene id string");
            }
            if (list.Count == 0 && required) problems.Add($"'{field}' is empty");
            return list;
        }

        /// <summary>Reads the optional adjustments block: HSV palettes and named post sampling steps.</summary>
        private static AdjustmentsData ReadAdjustments(JsonObject? node, GeneSchema schema, string source, List<string> problems)
        {
            if (node == null) return AdjustmentsData.Empty;

            var palettes = new Dictionary<string, IReadOnlyList<AdjustmentsData.HsvEntry>>(StringComparer.Ordinal);
            var steps = new List<AdjustmentsData.AdjustmentStep>();

            foreach (var entry in node)
            {
                if (entry.Key == "palettes")
                {
                    if (entry.Value is not JsonObject palNode)
                    {
                        problems.Add("adjustments.palettes: expected an object of name to palette");
                        continue;
                    }
                    foreach (var pal in palNode)
                    {
                        var entries = ReadHsvPalette(pal.Value, $"adjustments.palettes.{pal.Key}", problems);
                        if (entries != null) palettes[pal.Key] = entries;
                    }
                }
                else if (entry.Key == "steps")
                {
                    if (entry.Value is not JsonArray stepArray)
                    {
                        problems.Add("adjustments.steps: expected a list of step objects");
                        continue;
                    }
                    for (int i = 0; i < stepArray.Count; i++)
                    {
                        var step = ReadAdjustmentStep(stepArray[i] as JsonObject, $"adjustments.steps[{i}]", schema, problems);
                        if (step != null) steps.Add(step);
                    }
                }
                else problems.Add($"adjustments.{entry.Key}: expected 'palettes' or 'steps'");
            }

            return new AdjustmentsData(palettes, steps);
        }

        private static List<AdjustmentsData.HsvEntry>? ReadHsvPalette(JsonNode? node, string where, List<string> problems)
        {
            var array = node as JsonArray;
            if (array == null) { problems.Add($"{where}: expected a list of [hue, satMin, satMax, valueMin, valueMax, weight] entries"); return null; }
            var list = new List<AdjustmentsData.HsvEntry>();
            if (array.Count == 0) problems.Add($"{where}: the palette is empty");
            for (int i = 0; i < array.Count; i++)
            {
                var entry = array[i] as JsonArray;
                if (entry == null || entry.Count != 6)
                {
                    problems.Add($"{where}[{i}]: expected [hue, satMin, satMax, valueMin, valueMax, weight]");
                    continue;
                }
                var nums = new double[6];
                bool ok = true;
                for (int k = 0; k < 6; k++)
                    if (!TryNumber(entry[k], out nums[k])) { ok = false; break; }
                if (!ok) { problems.Add($"{where}[{i}]: all six fields must be numbers"); continue; }
                if (nums[5] < 0) { problems.Add($"{where}[{i}]: the weight must be at least 0"); continue; }
                list.Add(new AdjustmentsData.HsvEntry(nums[0], nums[1], nums[2], nums[3], nums[4], nums[5]));
            }
            return list;
        }

        private static AdjustmentsData.AdjustmentStep? ReadAdjustmentStep(JsonObject? node, string where, GeneSchema schema, List<string> problems)
        {
            if (node == null) { problems.Add($"{where}: expected an object"); return null; }

            string name = "", gene = "", chanceKey = "", when = "", then = "", targetGene = "";
            double chance = 0;

            foreach (var entry in node)
            {
                string at = $"{where}.{entry.Key}";
                switch (entry.Key)
                {
                    case "name":
                        if (TryString(entry.Value, out string? s) && s != null && s.Length > 0) name = s;
                        else problems.Add($"{at}: the step needs a non empty name");
                        break;
                    case "gene":
                        if (TryString(entry.Value, out string? gs) && gs != null) gene = gs;
                        else problems.Add($"{at}: expected a gene id string");
                        break;
                    case "chanceKey":
                        if (TryString(entry.Value, out string? cs) && cs != null) chanceKey = cs;
                        else problems.Add($"{at}: expected a string");
                        break;
                    case "targetGene":
                        if (TryString(entry.Value, out string? tgs) && tgs != null) targetGene = tgs;
                        else problems.Add($"{at}: expected a gene id string");
                        break;
                    case "when":
                        if (TryString(entry.Value, out string? ws) && ws != null) when = ws;
                        else problems.Add($"{at}: expected a string");
                        break;
                    case "then":
                        if (TryString(entry.Value, out string? ts) && ts != null) then = ts;
                        else problems.Add($"{at}: expected a string");
                        break;
                    case "chance":
                        if (TryNumber(entry.Value, out double cv) && cv >= 0 && cv <= 1) chance = cv;
                        else problems.Add($"{at}: expected a probability between 0 and 1");
                        break;
                    default:
                        problems.Add($"{at}: unknown step field (known: name, gene, chanceKey, targetGene, when, then, chance)");
                        break;
                }
            }

            if (name.Length == 0) { problems.Add($"{where}: the step has no name"); return null; }

            if (gene.Length > 0)
            {
                if (!schema.Contains(gene))
                {
                    problems.Add($"{where}: '{gene}' is not a gene of family '{schema.FamilyId}'");
                }
                else
                {
                    var def = schema.Get(gene);
                    if (def.Kind == GeneKind.Choice)
                    {
                        foreach (var term in when.Split(','))
                        {
                            string t = term.Trim();
                            if (t.Length == 0) continue;
                            string opt = t[0] == '!' ? t.Substring(1) : t;
                            if (def.OptionIndex(opt) < 0)
                                problems.Add($"{where}.when: '{opt}' is not an option of '{gene}' (known: {OptionIds(def)})");
                        }
                    }
                }
            }

            string writeGene = targetGene.Length > 0 ? targetGene : gene;
            if (writeGene.Length > 0)
            {
                if (!schema.Contains(writeGene))
                {
                    problems.Add($"{where}.targetGene: '{writeGene}' is not a gene of family '{schema.FamilyId}'");
                }
                else if (then.Length > 0)
                {
                    var def = schema.Get(writeGene);
                    if (def.Kind == GeneKind.Choice && def.OptionIndex(then) < 0)
                        problems.Add($"{where}.then: '{then}' is not an option of '{writeGene}' (known: {OptionIds(def)})");
                }
            }

            return new AdjustmentsData.AdjustmentStep(name, gene, chanceKey, when, then, chance, targetGene);
        }

        // ------------------------------------------------------------------ small helpers

        private static JsonObject ParseObject(string json, string source, List<string> problems)
        {
            JsonNode? node;
            try
            {
                node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip,
                    MaxDepth = 64,
                });
            }
            catch (JsonException e)
            {
                problems.Add("not valid JSON: " + e.Message);
                return new JsonObject();
            }
            if (node is JsonObject obj) return obj;
            problems.Add("the document must be a JSON object");
            return new JsonObject();
        }

        private static bool TryNumber(JsonNode? node, out double value)
        {
            value = 0;
            if (node is not JsonValue v) return false;
            if (v.TryGetValue(out double d)) { value = d; return !double.IsNaN(d); }
            if (v.TryGetValue(out long l)) { value = l; return true; }
            return false;
        }

        private static double? ReadNumber(JsonObject root, string field, string where, string source, List<string> problems)
        {
            if (root[field] == null) { problems.Add($"{where}: '{field}' is missing"); return null; }
            if (!TryNumber(root[field], out double v)) { problems.Add($"{where}.{field}: expected a number"); return null; }
            return v;
        }

        private static bool TryString(JsonNode? node, out string? value)
        {
            value = null;
            if (node is not JsonValue v) return false;
            return v.TryGetValue(out value);
        }

        private static string? ReadString(JsonObject root, string field, string where, string source, List<string> problems)
        {
            if (root[field] == null) return null;
            if (root[field] is JsonValue v && v.TryGetValue(out string? s)) return s;
            problems.Add($"{where}.{field}: expected a string");
            return null;
        }

        private static bool HasOption((string id, string label)[] options, string id)
        {
            foreach (var o in options) if (string.Equals(o.id, id, StringComparison.Ordinal)) return true;
            return false;
        }

        private static string KnownIds((string id, string label)[] options)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < options.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(options[i].id);
            }
            return sb.ToString();
        }

        private static string OptionIds(GeneDef def)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < def.Options.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(def.Options[i].Id);
            }
            return sb.ToString();
        }
    }
}
