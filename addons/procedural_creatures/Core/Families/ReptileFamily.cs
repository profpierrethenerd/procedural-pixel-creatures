// ---------------------------------------------------------------------------
// SHARED: used by both the workshop editor and the test area.
// ---------------------------------------------------------------------------
// Procedural Pixel Creatures - family 3: reptiles and dragons (lizards, crocodiles, tortoises,
// salamanders, drakes and winged dragons). Low slung bodies on sprawling or semi-erect legs, long
// heavy tails, scales; dragons may carry membrane wings and fly.

using System;
using System.Collections.Generic;
using PixelCreatures.Core.Anatomy;
using PixelCreatures.Core.Content;
using PixelCreatures.Core.Genetics;
using PixelCreatures.Core.Shapes;

namespace PixelCreatures.Core.Families
{
    public sealed class ReptileFamily : CreatureFamilyBase
    {
        public const string FamilyId = "reptile";
        public const string FamilyDisplayName = "Reptiles & Dragons";
        public const string FamilyDescription = "Lizards, crocodiles, turtles, salamanders, wyrms and winged dragons: low bodies on splayed or partly upright legs, long tails and scales. Membrane-winged dragons can fly.";
        public override string Id => FamilyId;
        public override string DisplayName => FamilyDisplayName;
        public override string Description => FamilyDescription;
        public override int Order => 30;

        private static readonly ArchetypeInfo[] ArchetypeList =
        {
            new ArchetypeInfo("lizard", "Lizard", 1.2),
            new ArchetypeInfo("crocodile", "Crocodile", 0.9),
            new ArchetypeInfo("tortoise", "Tortoise", 0.8),
            new ArchetypeInfo("salamander", "Salamander", 0.8),
            new ArchetypeInfo("drake", "Drake", 1.0),
            new ArchetypeInfo("dragon", "Dragon", 1.1),
        };

        public override IReadOnlyList<ArchetypeInfo> Archetypes => ArchetypeList;

        public static readonly (string, string)[] Forms =
        {
            ("lizard", "Lizard"), ("crocodile", "Crocodile"), ("tortoise", "Tortoise"), ("salamander", "Salamander"), ("drake", "Drake"), ("dragon", "Dragon"),
        };
        public static readonly (string, string)[] Stances = { ("sprawling", "Sprawling"), ("erect", "Erect") };
        public static readonly (string, string)[] Crests = { ("none", "None"), ("frill", "Frill"), ("crest", "Crest"), ("spines", "Spines") };
        public static readonly (string, string)[] HornKinds = { ("none", "None"), ("short", "Short"), ("curved", "Curved"), ("backswept", "Swept back"), ("ram", "Ram"), ("nasal", "Nasal") };
        public static readonly (string, string)[] TeethKinds = { ("none", "None"), ("small", "Small"), ("fangs", "Fangs"), ("sabre", "Sabre") };
        public static readonly (string, string)[] EyeStyles = { ("slit", "Slit pupils"), ("bead", "Beady"), ("round", "Round"), ("glow", "Glowing") };
        public static readonly (string, string)[] TailTips = { ("plain", "Plain"), ("club", "Club"), ("spade", "Spade"), ("fin", "Fin"), ("rattle", "Rattle") };
        public static readonly (string, string)[] BackKinds = { ("none", "None"), ("spikes", "Spikes"), ("plates", "Plates"), ("ridge", "Ridge"), ("sail", "Sail"), ("shell", "Shell") };
        public static readonly (string, string)[] WingKinds = { ("none", "None"), ("wings", "Wings") };
        public static readonly (string, string)[] ShellShapes = { ("dome", "Dome"), ("flat", "Flat"), ("high", "High"), ("spiked", "Spiked") };

