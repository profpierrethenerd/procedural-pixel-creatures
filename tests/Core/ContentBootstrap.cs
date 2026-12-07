// Procedural Pixel Creatures - locating and loading the shipped content packs for tests and tools.
//
// The console harness (no Godot at all) and Godot's --self-test run the same core tests, so the packs
// have to be reachable from both. The project root is found by walking up from the working directory
// and from the assembly location, and PPC_CONTENT_DIR overrides the search entirely.

using System;
using System.IO;
using PixelCreatures.Core;
using PixelCreatures.Core.Content;

namespace PixelCreatures.Tests
{
    public static class ContentBootstrap
    {
        /// <summary>Environment variable that overrides where packs are looked for.</summary>
        public const string EnvVar = "PPC_CONTENT_DIR";

        /// <summary>The Content folders the shipped addons use, relative to the project root.</summary>
        public static readonly string[] RelativeRoots =
        {
            "addons/procedural_creatures/Content",
            "addons/procedural_creatures_plantfolk/Content",
        };

        /// <summary>Loads the packs unless something already did.</summary>
        public static void EnsureLoaded(CreatureRegistry registry)
        {
            if (CreatureContent.Count > 0) return;
            Load(registry);
        }

        /// <summary>Loads every pack found. Throws when none can be located, rather than silently sampling nothing.</summary>
        public static int Load(CreatureRegistry registry)
        {
            string? overrideDir = Environment.GetEnvironmentVariable(EnvVar);
            if (!string.IsNullOrEmpty(overrideDir))
            {
                int fromOverride = CreatureContent.LoadDirectory(overrideDir!, registry);
                if (fromOverride == 0)
                    throw new InvalidOperationException($"{EnvVar}='{overrideDir}' contains no content packs.");
                return fromOverride;
            }

            string? projectRoot = FindProjectRoot();
            if (projectRoot == null)
                throw new InvalidOperationException(
                    $"Could not locate the content packs. Set {EnvVar} to the folder that holds them, " +
                    "or run from the project root.");

            int loaded = 0;
            foreach (var relative in RelativeRoots)
            {
                string dir = Path.Combine(projectRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                loaded += CreatureContent.LoadDirectory(dir, registry);
            }
            if (loaded == 0)
                throw new InvalidOperationException($"No content packs found under '{projectRoot}'.");
            return loaded;
        }

        /// <summary>Walks up from the working directory and the assembly location looking for the addons.</summary>
        public static string? FindProjectRoot()
        {
            var starts = new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
            foreach (var start in starts)
            {
                var dir = new DirectoryInfo(start);
                for (int depth = 0; dir != null && depth < 10; depth++, dir = dir.Parent)
                {
                    if (Directory.Exists(Path.Combine(dir.FullName, "addons", "procedural_creatures", "Content")))
                        return dir.FullName;
                }
            }
            return null;
        }
    }
}
