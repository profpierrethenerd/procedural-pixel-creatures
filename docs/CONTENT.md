# Content packs

A content pack is the **database behind one creature family**. It holds the numbers that decide what an
archetype looks like before a single pixel is drawn:

- the **archetype priors** - the centre value of every anatomy gene per archetype, plus the weighted
  option distributions (which horns, which stance, which tail tip, and how likely each is)
- the **style hints** that steer colour, pattern and motion sampling - coat colours and their weights,
  surface materials, pattern types, colour schemes, and chances such as socks or a dark face mask

The JSON is read once at startup and needs no rebuild to edit.

Every family has one:

```
quadruped   biped   reptile   arthropod   winged   serpent   aquatic   amorphous   plantfolk
```

```
addons/procedural_creatures/Content/{quadruped,biped,reptile,arthropod,winged,serpent,aquatic,amorphous}.json
addons/procedural_creatures_plantfolk/Content/plantfolk.json
```

## What is data and what stays in code

Not everything belongs in a file. The split is deliberate:

| Layer | Where | Why |
| --- | --- | --- |
| **Gene schema** - what can vary, its range, grid, mutation strength, inheritance | `CreateSchema()` in each family, `SharedGenes` for the shared streams | The schema drives validation, serialization, mutation, locking, the workshop UI **and** the fingerprint used in cache keys and saved genomes. It is also the RNG contract: adding or reordering a gene changes every existing seed. Code, not data. Snapshot: [GENE_SCHEMA.md](GENE_SCHEMA.md). |
| **Numbers** - priors and style hints | the content pack | Chosen by a designer, meaningful on their own, and worth editing without a rebuild. |
| **Local geometry** - the `DMath.Lerp(a, b, gene)` response curves inside `BuildAnatomy` | code | An anonymous `[0.42, 1.08]` pair in a file is less readable than the line that uses it. Hoist such a number into a named constant instead. |
| **Motion tuning** - gait duty cycles, wingbeat frequency, serpentine wavelength | the family writes them, the modules read them | Every key is declared once in `Core/Motion/TuneKeys.cs` with its range. Snapshot: [TUNE_KEYS.md](TUNE_KEYS.md). |

## Format

`format`: `"ppc.content"`, `formatVersion`: `1`. Strict JSON (no comments, no trailing commas), so
editors and generic JSON tools are happy. The reader still accepts comments and trailing commas in case
you add one by hand.

```json
{
  "format": "ppc.content",
  "formatVersion": 1,
  "family": "quadruped",
  "displayName": "Quadrupeds & Beasts",
  "description": "Shown in the workshop.",
  "scalarGenes": ["size", "mass", "..."],
  "choiceGenes": ["head.ears", "head.horns", "..."],
  "chanceGenes": ["swim.style"],
  "archetypes": {
    "canine": {
      "size": 0.5,
      "head.ears": [["pointed", 4.0], ["floppy", 1.2], ["tufted", 0.4]],
      "swim.style": "tail",
      "spreads": { "size": 0.14 },
      "chances": { "shield": 0.25 }
    }
  },
  "adjustments": {
    "palettes": { "clothDye.orc": [[120.0, 0.3, 0.5, 0.2, 0.35, 1.0]] },
    "steps": [
      { "name": "crownMetal", "gene": "gear.helmet", "targetGene": "color.metal", "when": "crown", "then": "gold" }
    ]
  },
  "styleHints": {
    "base": {
      "coats": [["brown", 2.0], ["tan", 1.5], ["lichen", 0.4, 120.0, 20.0, 0.08, 0.25, 0.3, 0.55]],
      "materials": { "fur": 5.0, "hide": 1.0 },
      "patterns": { "none": 3.0, "saddle": 1.0 },
      "accents": { "bone": 3.0, "dark": 2.5 },
      "schemes": { "natural": 5.0, "analogous": 2.0 },
      "socksChance": 0.2, "maskChance": 0.08, "piebaldChance": 0.08
    },
    "archetypes": {
      "canine": { "coats": [["grey", 2.2], ["red", 1.6]], "socksChance": 0.3 }
    }
  }
}
```