        protected override GeneSchema CreateSchema()
        {
            var b = new GeneSchemaBuilder(Id);
            b.Group("body", "Body", GeneStream.Anatomy)
             .Choice("form", "Body type", Forms, "lizard", "Archetype used as a template for proportions and features when rerolling.", 0.05)
             .Float("size", "Size", 0, 1, 0.5, "", 0.08)
             .Float("mass", "Mass", 0, 1, 0.5, "Slender to heavy.", 0.1)
             .Float("torso.length", "Torso length", 0, 1, 0.55, "", 0.1)
             .Float("torso.width", "Torso width", 0, 1, 0.55, "", 0.1)
             .Float("torso.chest", "Torso chest", 0, 1, 0.5, "", 0.1);
            b.Group("neck", "Neck", GeneStream.Anatomy)
             .Float("neck.length", "Neck length", 0, 1, 0.3, "", 0.1)
             .Float("neck.thickness", "Neck thickness", 0, 1, 0.6, "", 0.1)
             .Float("neck.carriage", "Neck carriage", 0, 1, 0.35, "", 0.1);
            b.Group("head", "Head", GeneStream.Anatomy)
             .Float("head.size", "Head size", 0, 1, 0.5, "", 0.1)
             .Float("head.snout", "Head snout", 0, 1, 0.5, "", 0.1)
             .Float("head.snoutWidth", "Head snout width", 0, 1, 0.45, "", 0.1)
             .Float("head.jaw", "Head jaw", 0, 1, 0.5, "", 0.1)
             .Float("head.brow", "Head brow", 0, 1, 0.45, "", 0.1)
             .Choice("head.teeth", "Head teeth", TeethKinds, "small", "", 0.1)
             .Float("head.eyeSize", "Head eye size", 0, 1, 0.45, "", 0.1)
             .Choice("head.eyeStyle", "Head eye style", EyeStyles, "slit", "", 0.08)
             .Choice("head.crest", "Head crest", Crests, "none", "", 0.1)
             .Choice("head.horns", "Head horns", HornKinds, "none", "", 0.1)
             .Float("head.hornSize", "Head horn size", 0, 1, 0.5, "", 0.1);
            b.Group("legs", "Legs", GeneStream.Anatomy)
             .Float("legs.length", "Legs length", 0, 1, 0.35, "", 0.1)
             .Float("legs.thickness", "Legs thickness", 0, 1, 0.5, "", 0.1)
             .Choice("legs.stance", "Legs stance", Stances, "sprawling", "", 0.08)
             .Float("legs.claws", "Legs claws", 0, 1, 0.5, "", 0.1);
            b.Group("tail", "Tail", GeneStream.Anatomy)
             .Float("tail.length", "Tail length", 0, 1, 0.65, "", 0.1)
             .Float("tail.thickness", "Tail thickness", 0, 1, 0.55, "", 0.1)
             .Float("tail.curl", "Tail curl", 0, 1, 0.2, "", 0.1)
             .Choice("tail.tip", "Tail tip", TailTips, "plain", "", 0.1);
            b.Group("back", "Back", GeneStream.Anatomy)
             .Choice("back.feature", "Back feature", BackKinds, "none", "", 0.1)
             .Float("back.size", "Back size", 0, 1, 0.5, "", 0.1)
             .Choice("shell.shape", "Shell shape", ShellShapes, "dome", "Only applies to creatures with a shell.", 0.08)
             .Choice("wings.kind", "Wings kind", WingKinds, "none", "Winged dragons can fly.", 0.08)
             .Float("wings.span", "Wings span", 0, 1, 0.55, "", 0.1);
            SharedGenes.AddColorGenes(b);
            SharedGenes.AddPatternGenes(b, "scales");
            SharedGenes.AddMotionGenes(b);
            return b.Build();
        }

        // ------------------------------------------------------------------ sampling

        /// <summary>The loaded content pack of this family.</summary>
        private static FamilyContent Pack => CreatureContent.Require(FamilyId);

        public override void SampleAnatomy(double[] v, Rng rng, string arch)
        {
            var p = Pack.Archetype(arch);
            SetChoice(v, "form", arch);
            const double sp = 0.11;
            // The order of these calls is the random stream: rearranging them changes every creature.
            Around(v, rng, "size", p.Value("size"), p.Spread("size", 0.13));
            Around(v, rng, "mass", p.Value("mass"), sp);
            Around(v, rng, "torso.length", p.Value("torso.length"), sp);
            Around(v, rng, "torso.width", p.Value("torso.width"), sp);
            Around(v, rng, "torso.chest", p.Value("torso.chest"), sp);
            Around(v, rng, "neck.length", p.Value("neck.length"), sp);
            Around(v, rng, "neck.thickness", p.Value("neck.thickness"), sp);
            Around(v, rng, "neck.carriage", p.Value("neck.carriage"), sp);
            Around(v, rng, "head.size", p.Value("head.size"), sp);
            Around(v, rng, "head.snout", p.Value("head.snout"), sp);
            Around(v, rng, "head.snoutWidth", p.Value("head.snoutWidth"), sp);
            Around(v, rng, "head.jaw", p.Value("head.jaw"), sp);
            Around(v, rng, "head.brow", p.Value("head.brow"), sp);
            SetChoice(v, "head.teeth", PickWeighted(rng, p.Choice("head.teeth")));
            Around(v, rng, "head.eyeSize", p.Value("head.eyeSize"), sp);
            SetChoice(v, "head.eyeStyle", PickWeighted(rng, p.Choice("head.eyeStyle")));
            SetChoice(v, "head.crest", PickWeighted(rng, p.Choice("head.crest")));
            SetChoice(v, "head.horns", PickWeighted(rng, p.Choice("head.horns")));
            Around(v, rng, "head.hornSize", p.Value("head.hornSize"), sp);
            Around(v, rng, "legs.length", p.Value("legs.length"), sp);
            Around(v, rng, "legs.thickness", p.Value("legs.thickness"), sp);
            SetChoice(v, "legs.stance", PickWeighted(rng, p.Choice("legs.stance")));
            Around(v, rng, "legs.claws", p.Value("legs.claws"), sp);
            Around(v, rng, "tail.length", p.Value("tail.length"), sp);
            Around(v, rng, "tail.thickness", p.Value("tail.thickness"), sp);
            Around(v, rng, "tail.curl", p.Value("tail.curl"), sp);
            SetChoice(v, "tail.tip", PickWeighted(rng, p.Choice("tail.tip")));
            SetChoice(v, "back.feature", PickWeighted(rng, p.Choice("back.feature")));
            Around(v, rng, "back.size", p.Value("back.size"), sp);
            SetChoice(v, "wings.kind", PickWeighted(rng, p.Choice("wings.kind")));
            Around(v, rng, "wings.span", p.Value("wings.span"), sp);
            SetChoice(v, "shell.shape", PickWeighted(rng, p.Choice("shell.shape")));
        }

