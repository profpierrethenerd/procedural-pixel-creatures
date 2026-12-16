// ---------------------------------------------------------------------------
// WORKSHOP EDITOR: this file belongs to the workshop editor (scene res://workshop/Main.tscn).
// ---------------------------------------------------------------------------
// Procedural Pixel Creature Workshop - pixel-perfect stage: a low resolution SubViewport shown with an
// integer zoom and nearest filtering, a world anchored procedural background and a follow camera.

using System;
using System.Collections.Generic;
using Godot;
using PixelCreatures.Core;
using PixelCreatures.Core.Anatomy;
using PixelCreatures.Core.Rendering;
using PixelCreatures.Runtime;

namespace PixelCreatures.Workshop
{
    public enum StageBackground
    {
        Grass,
        Meadow,
        Dirt,
        Sand,
        Water,
        Neutral,
        Dark,
    }

    /// <summary>Draws the ground as world anchored tiles around the camera.</summary>
    public partial class GroundLayer : Node2D
    {
        private static readonly Dictionary<StageBackground, ImageTexture> Cache = new Dictionary<StageBackground, ImageTexture>();
        public StageBackground Kind = StageBackground.Grass;
        public new Rect2 Visible;
        public const int TileSize = 128;

        public static ImageTexture TileFor(StageBackground kind)
        {
            if (Cache.TryGetValue(kind, out var t)) return t;
            var gk = kind switch
            {
                StageBackground.Meadow => GroundKind.Meadow,
                StageBackground.Dirt => GroundKind.Dirt,
                StageBackground.Sand => GroundKind.Sand,
                StageBackground.Water => GroundKind.Water,
                _ => GroundKind.Grass,
            };
            t = ImageTexture.CreateFromImage(EnvironmentArt.GroundTile(gk, TileSize, 1234 + (ulong)kind));
            Cache[kind] = t;
            return t;
        }

        public override void _Draw()
        {
            var r = Visible.Grow(TileSize);
            if (Kind == StageBackground.Neutral || Kind == StageBackground.Dark)
            {
                var bg = Kind == StageBackground.Neutral ? Color.Color8(70, 76, 84) : Color.Color8(24, 26, 32);
                var dot = Kind == StageBackground.Neutral ? Color.Color8(84, 91, 100) : Color.Color8(34, 37, 45);
                DrawRect(r, bg);
                int step = 8;
                int x0 = (int)Math.Floor(r.Position.X / step) * step, y0 = (int)Math.Floor(r.Position.Y / step) * step;
                for (int y = y0; y < r.End.Y; y += step)
                    for (int x = x0; x < r.End.X; x += step)
                        if (((x / step + y / step) & 1) == 0) DrawRect(new Rect2(x, y, 1, 1), dot);
                return;
            }
            var tex = TileFor(Kind);
            float tx = Mathf.Floor(r.Position.X / TileSize) * TileSize, ty = Mathf.Floor(r.Position.Y / TileSize) * TileSize;
            DrawTextureRect(tex, new Rect2(tx, ty, Mathf.Ceil(r.Size.X / TileSize + 1) * TileSize, Mathf.Ceil(r.Size.Y / TileSize + 1) * TileSize), true);
        }
    }

    public partial class PixelStage : Control
    {
        public SubViewport Viewport { get; private set; } = null!;
        public TextureRect Display { get; private set; } = null!;
        public Node2D World { get; private set; } = null!;
        public Camera2D Camera { get; private set; } = null!;
        public GroundLayer Ground { get; private set; } = null!;
        public Node2D Entities { get; private set; } = null!;
        private StageWater _water = null!;
        private bool _managedSwimmer;

        /// <summary>Fixed workshop camera zoom used at startup; the preview stays there until the user changes it.</summary>
        public const int DefaultZoom = 2;
        /// <summary>Integer zoom. 0 = automatic fit (small previews without manual zoom controls); the main workshop preview sets <see cref="DefaultZoom"/>.</summary>
        public int Zoom { get; set; }
        public int EffectiveZoom { get; private set; } = DefaultZoom;
        /// <summary>Logical pixels the automatic zoom tries to fit (width, height).</summary>
        public Vector2I TargetLogical { get; set; } = new Vector2I(160, 100);
        public Node2D? Follow { get; set; }
        /// <summary>Frame the model's complete animation canvas, independent of its current pose.</summary>
        public bool FixedFraming { get; set; }
        /// <summary>Centre the camera on the creature's content instead of its ground point.</summary>
        public bool AutoCenter { get; set; } = true;
        public Vector2 FollowOffset { get; set; }

        private CreatureModel? _framedModel;
        private bool _hasFixedFrame;
        private Vector2I _fixedFrameSize;
        private Vector2 _fixedFrameCenter;
        private readonly CreatureRenderer _frameProbeRenderer = new CreatureRenderer();
        private readonly Dictionary<ulong, (Vector2I Size, Vector2 Center)> _fixedFrameCache = new Dictionary<ulong, (Vector2I, Vector2)>();

