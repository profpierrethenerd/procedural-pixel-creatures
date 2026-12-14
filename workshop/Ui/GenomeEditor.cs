// ---------------------------------------------------------------------------
// WORKSHOP EDITOR: this file belongs to the workshop editor (scene res://workshop/Main.tscn).
// ---------------------------------------------------------------------------
// Procedural Pixel Creature Workshop - schema driven genome editor with group and gene locks.
// Every family (including extensions) gets its editor automatically from its GeneSchema.

using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using PixelCreatures.Core;
using PixelCreatures.Core.Genetics;
using PixelCreatures.Core.Palettes;
using PixelCreatures.Runtime;

namespace PixelCreatures.Workshop
{
	public partial class GenomeEditor : VBoxContainer
	{
		private WorkshopState _state = null!;
		private readonly Dictionary<string, Action> _refreshers = new Dictionary<string, Action>();
		private readonly Dictionary<string, Button> _geneLocks = new Dictionary<string, Button>();
		private readonly Dictionary<string, Button> _groupLocks = new Dictionary<string, Button>();
		private readonly Dictionary<string, Control> _geneEditors = new Dictionary<string, Control>();
		private readonly Dictionary<string, Label> _geneLabels = new Dictionary<string, Label>();
		private readonly Dictionary<string, VBoxContainer> _groupBodies = new Dictionary<string, VBoxContainer>();
		private readonly HashSet<string> _collapsed = new HashSet<string>();
		private HBoxContainer? _swatches;
		private string _schemaFamily = string.Empty;
		private bool _updating;
		private VBoxContainer _content = null!;

		/// <summary>Common slider-range positions offered by the "set all traits" buttons (0 = min, 1 = max).</summary>
		public static readonly double[] GenePercentSteps = { 0.05, 0.20, 0.35, 0.50, 0.65, 0.80, 1.00 };

		public void Bind(WorkshopState state)
		{
			_state = state;
			AddThemeConstantOverride("separation", 4);
			var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
			AddChild(scroll);
			_content = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
			_content.AddThemeConstantOverride("separation", 3);
			scroll.AddChild(_content);
			state.GenomeChanged += _ => Refresh();
			state.LocksChanged += RefreshLocks;
			state.GeneEditBlocked += label => RefreshRow(label);
			Rebuild();
		}

		private void Rebuild()
		{
			foreach (var c in _content.GetChildren()) c.QueueFree();
			_refreshers.Clear();
			_geneLocks.Clear();
			_groupLocks.Clear();
			_geneEditors.Clear();
			_geneLabels.Clear();
			_groupBodies.Clear();
			var schema = _state.Genome.Schema;
			_schemaFamily = schema.FamilyId;
			_content.AddChild(new HSeparator());
			_content.AddChild(SweepControls());
			_content.AddChild(new HSeparator());
			foreach (var group in schema.Groups)
			{
				var header = new HBoxContainer();
				var fold = new Button { Icon = Icons.Get(_collapsed.Contains(group.Id) ? "fold_closed" : "fold_open", 1), Flat = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(22, 0) };
				var title = UiKit.Label(group.Label, 15, UiKit.Accent);
				title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
				string gid = group.Id;
				var glock = new Button { Icon = Icons.Get("unlock", 1, UiKit.TextDim), ToggleMode = true, Flat = true, FocusMode = FocusModeEnum.None, TooltipText = $"Lock group “{group.Label}”: every trait in it is kept when rerolling, mutating and breeding, and no longer editable until unlocked." };
				glock.Toggled += on => { if (!_updating) _state.SetLock(null, gid, on); };
				_groupLocks[gid] = glock;
				header.AddChild(fold);
				header.AddChild(title);
				header.AddChild(UiKit.Label(StreamLabel(group.Stream), 11, UiKit.TextDim));
				header.AddChild(glock);
				_content.AddChild(header);
				var body = new VBoxContainer { Visible = !_collapsed.Contains(gid) };
				body.AddThemeConstantOverride("separation", 2);
				_groupBodies[gid] = body;
				fold.Pressed += () =>
				{
					body.Visible = !body.Visible;
					fold.Icon = Icons.Get(body.Visible ? "fold_open" : "fold_closed", 1);
					if (body.Visible) _collapsed.Remove(gid); else _collapsed.Add(gid);
				};
				if (group.Stream == GeneStream.Color)
				{
					_swatches = new HBoxContainer();
					_swatches.AddThemeConstantOverride("separation", 1);
					body.AddChild(_swatches);
				}
				foreach (var gene in schema.GenesInGroup(gid)) body.AddChild(GeneRow(gene));
				_content.AddChild(body);
				_content.AddChild(new HSeparator());
			}
			Refresh();
		}