| Field | Meaning |
| --- | --- |
| `family` | Must match a registered family id. |
| `scalarGenes` | The genes every archetype gives a plain number. Must be genes of a non-`Choice` kind. |
| `choiceGenes` | The genes every archetype gives a weighted list. Must be `Choice` genes. |
| `chanceGenes` | Choice genes whose option is **fixed per archetype** - a plain string, no random draw (a ray's `swim.style` is always `"wings"`). Linear order in the file is irrelevant; the option is read wherever the family always set it. |
| `archetypes` | One block per archetype **of the family**; a missing one is an error, so nothing can silently fall back. |
| a number under an archetype | The **centre** of the sampling distribution for that gene. The creature is scattered around it by the anatomy random stream; how far is the sampling spread, `0.12` unless the pack overrides it. |
| a `["option", weight]` array | The options of a choice gene with their weights. |
| a plain string under an archetype | The fixed option of a `chanceGenes` gene (see above) - or, for genes declared in `choiceGenes`, a single fixed option. |
| `spreads` | Optional per-archetype override of the sampling spread. |
| `chances` | Named probabilities of that archetype (e.g. `"shield": 0.25`), rolled by the family at the point where it always rolled them. A missing name is an error unless the family passes a fallback. |
| `adjustments.palettes.<name>` | `[hue, satMin, satMax, valMin, valMax, weight]` rows the family draws from in `AdjustSample` (dye and hair colours, mushroom caps). A single-row palette is a fixed colour and consumes no randomness. |
| `adjustments.steps` | Post-sampling rules: `gene`/`when` (option pattern, `!` negates, commas mean "any of"), optional `targetGene` (defaults to `gene`), `then` the option to set, and an optional `chanceKey`/`chance` roll the family makes **before** testing the condition. |
| `styleHints.base` | Shared by every archetype. |
| `styleHints.archetypes.<id>` | Only the fields that differ from the base; the rest is inherited. |
| `coats`, `hues` | Lists of `[id, weight]` / `[hue, spread, weight]`. A coat may also be written in full - `[id, weight, hue, spread, satMin, satMax, valueMin, valueMax]` - for a coat that is not in the shared library, or whose ranges differ from the library entry of the same id; the short form is only used when all eight numbers match the library exactly. |
| `materials`, `patterns`, `accents`, `schemes` | Maps of option id to weight. |
| the 14 scalar hints | `socksChance`, `maskChance`, `piebaldChance`, `glowChance`, `saturationMin/Max`, `valueMin/Max`, `countershadeMin/Max`, `energyMin/Max`, `weightMin/Max`. |

### Order is significant

`Rng.Weighted` walks the weight list and subtracts cumulatively, so the **order** of a weighted list
decides which option a random draw picks. Reordering the options of a choice, or the coats of a style
hint, changes which creature a seed produces even though no number changed. The lists are written in the
order they are sampled; keep it that way unless you mean to change the creatures.

For `materials`, `patterns`, `accents` and `schemes` order does **not** matter: those are read by looking
up the canonical option order, so they are written as objects.

## Why loading is strict

`SharedGenes.Set` drops a gene id it does not know **without a word**. A data file is the worst place for
that behaviour, so the loader validates and reports *every* problem before refusing the pack:

- a gene id that is not in the family's schema
- a gene listed under `scalarGenes` that is a `Choice`, or the other way round
- an archetype that is not one of the family's, or a missing archetype block
- a scalar gene with no value, or a choice gene with no options
- an option id that is not an option of its gene, listed twice, or with a non-finite/negative weight
- all weights zero (the choice could never be sampled)
- an unknown coat, material, pattern, accent, scheme or scalar hint name
- a `formatVersion` newer than the build understands

A rejected pack names the file, and every problem with its JSON path:

```
quadruped.json: 2 problem(s) in the content pack:
  - archetypes.canine.head.ears[0]: 'pointy' is not an option of 'head.ears' (known: none, pointed, round, floppy, long, tufted, fin)
  - archetypes.feline: no value for scalar gene 'size'
```

## Loading

| Host | How |
| --- | --- |
| The game / workshop | `CreatureRuntime.Registry` loads every `res://addons/*/Content/*.json` once, on first use, through Godot's `FileAccess` (an exported build keeps `res://` inside its pack file, so it is not a real directory). `CreatureRuntime.LoadContent()` re-reads them, which is a cheap way to pick up an edit without restarting. |
| Core tests and tools | `ContentBootstrap.EnsureLoaded(registry)` finds the packs by walking up from the working directory; `PPC_CONTENT_DIR` overrides where it looks. |
| Your own code | `CreatureContent.Load(json, source, registry)`, `CreatureContent.LoadDirectory(dir, registry)`, or `CreatureContent.Add(pack)`. |

A family that needs a pack and does not have one fails loudly:

```
No content pack is loaded for family 'quadruped' (loaded: none). Load the packs before sampling a
genome: CreatureContent.LoadDirectory(<addons>/<addon>/Content, registry) from a tool or a test, or
CreatureRuntime.LoadContent() inside Godot.
```

## Adding a pack for a new family

Every shipped family already has a pack. A new extension family gets one the same way:

1. Declare the family's `FamilyId` / `FamilyDisplayName` / `FamilyDescription` constants (the pack's
   `family`, `displayName` and `description` must match them - the loader checks).