        /// <summary>
        /// Size and centre (relative to the actor's ground point) of the fixed frame for a model.
        /// The frame is the union of the actually rendered pixels — shadow included — over the rest
        /// pose in all eight facings, padded like the non-fixed auto-fit. Centring on the whole
        /// canvas instead would push the visible creature down whenever the canvas reserves more
        /// empty room above it (flight, raised arms/weapons, long tails) than below.
        /// Cached per model so switching genomes back and forth stays cheap; measured once, on the
        /// main thread, when a model is first framed.
        /// </summary>
        private (Vector2I Size, Vector2 Center) FixedFrameFor(CreatureModel model)
        {
            if (_hasFixedFrame && ReferenceEquals(_framedModel, model)) return (_fixedFrameSize, _fixedFrameCenter);

            if (!_fixedFrameCache.TryGetValue(model.ModelKey, out var frame))
            {
                var canvas = model.Anatomy.Canvas;
                var probe = new PixelFrame(canvas.Width, canvas.Height) { OriginX = canvas.OriginX, OriginY = canvas.OriginY };
                var union = new Rect2I(int.MaxValue, int.MaxValue, 0, 0);
                bool any = false;
                var pose = new CreaturePose(model.Anatomy.Skeleton);
                for (int dir = 0; dir < 8; dir++)
                {
                    var view = ViewSpec.Default(PixelCamera.DirectionYaw(dir));
                    view.DrawShadow = true;
                    view.Quality = 2;
                    _frameProbeRenderer.Render(model.Anatomy, model.Palette, model.Surface, pose, view, probe);
                    if (!probe.ContentBounds(out int x0, out int y0, out int x1, out int y1)) continue;
                    var rect = new Rect2I(x0, y0, x1 - x0, y1 - y0);
                    union = any ? union.Merge(rect) : rect;
                    any = true;
                }

                if (any)
                {
                    // Same padding as the live-content auto-fit below, so fixed and unfixed stages
                    // present the creature at a comparable size.
                    var size = new Vector2I(Math.Max(union.Size.X + 24, 48), Math.Max(union.Size.Y + 20, 40));
                    // Content centre relative to the ground point (the sprite origin sits at
                    // -OriginX, -OriginY), matching CreatureActor.ContentCenter's convention.
                    var center = new Vector2(
                        union.Position.X + union.Size.X * 0.5f - canvas.OriginX,
                        union.Position.Y + union.Size.Y * 0.5f - canvas.OriginY);
                    frame = (size, center);
                }
                else
                {
                    // Nothing rendered (degenerate model): fall back to centring the canvas itself.
                    frame = (new Vector2I(canvas.Width, canvas.Height),
                             new Vector2(canvas.Width * 0.5f - canvas.OriginX, canvas.Height * 0.5f - canvas.OriginY));
                }
                _fixedFrameCache[model.ModelKey] = frame;
            }

            _framedModel = model;
            _fixedFrameSize = frame.Size;
            _fixedFrameCenter = frame.Center;
            _hasFixedFrame = true;
            return frame;
        }

        public StageBackground Background
        {
            get => Ground?.Kind ?? StageBackground.Grass;
            set { if (Ground != null) { Ground.Kind = value; Ground.QueueRedraw(); } }
        }