		/// <summary>
		/// "Set all traits" row: snaps every unlocked gene to one common position in its slider range
		/// (5% = almost minimum, 50% = middle, 100% = maximum) so the extremes can be compared at a
		/// glance. Locked traits keep their values.
		/// </summary>
		private Control SweepControls()
		{
			var box = new VBoxContainer();
			box.AddThemeConstantOverride("separation", 3);
			var caption = UiKit.Label("Set all traits to:", 12, UiKit.TextDim);
			caption.TooltipText = "Move every unlocked trait to the same point of its slider range (5% = almost minimum, 50% = middle, 100% = maximum), so their effect is easy to compare. Locked traits (padlock) keep their values; options take the option at that point of their list and toggles switch on at 50% and above. One undo step per click.";
			box.AddChild(caption);
			var row = new HBoxContainer();
			row.AddThemeConstantOverride("separation", 3);
			foreach (double step in GenePercentSteps)
			{
				double p = step;
				int pct = (int)Math.Round(p * 100.0, MidpointRounding.AwayFromZero);
				var b = UiKit.Button(pct.ToString(CultureInfo.InvariantCulture) + "%", () => _state.SetAllGenesPercent(p),
					$"Set every unlocked trait to {pct}% of its range (locked traits keep their values)");
				b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
				b.FocusMode = FocusModeEnum.None;
				row.AddChild(b);
			}
			box.AddChild(row);
			return box;
		}

		private static string StreamLabel(GeneStream s) => s switch
		{
			GeneStream.Anatomy => "Anatomy",
			GeneStream.Color => "Color",
			GeneStream.Pattern => "Pattern",
			_ => "Motion",
		};

		private Control GeneRow(GeneDef gene)
		{
			var row = new HBoxContainer();
			row.AddThemeConstantOverride("separation", 4);
			var label = UiKit.Label(gene.Label, 13);
			label.CustomMinimumSize = new Vector2(132, 0);
			label.TooltipText = string.IsNullOrEmpty(gene.Description) ? gene.Id : gene.Description + $"\n({gene.Id})";
			label.MouseFilter = MouseFilterEnum.Pass;
			label.ClipText = true;
			row.AddChild(label);
			string id = gene.Id;
			_geneLabels[id] = label;
			switch (gene.Kind)
			{
				case GeneKind.Choice:
				{
					var opt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, TooltipText = label.TooltipText };
					foreach (var o in gene.Options) opt.AddItem(o.Label);
					opt.ItemSelected += idx => { if (!_updating) _state.SetGene(id, idx, false); };
					row.AddChild(opt);
					_geneEditors[id] = opt;
					_refreshers[id] = () => opt.Selected = (int)_state.Genome.Get(id);
					break;
				}
				case GeneKind.Bool:
				{
					var cb = new CheckBox { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, TooltipText = label.TooltipText };
					cb.Toggled += on => { if (!_updating) _state.SetGene(id, on ? 1 : 0, false); };
					row.AddChild(cb);
					_geneEditors[id] = cb;
					_refreshers[id] = () => cb.ButtonPressed = _state.Genome.Get(id) >= 0.5;
					break;
				}
				default:
				{
					var slider = new HSlider
					{
						MinValue = gene.Min,
						MaxValue = gene.Max,
						Step = gene.Kind == GeneKind.Int ? 1 : gene.Step,
						SizeFlagsHorizontal = SizeFlags.ExpandFill,
						SizeFlagsVertical = SizeFlags.ShrinkCenter,
						FocusMode = FocusModeEnum.None,
						TooltipText = label.TooltipText,
						CustomMinimumSize = new Vector2(90, 16),
					};
					var value = UiKit.Label("", 12, UiKit.TextDim);
					value.CustomMinimumSize = new Vector2(46, 0);
					value.HorizontalAlignment = HorizontalAlignment.Right;
					bool dragging = false;
					slider.DragStarted += () => dragging = true;
					slider.DragEnded += changed => { dragging = false; _state.EndDrag(); };
					slider.ValueChanged += v =>
					{
						value.Text = gene.FormatValue(v);
						if (!_updating) _state.SetGene(id, v, dragging);
					};
					row.AddChild(slider);
					row.AddChild(value);
					_geneEditors[id] = slider;
					_refreshers[id] = () =>
					{
						slider.SetValueNoSignal(_state.Genome.Get(id));
						value.Text = gene.FormatValue(_state.Genome.Get(id));
					};
					break;
				}
			}
			var lk = new Button { Icon = Icons.Get("unlock", 1, UiKit.Line), ToggleMode = true, Flat = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(20, 0), TooltipText = $"Lock {gene.Label}: kept when rerolling, mutating and breeding, and no longer editable until unlocked." };
			lk.Toggled += on => { if (!_updating) _state.SetLock(id, null, on); };
			_geneLocks[id] = lk;
			row.AddChild(lk);
			return row;
		}

