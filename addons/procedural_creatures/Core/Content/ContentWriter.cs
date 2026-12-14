// ---------------------------------------------------------------------------
// SHARED: used by both the workshop editor and the test area.
// ---------------------------------------------------------------------------
// Procedural Pixel Creatures - writes a content pack back out as JSON.
//
// Hand formatted rather than serialised: a pack is a file people read and edit, so a compact
// [["option", 2], ["other", 1]] on one line beats a twenty line explosion of one token per line.
//
// The output is strict JSON - no comments, no trailing commas - so that an editor, a schema validator
// or jq can read the file the user is expected to edit. The format itself is documented in
// docs/CONTENT.md and summarised in a "//" field inside the file.
//
// Numbers are written with the shortest representation that reads back bit identical
// (double.ToString with the invariant culture), so a pack round trips without losing the low bits of
// a value - which matters because the test suite pins the exact result of sampling.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PixelCreatures.Core.Genetics;

namespace PixelCreatures.Core.Content
{
    public static class ContentWriter
    {
        /// <summary>Relaxed encoder: keeps '&amp;', '&lt;' and accents literal instead of escaping them to \uXXXX.</summary>
        private static readonly JsonSerializerOptions StringOptions = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        /// <summary>
        /// The note written into every pack. Short on purpose: the full format lives in docs/CONTENT.md,
        /// but the one rule that is easy to break by accident has to be visible where the editing happens.
        /// </summary>
        public const string Note =
            "Sampling data for one creature family: archetype priors and style hints. Edit freely, the game reads it at startup. " +
            "ORDER IS SIGNIFICANT: Rng.Weighted walks a weighted list cumulatively, so reordering a choice or a coat list changes " +
            "which creature a seed produces even though no number changed. Keys are gene ids; a key that is not a real gene is an " +
            "error at load time. See docs/CONTENT.md, and run the test suite to see what an edit changed.";

        public static string ToJson(FamilyContent pack)
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"format\": ").Append(Str(ContentLoader.FormatId)).Append(",\n");
            sb.Append("  \"formatVersion\": ").Append(ContentLoader.FormatVersion.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"//\": ").Append(Str(Note)).Append(",\n");
            sb.Append("  \"family\": ").Append(Str(pack.FamilyId)).Append(",\n");
            sb.Append("  \"displayName\": ").Append(Str(pack.DisplayName)).Append(",\n");
            sb.Append("  \"description\": ").Append(Str(pack.Description)).Append(",\n");
            AppendStringArray(sb, "scalarGenes", pack.ScalarGenes, 2);
            AppendStringArray(sb, "choiceGenes", pack.ChoiceGenes, 2);
            if (pack.ChanceGenes.Count > 0)
                AppendStringArray(sb, "chanceGenes", pack.ChanceGenes, 2);

            sb.Append("  \"archetypes\": {\n");
            var ids = new List<string>(pack.ArchetypeIds);
            for (int a = 0; a < ids.Count; a++)
            {
                sb.Append("    ").Append(Str(ids[a])).Append(": {\n");
                AppendKeyValueLines(sb, ArchetypeBody(pack.Archetype(ids[a]), pack));
                sb.Append("    }").Append(a < ids.Count - 1 ? "," : "").Append('\n');
            }
            sb.Append("  },\n");

