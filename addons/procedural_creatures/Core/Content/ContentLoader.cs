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

            var declaredScalars = ReadGeneList(root, "scalarGenes", source, problems);
            var declaredChoices = ReadGeneList(root, "choiceGenes", source, problems);

            // Keep only the entries that are usable. A gene that does not exist, or has the wrong kind,
            // has been reported; dropping it here keeps the archetype pass from tripping over it and
            // keeps the "no value for ..." messages about real genes only.
            var scalarGenes = new List<string>();
            foreach (var id in declaredScalars)
            {
                if (!schema.Contains(id)) { problems.Add($"scalarGenes: '{id}' is not a gene of family '{family.Id}'"); continue; }
                if (schema.Get(id).Kind == GeneKind.Choice) { problems.Add($"scalarGenes: '{id}' is a choice gene; list it under choiceGenes"); continue; }
                if (declaredChoices.Contains(id)) { problems.Add($"'{id}' is listed as both a scalar and a choice gene"); continue; }
                scalarGenes.Add(id);
            }
            var choiceGenes = new List<string>();
            foreach (var id in declaredChoices)
            {
                if (!schema.Contains(id)) { problems.Add($"choiceGenes: '{id}' is not a gene of family '{family.Id}'"); continue; }
                if (schema.Get(id).Kind != GeneKind.Choice) { problems.Add($"choiceGenes: '{id}' is a {schema.Get(id).Kind} gene; list it under scalarGenes"); continue; }
                choiceGenes.Add(id);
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
                    var data = ReadArchetype(entry.Key, entry.Value as JsonObject, entry.Key, source, schema, scalarGenes, choiceGenes, problems);
                    if (data != null) archetypes[entry.Key] = data;
                }
                // every archetype of the family must be described, so that none can silently fall back
                foreach (var id in knownArchetypes)
                    if (!archetypes.ContainsKey(id)) problems.Add($"archetypes: '{id}' is missing; every archetype of the family needs a block");
            }

            var hints = ReadStyleHints(root["styleHints"] as JsonObject, source, problems);

            if (problems.Count > 0) throw new ContentException(source, problems);

            return new FamilyContent(
                familyId.Length > 0 ? familyId : family.Id,
                source,
                ReadString(root, "displayName", "the document", source, problems) ?? family.DisplayName,
                ReadString(root, "description", "the document", source, problems) ?? family.Description,
                scalarGenes, choiceGenes, archetypes, hints.Base, hints.Archetypes);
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
            GeneSchema schema, List<string> scalarGenes, List<string> choiceGenes, List<string> problems)
        {
            if (node == null)
            {
                problems.Add($"archetypes.{archetypeId}: expected an object");
                return null;
            }

            var values = new Dictionary<string, double>(StringComparer.Ordinal);
            var choices = new Dictionary<string, WeightedChoice>(StringComparer.Ordinal);
            var spreads = new Dictionary<string, double>(StringComparer.Ordinal);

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

                if (!scalarGenes.Contains(key) && !choiceGenes.Contains(key))
                {
                    problems.Add($"{at}: '{key}' is not listed in scalarGenes or choiceGenes of this pack");
                    continue;
                }

                if (scalarGenes.Contains(key))
                {
                    if (TryNumber(entry.Value, out double v)) values[key] = v;
                    else problems.Add($"{at}: expected a number");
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

            return new ArchetypeData(archetypeId, values, choices, spreads);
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
            List<(string Coat, double Weight)>? coats = null;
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

        private static List<(string Coat, double Weight)>? ReadCoatList(JsonNode? node, string where, List<string> problems)
        {
            var array = node as JsonArray;
            if (array == null) { problems.Add($"{where}: expected a list of [coat, weight] pairs"); return null; }
            var list = new List<(string, double)>();
            if (array.Count == 0) problems.Add($"{where}: the list is empty");
            for (int i = 0; i < array.Count; i++)
            {
                var pair = array[i] as JsonArray;
                if (pair == null || pair.Count != 2) { problems.Add($"{where}[{i}]: expected a pair [coat, weight]"); continue; }
                if (pair[0] is not JsonValue v || !v.TryGetValue(out string? id) || string.IsNullOrEmpty(id))
                {
                    problems.Add($"{where}[{i}]: the coat must be a string");
                    continue;
                }
                if (!Coats.IsKnown(id!)) { problems.Add($"{where}[{i}]: '{id}' is not a known coat"); continue; }
                if (!TryNumber(pair[1], out double w) || w < 0) { problems.Add($"{where}[{i}]: '{id}' needs a finite weight of at least 0"); continue; }
                list.Add((id!, w));
            }
            double total = 0;
            foreach (var c in list) total += c.Item2;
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

        private static List<string> ReadGeneList(JsonObject root, string field, string source, List<string> problems)
        {
            var list = new List<string>();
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
            if (list.Count == 0) problems.Add($"'{field}' is empty");
            return list;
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