        public override FamilyStyleHints StyleHints(string arch) => Pack.StyleHints(arch);

        public override void AdjustSample(double[] values, Rng rng, string arch)
        {
            // glowing eyes only make sense with a glow gene
            if (Schema.Get("head.eyeStyle").Options[(int)values[Schema.IndexOf("head.eyeStyle")]].Id == "glow")
                Set(values, "color.glow", Math.Max(values[Schema.IndexOf("color.glow")], 0.6));
        }

        public override CreatureAnatomy BuildAnatomy(CreatureGenome g, CreatureRegistry registry)
        {
            var b = new AnatomyBuilder(Id, g.AnatomySeed);
            string form = g.GetChoice("form");
            b.Trait(form);
            string backF = g.GetChoice("back.feature");
            bool shell = backF == "shell";
            bool winged = g.GetChoice("wings.kind") == "wings";
            string stance = g.GetChoice("legs.stance");
            bool sprawl = stance == "sprawling";

            double size = g.Get("size");
            double baseL = DMath.Lerp(11, 36, DMath.Pow(size, 1.05));
            double L = baseL * DMath.Lerp(0.85, 1.45, g.Get("torso.length"));
            double mass = g.Get("mass");
            double R = baseL * DMath.Lerp(0.16, 0.28, mass);
            double chestR = R * DMath.Lerp(0.95, 1.2, g.Get("torso.chest"));
            double hipR = R * DMath.Lerp(1.02, 0.85, g.Get("torso.chest"));
            double wz = DMath.Lerp(0.95, 1.45, g.Get("torso.width"));
            double legLenG = g.Get("legs.length");
            double hipH = sprawl ? Math.Max(hipR * 0.9 + 0.8, baseL * DMath.Lerp(0.22, 0.42, legLenG))
                                 : Math.Max(hipR * 0.95 + 1.2, baseL * DMath.Lerp(0.38, 0.85, legLenG));
            double shoulderH = hipH * (winged ? 1.06 : 1.0);

            int root = b.Bone("root", -1, Vec3.Zero, BoneRole.Root);
            Vec3 P = new Vec3(-L / 2, hipH, 0);
            Vec3 C = new Vec3(L / 2, shoulderH, 0);
            Vec3 spineDir = (C - P).Normalized();
            int pelvis = b.BoneAlong("pelvis", root, P, spineDir, Vec3.UnitY, BoneRole.Pelvis, 0, L / 2);
            int spine = b.BoneAlong("spine", pelvis, (P + C) * 0.5, spineDir, Vec3.UnitY, BoneRole.Spine, 0, L / 2);
            int chest = b.BoneAlong("chest", spine, C, spineDir, Vec3.UnitY, BoneRole.Chest, 0, chestR);
            b.Rig.Root = root; b.Rig.Pelvis = pelvis; b.Rig.Chest = chest;
            b.Rig.Spine = new ChainRig { Name = "spine", Bones = new[] { pelvis, spine, chest }, Lengths = new[] { L / 2, L / 2 }, TotalLength = L };

            double blend = DMath.Clamp(R * 0.35, 1.5, 4.0);
            int body = b.Group("body", blend);
            double dom = L + hipR + chestR;
            var rump = b.Ellipsoid(body, pelvis, new Vec3(-hipR * 0.2, 0, 0), new Vec3(hipR * 1.2, hipR * 0.85, hipR * wz * 0.95), MaterialSlot.Primary, PatternDomain.Body, 0, 0.3);
            rump.DomainLength = dom; rump.Tag = "rump";
            var mid = b.Ellipsoid(body, spine, new Vec3(0, -R * 0.08, 0), new Vec3(L * 0.5, R * 0.9, R * wz), MaterialSlot.Primary, PatternDomain.Body, 0.15, 0.85);
            mid.DomainLength = dom; mid.Tag = "barrel";
            var chestP = b.Ellipsoid(body, chest, new Vec3(chestR * 0.05, 0, 0), new Vec3(chestR * 1.15, chestR * 0.92, chestR * wz * 0.92), MaterialSlot.Primary, PatternDomain.Body, 0.7, 1.0);
            chestP.DomainLength = dom; chestP.Tag = "chest";

            // ---- neck & head
            double neckLen = baseL * DMath.Lerp(0.08, 0.7, g.Get("neck.length"));
            double carriage = DMath.Lerp(4, 58, g.Get("neck.carriage")) * DMath.Deg2Rad;
            Vec3 neckDir = new Vec3(DMath.Cos(carriage), DMath.Sin(carriage), 0);
            double skullL = baseL * DMath.Lerp(0.26, 0.4, g.Get("head.size"));
            double skullH = skullL * (form == "salamander" ? 0.62 : 0.7);
            double skullW = skullL * (form == "salamander" ? 1.0 : 0.8);
            double neckTh = g.Get("neck.thickness");
            double nr0 = Math.Max(1.2, chestR * DMath.Lerp(0.5, 0.85, neckTh));
            double nr1 = Math.Max(1.0, Math.Min(nr0, skullH * DMath.Lerp(0.45, 0.6, neckTh)));
            Vec3 N0 = C + new Vec3(chestR * 0.55, chestR * 0.2, 0);
            int neck0 = b.BoneAlong("neck.0", chest, N0, neckDir, Vec3.UnitY, BoneRole.Neck, 0, neckLen * 0.5);
            int neck1 = b.BoneAlong("neck.1", neck0, N0 + neckDir * (neckLen * 0.5), neckDir, Vec3.UnitY, BoneRole.Neck, 0, neckLen * 0.5);
            Vec3 Hj = N0 + neckDir * neckLen;
            string teeth = g.GetChoice("head.teeth");
            string eye = g.GetChoice("head.eyeStyle");
            var hs = new HeadSpec
            {
                ParentBone = neck1,
                Position = Hj,
                Forward = new Vec3(1, -DMath.Lerp(0.0, 0.35, g.Get("neck.carriage")), 0),
                SkullLength = skullL,
                SkullHeight = skullH,
                SkullWidth = skullW,
                SkullOffset = 0.25,
                SnoutLength = skullL * DMath.Lerp(0.2, 1.6, g.Get("head.snout")),
                SnoutRadius = skullH * DMath.Lerp(0.3, 0.42, g.Get("head.snoutWidth")),
                SnoutTaper = DMath.Lerp(0.6, 0.95, g.Get("head.snoutWidth")),
                SnoutDrop = 0.04,
                SnoutHeight = -0.1,
                SnoutWidth = DMath.Lerp(0.9, 1.45, g.Get("head.snoutWidth")),
                NoseSize = form == "salamander" ? 0.0 : 0.55,
                DarkNose = false,
                JawLength = DMath.Lerp(0.85, 1.0, g.Get("head.jaw")),
                JawRadius = skullH * DMath.Lerp(0.18, 0.3, g.Get("head.jaw")),
                JawDepth = DMath.Lerp(0.6, 1.0, g.Get("head.jaw")),
                Brow = g.Get("head.brow"),
                Cheeks = form == "salamander" ? 0.3 : 0.0,
                EyeSize = DMath.Clamp(DMath.Lerp(1.3, 3.6, g.Get("head.eyeSize")) * Math.Sqrt(skullL / 9.0), 1.3, 5.0),
                EyeStyle = QuadrupedFamily.ParseEye(eye),
                EyeForward = form == "crocodile" ? 0.25 : 0.4,
                EyeHeight = form == "crocodile" ? 0.75 : 0.4,
                EyeAspect = eye == "slit" ? 1.2 : 1.0,
                Teeth = teeth switch { "none" => TeethKind.None, "fangs" => TeethKind.Fangs, "sabre" => TeethKind.Sabre, _ => TeethKind.Small },
                TeethSize = DMath.Clamp(skullL / 8.0, 0.8, 1.6),
                Group = body,
                DomainLength = skullL * 2.2,
                JawOpenMax = form == "crocodile" ? 0.8 : 0.65,
                Nostrils = form != "salamander",
            };
            if (form == "tortoise") { hs.Teeth = TeethKind.Beak; hs.SnoutMaterial = MaterialSlot.Primary; hs.JawOpenMax = 0.45; }
            var head = Heads.Build(b, hs);
            var nk0 = b.Segment(body, neck0, nr0, neck1, (nr0 + nr1) * 0.5, MaterialSlot.Primary, PatternDomain.Neck, 0, 0.5);
            nk0.DomainLength = neckLen + 2;
            var nk1 = b.Cone(body, neck1, Vec3.Zero, (nr0 + nr1) * 0.5, head.Head, head.SkullCenterLocal * 0.5, nr1, MaterialSlot.Primary, PatternDomain.Neck, 0.5, 1.0);
            nk1.DomainLength = neckLen + 2;
            b.Rig.Neck = new ChainRig { Name = "neck", Bones = new[] { neck0, neck1, head.Head }, Lengths = new[] { neckLen * 0.5, neckLen * 0.5 }, TotalLength = neckLen };

            string crest = g.GetChoice("head.crest");
            if (crest != "none") BuildCrest(b, crest, head, skullL, skullH, skullW);
            string horns = g.GetChoice("head.horns");
            if (horns != "none")
            {
                Horns.Build(b, new HornSpec
                {
                    Kind = QuadrupedFamily.ParseHorn(horns),
                    HeadBone = head.Head,
                    Base = head.SkullCenterLocal + new Vec3(-skullL * 0.1, skullH * 0.4, skullW * 0.25),
                    Front = head.SnoutTipLocal + new Vec3(-hs.SnoutLength * 0.3, hs.SnoutRadius * 0.7, 0),
                    Size = skullL * DMath.Lerp(0.45, 1.4, g.Get("head.hornSize")),
                    Thickness = DMath.Lerp(0.8, 1.2, mass),
                });
                b.Trait("horns:" + horns);
            }

            // ---- tail (heavy, low; drags when it droops)
            double tailLen = baseL * DMath.Lerp(0.4, 1.9, g.Get("tail.length"));
            string tip = g.GetChoice("tail.tip");
            double tr0 = Math.Max(1.0, hipR * DMath.Lerp(0.45, 0.85, g.Get("tail.thickness")));
            if (tailLen > 3)
            {
                b.Rig.Tail = Chains.Build(b, new ChainSpec
                {
                    Name = "tail",
                    ParentBone = pelvis,
                    Base = P + new Vec3(-hipR * 0.95, 0, 0),
                    Direction = new Vec3(-1, -0.18, 0),
                    Length = tailLen,
                    Segments = DMath.Clamp((int)Math.Round(tailLen / 3.2), 4, 12),
                    RadiusBase = tr0,
                    RadiusTip = Math.Max(0.45, tr0 * 0.2),
                    TaperPower = 0.8,
                    Curl = DMath.Lerp(-0.2, 2.2, g.Get("tail.curl")),
                    Tip = tip switch { "club" => TailTip.Club, "spade" => TailTip.Spade, "fin" => TailTip.Fin, "rattle" => TailTip.Rattle, _ => TailTip.Plain },
                    TipSize = DMath.Clamp(tr0 * 0.75, 0.9, 2.6),
                    Group = body,
                    Stiffness = DMath.Lerp(0.35, 0.7, g.Get("tail.thickness")),
                    Droop = 0.75,
                });
            }

            // ---- legs
            double legTh = g.Get("legs.thickness");
            double claws = g.Get("legs.claws");
            for (int pair = 0; pair < 2; pair++)
            {
                bool front = pair == 0;
                for (int side = -1; side <= 1; side += 2)
                {
                    double bodyR = front ? chestR : hipR;
                    Vec3 hipJ = front
                        ? C + new Vec3(chestR * 0.15, -chestR * 0.35, side * chestR * wz * 0.72)
                        : P + new Vec3(hipR * 0.1, -hipR * 0.3, side * hipR * wz * 0.78);
                    double spread = sprawl ? bodyR * wz * 1.65 + hipJ.Y * 0.55 : bodyR * wz * 0.85;
                    Vec3 contact = new Vec3(hipJ.X + (front ? L * 0.06 : -L * 0.03), 0, side * spread);
                    double rTop = Math.Max(1.2, bodyR * DMath.Lerp(0.36, 0.6, legTh));
                    double dist = (contact - hipJ).Length;
                    var spec = new LegSpec
                    {
                        Name = (front ? "front" : "hind") + (side < 0 ? "L" : "R"),
                        Side = side, Pair = pair, Front = front,
                        AnchorBone = front ? chest : pelvis,
                        Hip = hipJ, Contact = contact,
                        Style = sprawl ? LegStyle.Sprawling : LegStyle.Digitigrade,
                        Length = sprawl ? dist * 1.25 + rTop : hipJ.Y * (front ? 1.18 : 1.3),
                        Upper = sprawl ? 0.44 : 0.38, Lower = sprawl ? 0.4 : 0.37, Distal = sprawl ? 0.16 : 0.25,
                        RadiusTop = rTop,
                        RadiusKnee = Math.Max(0.9, rTop * 0.7),
                        RadiusAnkle = Math.Max(0.75, rTop * 0.5),
                        RadiusFoot = Math.Max(0.75, rTop * 0.5),
                        Haunch = front ? 0.8 : 1.05,
                        PawLength = Math.Max(1.8, rTop * 1.9),
                        PawRadius = Math.Max(0.8, rTop * 0.6),
                        Claws = claws > 0.3 ? 3 : 0,
                        ClawSize = DMath.Lerp(0.5, 1.5, claws) * Math.Sqrt(baseL / 24.0),
                        LiftHeight = Math.Max(1.4, hipJ.Y * 0.28),
                        MetaAngle = front ? 10 : 22,
                        BlendRadius = DMath.Clamp(rTop * 0.45, 0.8, 2.2),
                        DomainLength = dist,
                    };
                    var leg = Limbs.Build(b, spec);
                    bool left = side < 0;
                    // lateral sequence walk: LH -> LF -> RH -> RF
                    leg.Phase = (front, left) switch { (false, true) => 0.0, (true, true) => 0.25, (false, false) => 0.5, _ => 0.75 };
                    b.Rig.Legs.Add(leg);
                }
            }

            // ---- back features
            double bsz = g.Get("back.size");
            if (shell)
            {
                // domed carapace with a rim, plates texture from the accent ramp
                int sg = b.Group("shell", 1.2, 0, GroupFlags.CreaseShade, 0.3);
                string shape = g.GetChoice("shell.shape");
                double shL = (L + hipR + chestR) * 0.6 * DMath.Lerp(0.9, 1.12, bsz);
                double shH = shL * shape switch { "flat" => DMath.Lerp(0.26, 0.34, bsz), "high" => DMath.Lerp(0.6, 0.74, bsz), _ => DMath.Lerp(0.42, 0.58, bsz) };
                double shW = Math.Max(R * wz * 1.45, shL * 0.78) * (shape == "flat" ? 1.1 : 1.0);
                var dome = b.Ellipsoid(sg, spine, new Vec3(-L * 0.03, R * 0.35, 0), new Vec3(shL, shH, shW), MaterialSlot.Marking, PatternDomain.Body, 0.1, 0.9);
                dome.Flags |= PrimFlags.Scutes | PrimFlags.ShadowCaster;
                dome.FacetSeed = (uint)(g.AnatomySeed & 0xFFFFF) | 1u;
                dome.DomainLength = dom;
                dome.Tag = "shell";
                var rim = b.Ellipsoid(sg, spine, new Vec3(-L * 0.03, R * 0.0, 0), new Vec3(shL * 1.05, Math.Max(1.0, R * 0.4), shW * 1.06), MaterialSlot.Secondary, PatternDomain.None);
                rim.Flags |= PrimFlags.NoPattern;
                rim.ShadeBias = -1;
                rim.Tag = "shell.rim";
                b.Trait("shell");
                if (shape == "spiked")
                {
                    // three keels of pointed scutes (alligator snapping turtle)
                    var sx = b.RestWorld(spine);
                    Vec3 sc = new Vec3(-L * 0.03, R * 0.35, 0);
                    var ks = new DorsalSpec { Kind = DorsalKind.Spikes, Size = Math.Max(1.4, shH * 0.32), Material = MaterialSlot.Marking, Name = "keel" };
                    for (int row = -1; row <= 1; row++)
                    {
                        double zr = row * 0.55;
                        for (int i = 0; i < 4; i++)
                        {
                            double xr = DMath.Lerp(-0.62, 0.55, i / 3.0);
                            double yr = Math.Sqrt(Math.Max(0.02, 1 - xr * xr - zr * zr));
                            Vec3 local = sc + new Vec3(xr * shL, yr * shH, zr * shW);
                            Vec3 nrm = sx.Dir(new Vec3(xr / shL, yr / shH, zr / shW)).NormalizedOr(Vec3.UnitY);
                            ks.Anchors.Add((spine, sx.Point(local), (nrm + Vec3.UnitY * 0.6).Normalized(), row == 0 ? 1.0 : 0.75));
                        }
                    }
                    Dorsal.Build(b, ks);
                    b.Trait("shell:spiked");
                }
                else if (shape != "dome") b.Trait("shell:" + shape);
            }
            else if (backF != "none")
            {
                var ds = new DorsalSpec
                {
                    Kind = backF switch { "spikes" => DorsalKind.Spikes, "plates" => DorsalKind.Plates, "ridge" => DorsalKind.Ridge, "sail" => DorsalKind.Sail, _ => DorsalKind.None },
                    Size = baseL * DMath.Lerp(0.07, 0.2, bsz) * (backF == "sail" ? 2.2 : 1.0),
                    Material = backF == "ridge" ? MaterialSlot.Primary : MaterialSlot.Accent,
                    BodyGroup = backF == "ridge" ? body : -1,
                };
                int n = DMath.Clamp((int)Math.Round((L + neckLen * 0.5) / DMath.Lerp(4.5, 3.0, bsz)), 3, 10);
                for (int i = 0; i < n; i++)
                {
                    double t = (i + 0.5) / n;
                    double x = DMath.Lerp(-L / 2 - hipR * 0.6, L / 2 + chestR * 0.4, t);
                    double top = Math.Max(EllTop(x, P.X - hipR * 0.2, P.Y, hipR * 1.2, hipR * 0.85), Math.Max(EllTop(x, (P.X + C.X) / 2, (P.Y + C.Y) / 2 - R * 0.08, L * 0.5, R * 0.9), EllTop(x, C.X + chestR * 0.05, C.Y, chestR * 1.15, chestR * 0.92)));
                    int bone = t < 0.33 ? pelvis : (t < 0.66 ? spine : chest);
                    double scale = backF == "sail" ? 0.4 + 0.8 * DMath.Sin(DMath.Pi * t) : 0.7 + 0.5 * DMath.Sin(DMath.Pi * DMath.Lerp(0.2, 0.9, t));
                    ds.Anchors.Add((bone, new Vec3(x, top - 0.3, 0), Vec3.UnitY, scale));
                }
                Dorsal.Build(b, ds);
                b.Trait("back:" + backF);
            }

            // ---- wings (dragons)
            double span = 0;
            if (winged)
            {
                span = baseL * DMath.Lerp(1.0, 2.1, g.Get("wings.span"));
                Wings.BuildPair(b, new WingSpec
                {
                    Kind = WingKind.Membrane,
                    AnchorBone = chest,
                    Root = C + new Vec3(-chestR * 0.1, chestR * 0.55, chestR * wz * 0.45),
                    Span = span,
                    Chord = span * 0.45,
                    Raise = 0.35,
                    SweepBack = 0.35,
                    BoneRadius = Math.Max(0.7, R * 0.22),
                    Fingers = 3,
                    BodyBone = pelvis,
                    BodyAttach = P + new Vec3(hipR * 0.3, hipR * 0.5, hipR * wz * 0.5),
                    ClawSize = DMath.Clamp(baseL / 20.0, 0.7, 1.5),
                });
                b.Trait("wings");
            }

            // ---- rig semantics & metrics
            b.Rig.Locomotion = winged ? LocomotionKind.Fly : LocomotionKind.Legged;
            b.Rig.LocomotionModule = winged ? "flight" : "legged";
            if (winged)
            {
                b.Rig.SetTune("flight.flapHz", DMath.Lerp(2.6, 1.6, size));
                b.Rig.Altitude = Math.Max(12, hipH + baseL * 0.9);
            }
            b.Rig.Action = form switch
            {
                "crocodile" => ActionStyle.Bite,
                "tortoise" => ActionStyle.Bite,
                "salamander" => ActionStyle.TailSwipe,
                "drake" => tip == "club" ? ActionStyle.TailSwipe : ActionStyle.Roar,
                "dragon" => winged ? ActionStyle.WingBuffet : ActionStyle.Roar,
                _ => tip == "club" || tip == "spade" ? ActionStyle.TailSwipe : ActionStyle.Bite,
            };
            // Slam is the head-charge every reptile can attempt, not just its default.
            b.Rig.ActionCatalogueStyles = new[] { ActionStyle.Bite, ActionStyle.Roar, ActionStyle.Slam, ActionStyle.TailSwipe, ActionStyle.WingBuffet };
            b.Rig.Rest = RestStyle.LieDown;
            b.Rig.SetTune("gait.walkDuty", sprawl ? 0.7 : 0.64);
            b.Rig.SetTune("gait.runDuty", sprawl ? 0.45 : 0.36);
            b.Rig.SetTune("gait.gallop", sprawl || form == "tortoise" ? 0 : 0.6);
            b.Rig.SetTune("rest.bodyHeight", Math.Max(R * 0.95, 1.5));
            b.Metrics.LegLength = Math.Max(hipH, 3) * (sprawl ? 1.3 : 1.0);
            b.Metrics.HipHeight = hipH;
            b.Metrics.BackHeight = hipH + R;
            b.Metrics.BodyLength = L + hipR + chestR + neckLen + skullL + tailLen * 0.6;
            b.Metrics.Mass = DMath.Pow(baseL / 26.0, 3) * DMath.Lerp(0.6, 1.6, mass) * (shell ? 1.4 : 1.0);
            double legL = b.Metrics.LegLength;
            double slow = form == "tortoise" ? 0.55 : 1.0;
            b.Metrics.WalkSpeed = Math.Sqrt(0.3 * 400 * legL) * DMath.Lerp(0.8, 1.05, g.GetOr("motion.speed", 0.5)) * slow;
            b.Metrics.RunSpeed = Math.Sqrt(2.0 * 400 * legL) * DMath.Lerp(0.8, 1.2, g.GetOr("motion.speed", 0.5)) * slow * (winged ? 1.5 : 1.0);
            b.Metrics.PatternScale = DMath.Clamp(Math.Sqrt(baseL / 26.0), 0.75, 1.5);
            // big horns sweep forwards when the head dips (bites, charges): reserve room for them
            double hornReach = horns != "none" ? skullL * DMath.Lerp(0.45, 1.4, g.Get("head.hornSize")) * 0.3 : 0;
            // long heavy tails lag behind when the body turns quickly (spring chain): extra room for the tip
            b.AnimationMargin = Math.Max(7, baseL * 0.32 + hornReach + tailLen * 0.06);
            b.ExtraHeadroom = winged ? Math.Max(8, span * 0.9 + b.Rig.Altitude) : Math.Max(4, skullL * 0.9 + neckLen * 0.3);
            return b.Build(g.AnatomyKey);
        }