            sb.Append("  \"styleHints\": {\n");
            sb.Append("    \"base\": ");
            AppendHints(sb, pack.BaseHints, 4);
            sb.Append(",\n");
            sb.Append("    \"archetypes\": {\n");
            for (int a = 0; a < ids.Count; a++)
            {
                sb.Append("      ").Append(Str(ids[a])).Append(": ");
                AppendHints(sb, pack.HintsDelta(ids[a]), 6);
                sb.Append(a < ids.Count - 1 ? "," : "").Append('\n');
            }
            sb.Append("    }\n");
            bool hasAdjustments = pack.Adjustments.Palettes.Count > 0 || pack.Adjustments.Steps.Count > 0;
            sb.Append("  }").Append(hasAdjustments ? ",\n" : "\n");
            if (hasAdjustments)
                AppendAdjustments(sb, pack.Adjustments);
            sb.Append("}\n");
            return sb.ToString();
        }

        /// <summary>Writes a pack to a file, creating the directory if needed (System.IO, no Godot types).</summary>
        public static void WriteFile(string path, FamilyContent pack)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
            Directory.CreateDirectory(dir);
            File.WriteAllText(path, ToJson(pack), new UTF8Encoding(false));
        }

        // ------------------------------------------------------------------ pieces

        private static List<string> ArchetypeBody(ArchetypeData data, FamilyContent pack)
        {
            var lines = new List<string>();
            foreach (var gene in pack.ScalarGenes)
                lines.Add(Str(gene) + ": " + Number(data.Value(gene, 0)));
            foreach (var gene in pack.ChoiceGenes)
            {
                var choice = data.Choice(gene);
                if (choice == null) continue;
                var one = new StringBuilder(Str(gene) + ": [");
                for (int i = 0; i < choice.Count; i++)
                {
                    if (i > 0) one.Append(", ");
                    one.Append('[').Append(Str(choice.OptionIds[i])).Append(", ").Append(Number(choice.Weights[i])).Append(']');
                }
                one.Append(']');
                lines.Add(one.ToString());
            }
            foreach (var gene in pack.ChanceGenes)
            {
                if (data.HasFixedChoice(gene))
                    lines.Add(Str(gene) + ": " + Str(data.FixedChoice(gene)));
            }
            if (data.Spreads.Count > 0)
            {
                var one = new StringBuilder(Str(ContentLoader.SpreadsKey) + ": {");
                int i = 0;
                foreach (var kv in data.Spreads)
                {
                    if (i++ > 0) one.Append(',');
                    one.Append(' ').Append(Str(kv.Key)).Append(": ").Append(Number(kv.Value));
                }
                one.Append(" }");
                lines.Add(one.ToString());
            }
            if (data.Chances.Count > 0)
            {
                var one = new StringBuilder(Str(ContentLoader.ChancesKey) + ": {");
                int i = 0;
                foreach (var kv in data.Chances)
                {
                    if (i++ > 0) one.Append(',');
                    one.Append(' ').Append(Str(kv.Key)).Append(": ").Append(Number(kv.Value));
                }
                one.Append(" }");
                lines.Add(one.ToString());
            }
            return lines;
        }

        /// <summary>Writes "key": value, lines with the identifier quoted; indented one level deeper.</summary>
        private static void AppendKeyValueLines(StringBuilder sb, List<string> bodyLines)
        {
            for (int i = 0; i < bodyLines.Count; i++)
                sb.Append("      ").Append(bodyLines[i]).Append(i < bodyLines.Count - 1 ? "," : "").Append('\n');
        }

        private static void AppendHints(StringBuilder sb, StyleHintData hints, int indent)
        {
            if (hints.IsEmpty)
            {
                sb.Append("{}");
                return;
            }
            var lines = new List<string>();
            foreach (var name in StyleHintData.ScalarNames)
                if (hints.Numbers.TryGetValue(name, out double v))
                    lines.Add(Str(name) + ": " + Number(v));

            if (hints.CoatWeights != null && hints.CoatWeights.Count > 0)
            {
                var one = new StringBuilder(Str("coats") + ": [");
                for (int i = 0; i < hints.CoatWeights.Count; i++)
                {
                    if (i > 0) one.Append(", ");
                    CoatSpec coat = hints.CoatWeights[i];
                    one.Append('[').Append(Str(coat.Id)).Append(", ").Append(Number(coat.Weight));
                    if (!coat.IsLibraryShort)
                    {
                        one.Append(", ").Append(Number(coat.Hue))
                           .Append(", ").Append(Number(coat.HueSpread))
                           .Append(", ").Append(Number(coat.SatMin))
                           .Append(", ").Append(Number(coat.SatMax))
                           .Append(", ").Append(Number(coat.ValueMin))
                           .Append(", ").Append(Number(coat.ValueMax));
                    }
                    one.Append(']');
                }
                one.Append(']');
                lines.Add(one.ToString());
            }
            if (hints.HueCentres != null && hints.HueCentres.Count > 0)
            {
                var one = new StringBuilder(Str("hues") + ": [");
                for (int i = 0; i < hints.HueCentres.Count; i++)
                {
                    if (i > 0) one.Append(", ");
                    one.Append('[').Append(Number(hints.HueCentres[i].Hue)).Append(", ")
                       .Append(Number(hints.HueCentres[i].Spread)).Append(", ")
                       .Append(Number(hints.HueCentres[i].Weight)).Append(']');
                }
                one.Append(']');
                lines.Add(one.ToString());
            }
            AppendMap(lines, "materials", hints.Materials);
            AppendMap(lines, "patterns", hints.Patterns);
            AppendMap(lines, "accents", hints.Accents);
            AppendMap(lines, "schemes", hints.Schemes);

            sb.Append("{\n");
            string inner = new string(' ', indent + 2);
            string pad = new string(' ', indent);
            for (int i = 0; i < lines.Count; i++)
                sb.Append(inner).Append(lines[i]).Append(i < lines.Count - 1 ? "," : "").Append('\n');
            sb.Append(pad).Append('}');
        }

        /// <summary>Writes the optional adjustments block: HSV palettes and named post sampling steps.</summary>
        private static void AppendAdjustments(StringBuilder sb, AdjustmentsData adjustments)
        {
            bool hasPalettes = adjustments.Palettes.Count > 0;
            bool hasSteps = adjustments.Steps.Count > 0;
            sb.Append("  \"adjustments\": {\n");
            if (hasPalettes)
            {
                sb.Append("    \"palettes\": {\n");
                int p = 0;
                foreach (var kv in adjustments.Palettes)
                {
                    var one = new StringBuilder();
                    one.Append("      ").Append(Str(kv.Key)).Append(": [");
                    for (int i = 0; i < kv.Value.Count; i++)
                    {
                        if (i > 0) one.Append(", ");
                        var e = kv.Value[i];
                        one.Append('[').Append(Number(e.Hue)).Append(", ")
                           .Append(Number(e.SatMin)).Append(", ").Append(Number(e.SatMax)).Append(", ")
                           .Append(Number(e.ValMin)).Append(", ").Append(Number(e.ValMax)).Append(", ")
                           .Append(Number(e.Weight)).Append(']');
                    }
                    one.Append(']');
                    if (p++ < adjustments.Palettes.Count - 1) one.Append(',');
                    sb.Append(one).Append('\n');
                }
                sb.Append("    }").Append(hasSteps ? ",\n" : "\n");
            }
            if (hasSteps)
            {
                sb.Append("    \"steps\": [\n");
                for (int i = 0; i < adjustments.Steps.Count; i++)
                {
                    var step = adjustments.Steps[i];
                    var one = new StringBuilder("      {");
                    bool first = true;
                    void Field(string name, string value)
                    {
                        if (!first) one.Append(", ");
                        first = false;
                        one.Append(Str(name)).Append(": ").Append(value);
                    }
                    Field("name", Str(step.Name));
                    if (step.Gene.Length > 0) Field("gene", Str(step.Gene));
                    if (step.ChanceKey.Length > 0) Field("chanceKey", Str(step.ChanceKey));
                    if (step.TargetGene.Length > 0) Field("targetGene", Str(step.TargetGene));
                    if (step.When.Length > 0) Field("when", Str(step.When));
                    if (step.Then.Length > 0) Field("then", Str(step.Then));
                    if (step.Chance != 0) Field("chance", Number(step.Chance));
                    one.Append('}');
                    if (i < adjustments.Steps.Count - 1) one.Append(',');
                    sb.Append(one).Append('\n');
                }
                sb.Append("    ]\n");
            }
            sb.Append("  }\n");
        }

        private static void AppendMap(List<string> lines, string name, IReadOnlyDictionary<string, double>? map)
        {
            if (map == null || map.Count == 0) return;
            var one = new StringBuilder(Str(name) + ": {");
            int i = 0;
            foreach (var kv in map)
            {
                if (i++ > 0) one.Append(',');
                one.Append(' ').Append(Str(kv.Key)).Append(": ").Append(Number(kv.Value));
            }
            one.Append(" }");
            lines.Add(one.ToString());
        }

        private static void AppendStringArray(StringBuilder sb, string name, IReadOnlyList<string> values, int indent)
        {
            string pad = new string(' ', indent);
            string inner = new string(' ', indent + 2);
            sb.Append(pad).Append(Str(name)).Append(": [\n");
            for (int i = 0; i < values.Count; i++)
                sb.Append(inner).Append(Str(values[i])).Append(i < values.Count - 1 ? "," : "").Append('\n');
            sb.Append(pad).Append("],\n");
        }

        private static string Str(string value) => JsonSerializer.Serialize(value, StringOptions);

        /// <summary>Shortest round trippable representation, always recognisable as a floating point number.</summary>
        private static string Number(double value)
        {
            string s = value.ToString("R", CultureInfo.InvariantCulture);
            if (s.IndexOf('.') < 0 && s.IndexOf('E') < 0 && s.IndexOf('e') < 0) s += ".0";
            return s;
        }
    }
}
