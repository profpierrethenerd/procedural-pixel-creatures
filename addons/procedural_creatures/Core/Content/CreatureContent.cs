// ---------------------------------------------------------------------------
// SHARED: used by both the workshop editor and the test area.
// ---------------------------------------------------------------------------
// Procedural Pixel Creatures - the loaded content packs.
//
// A pack is looked up by family id. Families ask for their own pack while sampling, so the lookup
// happens once per sampled creature - a cold path, protected by a lock that is only taken on load.
//
// Loading is deliberately explicit rather than hidden in a static initialiser: an exported Godot
// build reads res:// through Godot's FileAccess (see CreatureRuntime.LoadContent), a test or tool
// reads a real directory (LoadDirectory), and Core itself stays free of both.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PixelCreatures.Core.Content
{
    public static class CreatureContent
    {
        /// <summary>Folder name the addons use for their packs, e.g. addons/&lt;addon&gt;/Content/*.json.</summary>
        public const string FolderName = "Content";

        private static readonly Dictionary<string, FamilyContent> Packs = new Dictionary<string, FamilyContent>(StringComparer.Ordinal);
        private static readonly object Lock = new object();

        public static int Count
        {
            get { lock (Lock) return Packs.Count; }
        }

        public static IReadOnlyList<string> FamilyIds
        {
            get
            {
                lock (Lock)
                {
                    var list = new List<string>(Packs.Keys);
                    list.Sort(StringComparer.Ordinal);
                    return list;
                }
            }
        }

        public static bool IsLoaded(string familyId)
        {
            lock (Lock) return Packs.ContainsKey(familyId);
        }

        /// <summary>Adds or replaces a pack. The usual entry point is Load or LoadDirectory.</summary>
        public static void Add(FamilyContent pack)
        {
            if (pack == null) throw new ArgumentNullException(nameof(pack));
            lock (Lock) Packs[pack.FamilyId] = pack;
        }

        /// <summary>Drops every loaded pack. Useful for tests that load a modified pack.</summary>
        public static void Clear()
        {
            lock (Lock) Packs.Clear();
        }

        public static bool TryGet(string familyId, out FamilyContent pack)
        {
            lock (Lock) return Packs.TryGetValue(familyId, out pack!);
        }

        /// <summary>
        /// The pack of a family. Throws with an actionable message when it was never loaded, which is
        /// what turns "the content system was not wired up" into one clear error instead of a family
        /// quietly sampling from nothing.
        /// </summary>
        public static FamilyContent Require(string familyId)
        {
            if (TryGet(familyId, out var pack)) return pack;
            var loaded = FamilyIds;
            string loadedText = loaded.Count == 0 ? "none" : string.Join(", ", loaded);
            throw new InvalidOperationException(
                $"No content pack is loaded for family '{familyId}' (loaded: {loadedText}). " +
                $"Load the packs before sampling a genome: CreatureContent.LoadDirectory(<addons>/<addon>/{FolderName}, registry) " +
                "from a tool or a test, or CreatureRuntime.LoadContent() inside Godot.");
        }

        /// <summary>Parses and registers one pack. Throws ContentException listing every problem.</summary>
        public static FamilyContent Load(string json, string source, CreatureRegistry registry)
        {
            string familyId = ContentLoader.PeekFamilyId(json, source);
            if (!registry.TryGetFamily(familyId, out var family))
                throw new ContentException(source, new[] { $"unknown creature family '{familyId}'" });
            var pack = ContentLoader.Load(json, source, family);
            Add(pack);
            return pack;
        }

        /// <summary>
        /// Loads every *.json in a directory (not recursive), sorted by name. Reports every broken pack
        /// at once rather than stopping at the first. Uses System.IO, so this is for tools, tests and
        /// the editor; an exported Godot build uses CreatureRuntime.LoadContent instead.
        /// </summary>
        public static int LoadDirectory(string directory, CreatureRegistry registry)
        {
            if (!Directory.Exists(directory)) return 0;
            var files = new List<string>(Directory.GetFiles(directory, "*.json"));
            files.Sort(StringComparer.Ordinal);
            var problems = new List<string>();
            int loaded = 0;
            foreach (var file in files)
            {
                try
                {
                    Load(File.ReadAllText(file), file, registry);
                    loaded++;
                }
                catch (ContentException e)
                {
                    foreach (var p in e.Problems) problems.Add($"{Path.GetFileName(file)}: {p}");
                }
            }
            if (problems.Count > 0)
                throw new ContentException(directory, problems);
            return loaded;
        }

        /// <summary>A short report of what is loaded, for tools and logs.</summary>
        public static string Describe()
        {
            var sb = new StringBuilder();
            var ids = FamilyIds;
            sb.Append(ids.Count).Append(" content pack(s) loaded\n");
            foreach (var id in ids)
            {
                if (!TryGet(id, out var pack)) continue;
                sb.Append("  ").Append(pack.FamilyId.PadRight(14))
                  .Append(pack.ArchetypeCount.ToString().PadLeft(3)).Append(" archetypes, ")
                  .Append(pack.ScalarGenes.Count.ToString().PadLeft(3)).Append(" values + ")
                  .Append(pack.ChoiceGenes.Count.ToString().PadLeft(2)).Append(" choices each  ")
                  .Append(pack.Source).Append('\n');
            }
            return sb.ToString();
        }
    }
}
