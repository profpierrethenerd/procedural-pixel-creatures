using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using PixelCreatures.Core;
using PixelCreatures.Core.Anatomy;
using PixelCreatures.Core.Rendering;
using PixelCreatures.Runtime;
using PixelCreatures.Workshop;

namespace PixelCreatures.Tests
{
    public partial class SelfTest
    {
        private async Task PreviewCameraStaysFixed(TestContext ctx)
        {
            Main.EmbeddedForTests = true;
            var host = new SubViewport { Size = new Vector2I(1600, 940), Disable3D = true };
            AddChild(host);
            var main = GD.Load<PackedScene>("res://workshop/Main.tscn").Instantiate<Main>();
            host.AddChild(main);
            try
            {
                await Frames(12);
                IEnumerable<Node> Descendants(Node node)
                {
                    foreach (var child in node.GetChildren())
                    {
                        yield return child;
                        foreach (var nested in Descendants(child)) yield return nested;
                    }
                }
                var stages = Descendants(main).OfType<PixelStage>().ToArray();
                ctx.True(stages.Length >= 7 && stages.All(s => s.FixedFraming), "editor, offspring, breeding and inspector use fixed framing");
                ctx.True(Descendants(main).OfType<CreatureActor>().All(a => !a.SyncNodePosition), "workshop actors animate in place");

                var stage = main.PreviewStage;
                var actor = main.PreviewActor;
                // Drive a fixed amount of simulated time, independent of headless frame throughput.
                stage.ProcessMode = ProcessModeEnum.Disabled;
                int checkedFrames = 0;
                foreach (var family in CreatureRuntime.Registry.Families)
                {
                    actor.Resting = false;
                    actor.SetGenome(CreatureRuntime.Sample(family.Id, 26), async: false);
                    stage.SetZoom(0);
                    stage._Process(0);
                    var camera = stage.Camera.Position;
                    var viewport = stage.Viewport.Size;
                    var position = actor.Position;
                    var start = actor.GroundPosition;
                    long renders = actor.RenderCount;
                    for (int frame = 0; frame < 180; frame++)
                    {
                        int direction = frame / 22 % 8;
                        actor.MoveVelocity = AnimationPanel.DirVector(direction) * (float)(frame < 60 ? actor.Model!.Motion.WalkSpeed : actor.Model!.Motion.RunSpeed);
                        if (frame == 70) actor.TriggerAction();
                        if (frame == 100) actor.TriggerHit(Vector2.Right, 1);
                        if (frame == 130) actor.Resting = true;
                        if (frame == 165) actor.Resting = false;
                        actor._Process(1.0 / 30);
                        stage._Process(1.0 / 30);
                        await NextFrame();
                        ctx.Equal(camera, stage.Camera.Position, $"{family.Id}: camera moved during animation");
                        ctx.Equal(viewport, stage.Viewport.Size, $"{family.Id}: automatic zoom changed during animation");
                        ctx.Equal(position, actor.Position, $"{family.Id}: preview root drifted");
                        checkedFrames++;
                    }
                    ctx.True(actor.GroundPosition.DistanceTo(start) > 1 && actor.RenderCount > renders + 10, $"{family.Id}: locomotion and rendering must continue with a fixed camera");
                    stage.SetZoom(1);
                    var zoomedOut = stage.Viewport.Size;
                    stage.SetZoom(4);
                    stage._Process(0);
                    ctx.True(stage.Viewport.Size.X < zoomedOut.X, "explicit zoom remains available");
                    ctx.Equal(camera, stage.Camera.Position, "manual zoom preserves the camera anchor");
                }
                ctx.Metric("stableAnimationFrames", checkedFrames);
                ctx.Metric("fixedPreviewStages", stages.Length);
            }
            finally
            {
                main.QueueFree();
                host.QueueFree();
                Main.EmbeddedForTests = false;
                await Frames(3);
            }
        }