        public override void _Ready()
        {
            ClipContents = true;
            MouseFilter = MouseFilterEnum.Pass;
            Viewport = new SubViewport
            {
                Name = "Viewport",
                Size = new Vector2I(160, 100),
                TransparentBg = false,
                CanvasItemDefaultTextureFilter = Godot.Viewport.DefaultCanvasItemTextureFilter.Nearest,
                Snap2DTransformsToPixel = true,
                Snap2DVerticesToPixel = true,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
                Disable3D = true,
            };
            AddChild(Viewport);
            World = new Node2D { Name = "World" };
            Viewport.AddChild(World);
            Ground = new GroundLayer { Name = "Ground" };
            World.AddChild(Ground);
            Entities = new Node2D { Name = "Entities", YSortEnabled = true };
            World.AddChild(Entities);
            _water = new StageWater { Stage = this };
            World.AddChild(_water);
            Camera = new Camera2D { Name = "Camera", PositionSmoothingEnabled = false };
            World.AddChild(Camera);
            Camera.MakeCurrent();
            Display = new TextureRect
            {
                Name = "Display",
                Texture = Viewport.GetTexture(),
                TextureFilter = TextureFilterEnum.Nearest,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            AddChild(Display);
            Resized += Relayout;
            Relayout();
        }

        private void Relayout()
        {
            if (Display == null) return;
            var s = Size;
            int zoom = Zoom;
            if (zoom <= 0)
            {
                var target = TargetLogical;
                if (Follow is CreatureActor ca)
                {
                    // Workshop previews reserve room for every pose once, rather than zooming out
                    // whenever walking, turning, a wingbeat or an action expands the silhouette.
                    if (FixedFraming && ca.Model != null)
                    {
                        target = FixedFrameFor(ca.Model).Size;
                    }
                    else if (ca.ContentExtent.X > 0)
                        target = new Vector2I(Math.Max(ca.ContentExtent.X + 24, 48), Math.Max(ca.ContentExtent.Y + 20, 40));
                }
                zoom = Math.Max(1, Math.Min((int)(s.X / Math.Max(1, target.X)), (int)(s.Y / Math.Max(1, target.Y))));
            }
            EffectiveZoom = Math.Clamp(zoom, 1, 16);
            int lw = Math.Max(16, (int)Math.Ceiling(s.X / EffectiveZoom));
            int lh = Math.Max(16, (int)Math.Ceiling(s.Y / EffectiveZoom));
            // odd sizes would put the camera centre between pixels
            if ((lw & 1) == 1) lw++;
            if ((lh & 1) == 1) lh++;
            if (Viewport.Size != new Vector2I(lw, lh)) Viewport.Size = new Vector2I(lw, lh);
            var dispSize = new Vector2(lw * EffectiveZoom, lh * EffectiveZoom);
            Display.Size = dispSize;
            Display.Position = new Vector2(Mathf.Floor((s.X - dispSize.X) / 2), Mathf.Floor((s.Y - dispSize.Y) / 2));
        }

        public void SetZoom(int zoom)
        {
            // Manual zoom only: never (re-)enable automatic fit from the toolbar controls.
            Zoom = Math.Clamp(zoom, 1, 16);
            Relayout();
        }

        public override void _Process(double delta)
        {
            if (Viewport == null) return;
            Relayout();
            Vector2 target = Camera.Position;
            if (Follow != null && IsInstanceValid(Follow))
            {
                target = Follow.GlobalPosition + FollowOffset;
                if (AutoCenter && Follow is CreatureActor ca)
                {
                    if (FixedFraming && ca.Model != null)
                    {
                        // Centre on the visible content (shadow included), not on the middle of the
                        // animation canvas: the canvas reserves uneven empty room above the creature
                        // (flight, raised arms, long tails), which used to push it towards the
                        // bottom of the stage — past the edge for large dragons and golems.
                        target = Follow.GlobalPosition + FollowOffset + FixedFrameFor(ca.Model).Center;
                    }
                    else if (ca.ContentExtent.X > 0) target = Follow.GlobalPosition + ca.ContentCenter;
                }
            }
            Camera.Position = new Vector2(Mathf.Round(target.X), Mathf.Round(target.Y));
            var half = new Vector2(Viewport.Size.X, Viewport.Size.Y) / 2;
            Ground.Visible = new Rect2(Camera.Position - half, Viewport.Size);
            Ground.QueueRedraw();
            _water.Visible = Background == StageBackground.Water;
            _water.QueueRedraw();
            if (Follow is CreatureActor swimmer)
            {
                bool aquatic = swimmer.Model?.Anatomy.Rig.Locomotion == LocomotionKind.Swim;
                bool submerged = aquatic && Background == StageBackground.Water;
                swimmer.WaterLevel = submerged ? 1000 : double.NaN;
                if (aquatic || _managedSwimmer) swimmer.DrawShadow = !submerged;
                _managedSwimmer = submerged;
            }
        }

        /// <summary>Converts a position inside this control to world coordinates of the stage.</summary>
        public Vector2 ControlToWorld(Vector2 local)
        {
            var p = (local - Display.Position) / EffectiveZoom;
            return Camera.Position - new Vector2(Viewport.Size.X, Viewport.Size.Y) / 2 + p;
        }
    }

    public partial class StageWater : Node2D
    {
        public PixelStage Stage = null!;
        private double _time;
        public override void _Process(double delta) => _time += delta;
        public override void _Draw()
        {
            var rect = Stage.Ground.Visible;
            DrawRect(rect, new Color(0.1f, 0.43f, 0.52f, 0.12f));
            int x0 = (int)Math.Floor(rect.Position.X / 23) * 23;
            int y0 = (int)Math.Floor(rect.Position.Y / 19) * 19;
            for (int y = y0; y < rect.End.Y; y += 19)
                for (int x = x0; x < rect.End.X; x += 23)
                {
                    double phase = _time * 0.65 + x * 0.13 + y * 0.21;
                    float alpha = (float)(0.08 + 0.12 * Math.Max(0, Math.Sin(phase)));
                    var p = new Vector2(x + (float)Math.Sin(phase * 0.3) * 3, y);
                    DrawLine(p, p + new Vector2(6, 0), new Color(0.65f, 0.92f, 0.88f, alpha));
                }
        }
    }
}