2. Write `Content/<family>.json`: declare every anatomy gene the family samples in `scalarGenes` /
   `choiceGenes` / `chanceGenes`, give each archetype a block, and write the style hints as a `base`
   block plus per-archetype deltas. Anything the family used to roll by hand in `AdjustSample` - dye
   palettes, cap colours, conditional gear rules - belongs in `adjustments`.
3. Sample from the pack: `Pack.Archetype(arch)`, then `p.Value(...)` / `p.Spread(..., fallback)` /
   `PickWeighted(rng, p.Choice(...))` / `p.FixedChoice(...)` / `p.Chance(...)`. **The order of the
   calls is the random stream** - keep a sensible order and never rearrange it afterwards.
4. `StyleHints(arch) => Pack.StyleHints(arch)`.
5. Run the tests. `genome.archetype_sampling_golden` pins a digest per archetype, so a transcription
   slip names the archetype that changed. Pin a new family (or re-pin after an *intended* change) with
   `CoreHarness goldens` and paste the values into `Golden.Sampling` in `tests/Core/CoreTests.cs`.

## Verifying

```
dotnet run -c Release --project tools/core_harness/CoreHarness.csproj -- test reports all 100
dotnet run -c Release --project tools/core_harness/CoreHarness.csproj -- dump-schema docs
```

- `genome.archetype_sampling_golden` - a digest per archetype over four seeds. This is the safety net for
  editing a pack: it tells you exactly which archetypes your edit changed.
- `render.deterministic_and_golden` - the rest pose and a walking frame per family, hashed.
- `content.packs_round_trip_and_reject_nonsense` - every loaded pack survives a write and re-read
  unchanged, and the loader rejects each of the mistakes listed above.
- `motion.tuning_keys_are_declared_and_in_range` - every tuning value a family writes is a declared key
  with a value inside its declared range.

## Cost

Reading a pack happens once. Sampling a genome - the only path that touches a pack - costs about
**2 µs** more than reading the same numbers from code fields, out of roughly 70 µs to sample a genome and
1.3 ms to build the creature, once per creature, behind the model cache. Nothing about a pack is read
per frame, per simulation step or per pixel.