		public void Refresh()
		{
			if (_state.Genome.Schema.FamilyId != _schemaFamily)
			{
				Rebuild();
				return;
			}
			_updating = true;
			foreach (var r in _refreshers.Values) r();
			_updating = false;
			RefreshLocks();
		}

		/// <summary>True when every unlocked gene currently sits exactly at the given sweep position.</summary>
		public bool SweepMatches(double percent)
		{
			var schema = _state.Genome.Schema;
			bool any = false;
			for (int i = 0; i < schema.Count; i++)
			{
				var def = schema.Genes[i];
				if (_state.Locks.IsLocked(def)) continue;
				var target = GenePercent.ValueAt(def, percent);
				if (_state.Genome[i] != target) return false;
				any = true;
			}
			return any;
		}

		private void RefreshLocks()
		{
			_updating = true;
			foreach (var kv in _groupLocks)
			{
				bool on = _state.Locks.IsGroupLocked(kv.Key);
				kv.Value.ButtonPressed = on;
				kv.Value.Icon = on ? Icons.Get("lock", 1, UiKit.Accent, UiKit.AccentDim) : Icons.Get("unlock", 1, UiKit.TextDim);
			}
			foreach (var kv in _geneLocks)
			{
				// rows of a previous family are being rebuilt right now; skip them
				if (!_state.Genome.Schema.Contains(kv.Key)) continue;
				var def = _state.Genome.Schema.Get(kv.Key);
				bool on = _state.Locks.IsGeneLocked(kv.Key);
				bool locked = _state.Locks.IsLocked(def);
				kv.Value.ButtonPressed = on;
				kv.Value.Icon = on ? Icons.Get("lock", 1, UiKit.Accent, UiKit.AccentDim)
					: (locked ? Icons.Get("lock", 1, UiKit.AccentDim, UiKit.Line) : Icons.Get("unlock", 1, UiKit.Line));
				kv.Value.TooltipText = locked
					? $"{def.Label} is locked{(on ? "" : $" (group “{def.Group}”)")} — reroll, mutate and breeding keep it, and the control is disabled. Click the padlock to unlock."
					: $"Lock {def.Label}: kept when rerolling, mutating and breeding, and no longer editable until unlocked.";
				// swallow input on locked rows: the state also refuses the edit, so a keyboard-driven
				// slider or dropdown can never sneak a change through a disabled-looking control
				if (_geneEditors.TryGetValue(kv.Key, out var editor)) editor.MouseFilter = locked ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Pass;
				if (_geneEditors.TryGetValue(kv.Key, out var editor2)) editor2.SetMeta("ppc_locked", locked);
				if (_geneLabels.TryGetValue(kv.Key, out var lab)) lab.AddThemeColorOverride("font_color", locked ? UiKit.TextDim : UiKit.Text);
			}
			_updating = false;
		}

		/// <summary>After a blocked manual edit, snaps that row back to the genome value.</summary>
		private void RefreshRow(string? label)
		{
			_updating = true;
			foreach (var kv in _refreshers)
			{
				if (!_state.Genome.Schema.Contains(kv.Key)) continue;
				var def = _state.Genome.Schema.Get(kv.Key);
				if (label == null || def.Label == label) kv.Value();
			}
			_updating = false;
		}

		/// <summary>Shows the resolved palette colours above the colour genes.</summary>
		public void ShowPalette(CreaturePalette? palette)
		{
			if (_swatches == null) return;
			foreach (var c in _swatches.GetChildren()) c.QueueFree();
			if (palette == null) return;
			for (int i = CreaturePalette.FirstColorIndex; i < palette.Colors.Count; i++)
			{
				var c = palette.Colors[i];
				_swatches.AddChild(new ColorRect { Color = GodotConvert.ToColor(c), CustomMinimumSize = new Vector2(10, 14), TooltipText = palette.ColorNames[i] + " " + c.ToHex() });
			}
		}
	}
}