        /// <summary>
        /// Regression test for the workshop viewer sitting too low: with fixed framing the camera
        /// must centre the creature's rendered content (shadow included), not the middle of its
        /// animation canvas. The canvas carries uneven empty headroom (flight, weapons, long
        /// tails), so canvas-centring pushed reptiles, bipeds and winged creatures downwards —
        /// for large dragons/golems off the bottom of the stage. For a spread of seeds per family
        /// the camera target must be within a couple of pixels of the union-of-facings content
        /// centre, and must not simply track the canvas centre where the two differ.
        /// </summary>
        private async Task PreviewCameraCentresContent(TestContext ctx)
        {
            Main.EmbeddedForTests = true;
            var host = new SubViewport { Size = new Vector2I(1600, 940), Disable3D = true };
            AddChild(host);
            var main = GD.Load<PackedScene>("res://workshop/Main.tscn").Instantiate<Main>();
            host.AddChild(main);
            try
            {
                await Frames(12);
                var stage = main.PreviewStage;
                var actor = main.PreviewActor;
                stage.ProcessMode = ProcessModeEnum.Disabled;
                var renderer = new CreatureRenderer();
                double maxCentreError = 0;
                int cases = 0, discriminating = 0;
                foreach (var family in CreatureRuntime.Registry.Families)
                {
                    foreach (ulong seed in new ulong[] { 1, 26 })
                    {
                        var model = CreatureRuntime.Build(CreatureRuntime.Sample(family.Id, seed));
                        actor.ApplyModel(model);
                        stage.SetZoom(2);
                        stage._Process(0);

                        // Independent expectation: union of rest-pose pixels over all facings.
                        var canvas = model.Anatomy.Canvas;
                        var probe = new PixelFrame(canvas.Width, canvas.Height) { OriginX = canvas.OriginX, OriginY = canvas.OriginY };
                        var pose = new CreaturePose(model.Anatomy.Skeleton);
                        var union = new Rect2I(int.MaxValue, int.MaxValue, 0, 0);
                        bool any = false;
                        for (int dir = 0; dir < 8; dir++)
                        {
                            var view = ViewSpec.Default(PixelCamera.DirectionYaw(dir));
                            view.DrawShadow = true;
                            renderer.Render(model.Anatomy, model.Palette, model.Surface, pose, view, probe);
                            if (!probe.ContentBounds(out int x0, out int y0, out int x1, out int y1)) continue;
                            var rect = new Rect2I(x0, y0, x1 - x0, y1 - y0);
                            union = any ? union.Merge(rect) : rect;
                            any = true;
                        }
                        ctx.True(any, $"{family.Id} seed {seed}: probe rendered nothing");
                        var contentCentre = new Vector2(
                            union.Position.X + union.Size.X * 0.5f - canvas.OriginX,
                            union.Position.Y + union.Size.Y * 0.5f - canvas.OriginY);
                        var expected = actor.GlobalPosition + stage.FollowOffset + contentCentre;
                        double err = (expected - stage.Camera.Position).Length();
                        maxCentreError = Math.Max(maxCentreError, err);
                        ctx.True(err <= 2.5, $"{family.Id} seed {seed}: camera {stage.Camera.Position} is {err:0.0}px from the content centre {expected} (content centre offset {contentCentre}, canvas centre offset ({canvas.Width * 0.5f - canvas.OriginX:0.0},{canvas.Height * 0.5f - canvas.OriginY:0.0}))");

                        // Guard against a vacuous pass: in at least some cases the content centre
                        // must genuinely differ from the old canvas centre, and the camera must
                        // follow the content centre, not the canvas centre.
                        var canvasCentre = new Vector2(canvas.Width * 0.5f - canvas.OriginX, canvas.Height * 0.5f - canvas.OriginY);
                        if (Math.Abs(contentCentre.Y - canvasCentre.Y) >= 4)
                        {
                            discriminating++;
                            var canvasTarget = actor.GlobalPosition + stage.FollowOffset + canvasCentre;
                            ctx.True((expected - stage.Camera.Position).Length() < (canvasTarget - stage.Camera.Position).Length(),
                                $"{family.Id} seed {seed}: camera still tracks the canvas centre instead of the content centre");
                        }
                        cases++;
                    }
                }
                ctx.True(discriminating >= 3, $"expected several cases where content and canvas centres differ vertically, got {discriminating}");
                ctx.Metric("contentCentreCases", cases);
                ctx.Metric("discriminatingCases", discriminating);
                ctx.Metric("maxCentreErrorPx", maxCentreError);
                await Frames(2);
            }
            finally
            {
                main.QueueFree();
                host.QueueFree();
                Main.EmbeddedForTests = false;
                await Frames(3);
            }
        }
    }
}