        private static void BuildCrest(AnatomyBuilder b, string crest, HeadResult head, double skullL, double skullH, double skullW)
        {
            var hx = b.RestWorld(head.Head);
            switch (crest)
            {
                case "frill":
                {
                    // neck frill: a fan of membrane triangles behind the skull
                    int g = b.Group("frill", 0.4, 0, GroupFlags.NoFarShade, -0.4);
                    Vec3 c = head.SkullCenterLocal + new Vec3(-skullL * 0.45, 0, 0);
                    double r = skullH * 0.95;
                    for (int i = 0; i < 5; i++)
                    {
                        double a0 = DMath.Lerp(-1.4, 1.4, i / 5.0), a1 = DMath.Lerp(-1.4, 1.4, (i + 1) / 5.0);
                        Vec3 p0 = c + new Vec3(-r * 0.2, DMath.Cos(a0) * r, DMath.Sin(a0) * r * 1.1);
                        Vec3 p1 = c + new Vec3(-r * 0.2, DMath.Cos(a1) * r, DMath.Sin(a1) * r * 1.1);
                        var t = b.Triangle(g, head.Head, c, head.Head, p0, head.Head, p1, MaterialSlot.Membrane, PatternDomain.Fin);
                        t.Flags |= PrimFlags.TwoSided | PrimFlags.Translucent | PrimFlags.NoShadow;
                        t.DomainLength = r;
                    }
                    break;
                }
                case "crest":
                {
                    int g = b.Group("crest", 0.4, 0, GroupFlags.None, -0.2);
                    Vec3 a = head.SkullCenterLocal + new Vec3(skullL * 0.3, skullH * 0.4, 0);
                    Vec3 z = head.SkullCenterLocal + new Vec3(-skullL * 0.6, skullH * 0.3, 0);
                    Vec3 top = head.SkullCenterLocal + new Vec3(-skullL * 0.35, skullH * 1.2, 0);
                    var t = b.Triangle(g, head.Head, a, head.Head, top, head.Head, z, MaterialSlot.Accent, PatternDomain.None);
                    t.Flags |= PrimFlags.TwoSided | PrimFlags.NoPattern;
                    break;
                }
                default: // spines around the back of the skull
                {
                    var ds = new DorsalSpec { Kind = DorsalKind.Spikes, Size = skullL * 0.45, Material = MaterialSlot.Accent };
                    for (int i = 0; i < 5; i++)
                    {
                        double a = DMath.Lerp(-1.2, 1.2, i / 4.0);
                        Vec3 local = head.SkullCenterLocal + new Vec3(-skullL * 0.4, DMath.Cos(a) * skullH * 0.45, DMath.Sin(a) * skullW * 0.45);
                        Vec3 nrm = hx.Dir(new Vec3(-0.8, DMath.Cos(a), DMath.Sin(a))).Normalized();
                        ds.Anchors.Add((head.Head, hx.Point(local), nrm, 0.8));
                    }
                    Dorsal.Build(b, ds);
                    break;
                }
            }
        }

        private static double EllTop(double x, double cx, double cy, double rx, double ry)
        {
            double t = (x - cx) / rx;
            if (Math.Abs(t) >= 1) return 0;
            return cy + ry * Math.Sqrt(1 - t * t);
        }
    }
}
