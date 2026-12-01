using Godot;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;

namespace RandomCharacterBlacklist;

internal sealed class BlacklistPanel
{
    // Palette tuned to the game's parchment-gold UI accents on a deep slate panel.
    private static readonly Color Gold = new("d9bd77");
    private static readonly Color GoldDeep = new("b8954f");
    private static readonly Color Cream = new("f4e5bd");
    private static readonly Color Body = new("dfe6ea");
    private static readonly Color Muted = new("9fb0ba");
    private static readonly Color Warning = new("f0a878");
    private static readonly Color PanelBg = new("111920");
    private static readonly Color Field = new("1b252e");
    private static readonly Color FieldHover = new("24323d");
    private static readonly Color Edge = new("3b4b56");

    private readonly NCharacterSelectScreen screen;
    private readonly VBoxContainer contents;
    private readonly VBoxContainer choices;
    private readonly PanelContainer dropdown;
    private readonly Label status;
    private readonly Label counter;
    private readonly Button toggle;
    private readonly PanelContainer root;
    private readonly Button reset;
    private readonly Button info;
    private readonly CheckButton enabled;
    private readonly Button immediate;
    private readonly Button atLockIn;
    private readonly Label modeHint;
    private readonly Font? headingFont;
    private readonly Font bodyFont;
    private readonly Dictionary<string, Texture2D> switchIcons = new();
    private readonly HashSet<NCharacterSelectButton> wiredRandomButtons = new();
    private Control? about;
    private Button? aboutClose;
    private Tween? resultTween;
    private readonly CharacterPreview preview;
    private Control? previousFocus;
    private readonly List<(CheckButton Toggle, NCharacterSelectButton Character)> rows = new();
    internal bool IsOpen => dropdown.Visible;

    internal IEnumerable<NCharacterSelectButton> CharacterButtons()
        => screen.GetNode<Control>("CharSelectButtons/ButtonContainer").GetChildren().OfType<NCharacterSelectButton>();

    // Real characters only. Since game v0.114 the Random button exists before it is
    // initialized, so a button without a character must never be treated as playable.
    internal IEnumerable<NCharacterSelectButton> PlayableButtons()
        => CharacterButtons().Where(button => button.Character != null && !button.IsRandom);

    internal BlacklistPanel(NCharacterSelectScreen screen)
    {
        this.screen = screen;
        bodyFont = GameFont(screen, "InfoPanel/VBoxContainer/DescriptionLabel", "normal_font") ?? CreateScalableFont();
        headingFont = GameFont(screen, "InfoPanel/VBoxContainer/Name", "font");
        root = new PanelContainer { Name = "RandomCharacterBlacklistPanel", ZIndex = 20,
            Theme = new Theme { DefaultFontSize = 22, DefaultFont = bodyFont },
            TextureFilter = CanvasItem.TextureFilterEnum.Linear };
        screen.AddChild(root);
        preview = new CharacterPreview(screen, root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        root.OffsetLeft = -124;
        root.OffsetRight = -28;
        root.OffsetTop = 26;
        root.GrowHorizontal = Control.GrowDirection.Begin;
        // The root only lays out controls. Padding belongs to the dropdown, so
        // the entire visible dice surface is the actual button's hit target.
        root.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        root.MouseFilter = Control.MouseFilterEnum.Ignore;
        var stack = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        stack.AddThemeConstantOverride("separation", 10);
        root.AddChild(stack);

        toggle = new Button { Name = "RandomOptionsDice", Icon = Svg(DiceSvg, 58, 40, 4f),
            ExpandIcon = true, ToggleMode = true,
            FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(96, 68),
            IconAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd, TooltipText = "Random options (F8)" };
        toggle.AddThemeConstantOverride("icon_max_width", 58);
        StyleButton(toggle, radius: 12, normalBg: PanelBg, normalEdge: new Color("8c7953"), border: 2,
            pressedBg: new Color("0c1217"), padH: 16, padV: 12, shadow: true);
        stack.AddChild(toggle);

        var panelStyle = Box(new Color(PanelBg, 0.97f), new Color("8c7953"), border: 2, radius: 14, padH: 22, padV: 18);
        panelStyle.ShadowColor = new Color(0, 0, 0, 0.55f);
        panelStyle.ShadowSize = 18;
        panelStyle.ShadowOffset = new Vector2(0, 6);
        dropdown = new PanelContainer { Name = "RandomOptionsDropdown", Visible = false, CustomMinimumSize = new Vector2(470, 0) };
        dropdown.AddThemeStyleboxOverride("panel", panelStyle);
        stack.AddChild(dropdown);
        contents = new VBoxContainer();
        contents.AddThemeConstantOverride("separation", 10);
        dropdown.AddChild(contents);
        toggle.Pressed += Toggle;

        // Header: title and the about button.
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 10);
        contents.AddChild(header);
        var title = new Label { Text = "Random Options", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center };
        if (headingFont != null) title.AddThemeFontOverride("font", headingFont);
        title.AddThemeFontSizeOverride("font_size", 32);
        title.AddThemeColorOverride("font_color", Cream);
        title.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.6f));
        title.AddThemeConstantOverride("shadow_offset_y", 2);
        header.AddChild(title);
        info = new Button { Text = "?", CustomMinimumSize = new Vector2(38, 38),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.All };
        info.AddThemeFontSizeOverride("font_size", 20);
        StyleButton(info, radius: 19, padH: 0, padV: 0);
        header.AddChild(info);
        contents.AddChild(Separator(4));

        enabled = new CheckButton { Text = "Custom Random", ButtonPressed = Mod.Preferences.Enabled,
            FocusMode = Control.FocusModeEnum.All, CustomMinimumSize = new Vector2(0, 46),
            TooltipText = "Turn off to restore the game's normal seeded Random selection." };
        enabled.AddThemeFontSizeOverride("font_size", 24);
        StyleRow(enabled);
        ApplySwitchIcons(enabled);
        foreach (string color in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
            enabled.AddThemeColorOverride(color, Cream);
        contents.AddChild(enabled);

        contents.AddChild(SectionLabel("REVEAL"));
        var modes = new HBoxContainer();
        modes.AddThemeConstantOverride("separation", 0);
        contents.AddChild(modes);
        immediate = SegmentButton("RevealImmediately", "Immediately", left: true);
        atLockIn = SegmentButton("RevealAtLockIn", "At lock-in", left: false);
        modes.AddChild(immediate);
        modes.AddChild(atLockIn);
        immediate.Pressed += () => SetRevealMode(RevealMode.Immediately);
        atLockIn.Pressed += () => SetRevealMode(RevealMode.AtLockIn);
        modeHint = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(420, 0) };
        modeHint.AddThemeFontSizeOverride("font_size", 19);
        modeHint.AddThemeColorOverride("font_color", Muted);
        contents.AddChild(modeHint);

        var includeHeader = new HBoxContainer();
        contents.AddChild(includeHeader);
        var includeLabel = SectionLabel("INCLUDE IN RANDOM");
        includeLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        includeHeader.AddChild(includeLabel);
        counter = new Label { VerticalAlignment = VerticalAlignment.Bottom };
        counter.AddThemeFontSizeOverride("font_size", 17);
        counter.AddThemeColorOverride("font_color", Gold);
        includeHeader.AddChild(counter);

        // Every character is listed at full height; the panel grows instead of scrolling.
        choices = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        choices.AddThemeConstantOverride("separation", 2);
        contents.AddChild(choices);

        reset = new Button { Text = "Include all", FocusMode = Control.FocusModeEnum.All,
            CustomMinimumSize = new Vector2(0, 46), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        StyleButton(reset, radius: 10);
        contents.AddChild(reset);

        status = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(420, 0) };
        status.AddThemeFontSizeOverride("font_size", 19);
        status.AddThemeColorOverride("font_color", Warning);
        contents.AddChild(status);

        info.TooltipText = "About Random Options";
        info.Pressed += OpenAbout;
        reset.Pressed += () =>
        {
            Mod.Preferences = new Preferences { Enabled = enabled.ButtonPressed, Reveal = Mod.Preferences.Reveal };
            foreach (var row in rows) row.Toggle.SetPressedNoSignal(true);
            Mod.PreferenceError = null;
            Save();
        };
        enabled.Toggled += active =>
        {
            if (screen.Lobby?.LocalPlayer.isReady == true) { enabled.SetPressedNoSignal(Mod.Preferences.Enabled); return; }
            bool pendingVanillaRandom = screen.Lobby?.LocalPlayer.character is MegaCrit.Sts2.Core.Models.Characters.RandomCharacter;
            if (active && Mod.Preferences.Reveal == RevealMode.Immediately && pendingVanillaRandom && (Mod.PreferenceError != null || EligibleCount() == 0))
            {
                enabled.SetPressedNoSignal(false);
                ShowMessage("Include an unlocked character before enabling Custom Random.");
                return;
            }
            Mod.Preferences.Enabled = active;
            toggle.TooltipText = active ? "Random options (F8)" : "Random options (F8) — Custom Random off";
            toggle.SelfModulate = new Color(1, 1, 1, active ? 1f : 0.55f);
            Save();
            if (active && pendingVanillaRandom && Mod.Preferences.Reveal == RevealMode.Immediately) Mod.Roll(screen);
        };
        BuildRows();
        WireRandomButtons();
        Refresh();
        toggle.SelfModulate = new Color(1, 1, 1, Mod.Preferences.Enabled ? 1f : 0.55f);
        screen.Resized += FitPanel;
        screen.VisibilityChanged += () => { if (!screen.IsVisibleInTree()) { CloseAbout(); dropdown.Hide(); toggle.SetPressedNoSignal(false); preview.Cancel(); } };
        screen.TreeExiting += () => { resultTween?.Kill(); screen.Resized -= FitPanel; };
        Callable.From(FitPanel).CallDeferred();
    }

    /// <summary>Called each time the game opens the character screen, after its buttons are initialized.</summary>
    internal void OnScreenOpened()
    {
        var current = PlayableButtons().ToList();
        if (current.Count != rows.Count || current.Where((button, i) => rows[i].Character != button).Any()) BuildRows();
        WireRandomButtons();
        Refresh();
    }

    private void WireRandomButtons()
    {
        // Immediate mode rolls on the button's activation, so repeated clicks reroll.
        foreach (var button in CharacterButtons().Where(button => button.IsRandom))
            if (wiredRandomButtons.Add(button)) button.Released += _ => Mod.Roll(screen);
    }

    private void BuildRows()
    {
        foreach (var row in rows) row.Toggle.QueueFree();
        rows.Clear();
        foreach (var character in PlayableButtons())
        {
            string id = character.Character.Id.ToString();
            var choice = new CheckButton
            {
                Text = character.Character.Title.GetFormattedText(),
                Icon = character.Character.IconTexture,
                ExpandIcon = true,
                ButtonPressed = !Mod.Preferences.ExcludedCharacters.Contains(id),
                FocusMode = Control.FocusModeEnum.All,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 50)
            };
            choice.AddThemeConstantOverride("icon_max_width", 38);
            choice.AddThemeConstantOverride("h_separation", 14);
            if (headingFont != null) choice.AddThemeFontOverride("font", headingFont);
            choice.AddThemeFontSizeOverride("font_size", 24);
            StyleRow(choice);
            ApplySwitchIcons(choice);
            choices.AddChild(choice);
            rows.Add((choice, character));
            choice.Toggled += included =>
            {
                if (included) Mod.Preferences.ExcludedCharacters.Remove(id);
                else Mod.Preferences.ExcludedCharacters.Add(id);
                Save();
                preview.Play(character.Character, included);
            };
        }
        UpdateFocusOrder();
    }

    private void UpdateFocusOrder()
    {
        // Leave native character-row navigation alone. Only F8/mouse opens this panel.
        var focusOrder = new List<Control> { enabled, immediate, atLockIn };
        focusOrder.AddRange(rows.Select(row => (Control)row.Toggle));
        focusOrder.Add(reset);
        focusOrder.Add(info);
        for (int i = 0; i < focusOrder.Count; i++)
        {
            focusOrder[i].FocusNeighborTop = focusOrder[(i + focusOrder.Count - 1) % focusOrder.Count].GetPath();
            focusOrder[i].FocusNeighborBottom = focusOrder[(i + 1) % focusOrder.Count].GetPath();
        }
    }

    private void FitPanel()
    {
        if (!GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
        root.ResetSize();
        float scale = Math.Min(1f, Math.Min((screen.Size.X - 56) / Math.Max(root.Size.X, 1),
            (screen.Size.Y - 52) / Math.Max(root.Size.Y, 1)));
        root.Scale = Vector2.One * Math.Max(0.1f, scale);
        root.Position = new Vector2(Math.Max(0, screen.Size.X - 28 - root.Size.X * root.Scale.X), 26);
    }

    private static Font? GameFont(Node screen, string path, string themeName)
    {
        // Reuse the font the character screen already renders with, so the panel
        // matches the game. Falls back to a scalable engine font if the layout moves.
        try
        {
            var control = screen.GetNodeOrNull<Control>(path);
            return control != null && control.HasThemeFont(themeName) ? control.GetThemeFont(themeName) : null;
        }
        catch { return null; }
    }

    private static Font CreateScalableFont()
    {
        // A private copy keeps the game's theme untouched. MSDF glyphs stay crisp
        // when the character screen scales its canvas across display resolutions.
        var font = (Font)ThemeDB.FallbackFont.Duplicate();
        if (font is FontFile file) file.MultichannelSignedDistanceField = true;
        else if (font is SystemFont system) system.MultichannelSignedDistanceField = true;
        return font;
    }

    private const string DiceSvg = """
        <svg xmlns="http://www.w3.org/2000/svg" width="58" height="40" viewBox="0 0 58 40">
        <g stroke="#d9bd77" stroke-width="2" fill="#25343c">
        <rect x="3" y="4" width="29" height="29" rx="5" transform="rotate(-9 17 18)"/>
        <rect x="26" y="8" width="28" height="28" rx="5" transform="rotate(10 40 22)"/>
        </g><g fill="#f4e5bd">
        <circle cx="10" cy="12" r="2.4"/><circle cx="22" cy="11" r="2.4"/>
        <circle cx="12" cy="25" r="2.4"/><circle cx="23" cy="24" r="2.4"/>
        <circle cx="34" cy="15" r="2.4"/><circle cx="40" cy="22" r="2.4"/><circle cx="46" cy="29" r="2.4"/>
        </g></svg>
        """;

    private static Texture2D Svg(string svg, int width, int height, float scale)
    {
        using var image = new Godot.Image();
        image.LoadSvgFromString(svg, scale);
        var texture = ImageTexture.CreateFromImage(image);
        // Rasterize at a higher density, then draw at the logical size: crisp at 1440p/4K.
        texture.SetSizeOverride(new Vector2I(width, height));
        return texture;
    }

    private Texture2D SwitchIcon(bool on, bool disabled)
    {
        string key = $"{on}{disabled}";
        if (switchIcons.TryGetValue(key, out var cached)) return cached;
        string track = on ? "fill=\"#b8954f\" stroke=\"#f0d79a\"" : "fill=\"#18222a\" stroke=\"#4d5d68\"";
        string knob = on ? "<circle cx=\"37\" cy=\"14\" r=\"8\" fill=\"#fff4d6\"/>" : "<circle cx=\"15\" cy=\"14\" r=\"8\" fill=\"#7f8d96\"/>";
        string svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="52" height="28" viewBox="0 0 52 28">
            <g opacity="{(disabled ? "0.35" : "1")}">
            <rect x="2" y="4" width="48" height="20" rx="10" stroke-width="1.5" {track}/>{knob}
            </g></svg>
            """;
        return switchIcons[key] = Svg(svg, 52, 28, 3f);
    }

    private void ApplySwitchIcons(CheckButton button)
    {
        foreach (string suffix in new[] { "", "_mirrored" })
        {
            button.AddThemeIconOverride("checked" + suffix, SwitchIcon(true, false));
            button.AddThemeIconOverride("unchecked" + suffix, SwitchIcon(false, false));
            button.AddThemeIconOverride("checked_disabled" + suffix, SwitchIcon(true, true));
            button.AddThemeIconOverride("unchecked_disabled" + suffix, SwitchIcon(false, true));
        }
    }

    private static StyleBoxFlat Box(Color bg, Color edge, int border = 1, int radius = 10, int padH = 14, int padV = 8)
        => new()
        {
            BgColor = bg, BorderColor = edge,
            BorderWidthLeft = border, BorderWidthRight = border, BorderWidthTop = border, BorderWidthBottom = border,
            CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
            ContentMarginLeft = padH, ContentMarginRight = padH, ContentMarginTop = padV, ContentMarginBottom = padV,
            AntiAliasing = true
        };

    private static StyleBoxFlat FocusRing(int radius)
    {
        var focus = Box(Colors.Transparent, Gold, border: 2, radius: radius);
        focus.DrawCenter = false;
        return focus;
    }

    private static void StyleButton(Button button, int radius, Color? normalBg = null, Color? normalEdge = null,
        int border = 1, Color? pressedBg = null, int padH = 14, int padV = 8, bool shadow = false)
    {
        var normal = Box(normalBg ?? Field, normalEdge ?? Edge, border, radius, padH, padV);
        var hover = Box(FieldHover, Gold, border, radius, padH, padV);
        var pressed = Box(pressedBg ?? new Color("10171d"), Gold, border, radius, padH, padV);
        var disabled = Box(new Color(normal.BgColor, 0.5f), new Color(normal.BorderColor, 0.4f), border, radius, padH, padV);
        if (shadow)
            foreach (var box in new[] { normal, hover, pressed })
            { box.ShadowColor = new Color(0, 0, 0, 0.45f); box.ShadowSize = 10; box.ShadowOffset = new Vector2(0, 3); }
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", pressed);
        button.AddThemeStyleboxOverride("hover_pressed", hover);
        button.AddThemeStyleboxOverride("disabled", disabled);
        button.AddThemeStyleboxOverride("focus", FocusRing(radius));
        button.AddThemeColorOverride("font_color", Body);
        button.AddThemeColorOverride("font_hover_color", Cream);
        button.AddThemeColorOverride("font_pressed_color", Cream);
        button.AddThemeColorOverride("font_hover_pressed_color", Cream);
        button.AddThemeColorOverride("font_focus_color", Cream);
        button.AddThemeColorOverride("font_disabled_color", new Color(Muted, 0.5f));
    }

    private static void StyleRow(Button row)
    {
        // Rows read as list items: flat until hovered, gold ring for keyboard/controller focus.
        var flat = Box(Colors.Transparent, Colors.Transparent, border: 0, radius: 10, padH: 10, padV: 4);
        var hover = Box(new Color(1, 1, 1, 0.06f), Colors.Transparent, border: 0, radius: 10, padH: 10, padV: 4);
        row.AddThemeStyleboxOverride("normal", flat);
        row.AddThemeStyleboxOverride("pressed", flat);
        row.AddThemeStyleboxOverride("disabled", flat);
        row.AddThemeStyleboxOverride("hover", hover);
        row.AddThemeStyleboxOverride("hover_pressed", hover);
        row.AddThemeStyleboxOverride("focus", FocusRing(10));
    }

    private static Button SegmentButton(string name, string text, bool left)
    {
        var button = new Button { Name = name, Text = text, ToggleMode = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 46) };
        button.AddThemeFontSizeOverride("font_size", 21);
        StyleBoxFlat Segment(Color bg, Color edge)
        {
            var box = Box(bg, edge, border: 1, radius: 10);
            if (left) box.CornerRadiusTopRight = box.CornerRadiusBottomRight = 0;
            else box.CornerRadiusTopLeft = box.CornerRadiusBottomLeft = 0;
            return box;
        }
        var selected = Segment(GoldDeep, Gold);
        button.AddThemeStyleboxOverride("normal", Segment(Field, Edge));
        button.AddThemeStyleboxOverride("hover", Segment(FieldHover, Gold));
        button.AddThemeStyleboxOverride("pressed", selected);
        button.AddThemeStyleboxOverride("hover_pressed", selected);
        button.AddThemeStyleboxOverride("disabled", Segment(new Color(Field, 0.5f), new Color(Edge, 0.4f)));
        var focus = Segment(Colors.Transparent, Cream);
        focus.DrawCenter = false;
        focus.BorderWidthLeft = focus.BorderWidthRight = focus.BorderWidthTop = focus.BorderWidthBottom = 2;
        button.AddThemeStyleboxOverride("focus", focus);
        var dark = new Color("1a1309");
        button.AddThemeColorOverride("font_color", Body);
        button.AddThemeColorOverride("font_hover_color", Cream);
        button.AddThemeColorOverride("font_pressed_color", dark);
        button.AddThemeColorOverride("font_hover_pressed_color", dark);
        button.AddThemeColorOverride("font_focus_color", Body);
        button.AddThemeColorOverride("font_disabled_color", new Color(Muted, 0.45f));
        return button;
    }

    private Label SectionLabel(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", 16);
        label.AddThemeColorOverride("font_color", new Color(Gold, 0.85f));
        label.AddThemeFontOverride("font", new FontVariation { BaseFont = bodyFont, SpacingGlyph = 2 });
        return label;
    }

    private static HSeparator Separator(int separation)
    {
        var line = new HSeparator();
        line.AddThemeStyleboxOverride("separator", new StyleBoxLine { Color = new Color(Gold, 0.3f), Thickness = 1 });
        line.AddThemeConstantOverride("separation", separation);
        return line;
    }

    private void OpenAbout()
    {
        if (about != null && GodotObject.IsInstanceValid(about)) { about.Show(); aboutClose?.GrabFocus(); return; }
        // A full-screen dimmer keeps the about card modal; clicking outside the card closes it.
        var backdrop = new ColorRect { Name = "RandomOptionsAbout", Color = new Color(0, 0, 0, 0.6f),
            ZIndex = 30, MouseFilter = Control.MouseFilterEnum.Stop };
        backdrop.Theme = root.Theme;
        screen.AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        backdrop.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) CloseAbout();
        };
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        backdrop.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var cardStyle = Box(PanelBg, new Color("8c7953"), border: 2, radius: 16, padH: 34, padV: 28);
        cardStyle.ShadowColor = new Color(0, 0, 0, 0.6f);
        cardStyle.ShadowSize = 28;
        cardStyle.ShadowOffset = new Vector2(0, 8);
        var card = new PanelContainer { CustomMinimumSize = new Vector2(680, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        card.AddThemeStyleboxOverride("panel", cardStyle);
        center.AddChild(card);
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 12);
        card.AddChild(body);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 16);
        body.AddChild(header);
        var badge = new TextureRect { Texture = toggle.Icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, CustomMinimumSize = new Vector2(64, 44),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        header.AddChild(badge);
        var title = new Label { Text = "About Random Options", VerticalAlignment = VerticalAlignment.Center };
        if (headingFont != null) title.AddThemeFontOverride("font", headingFont);
        title.AddThemeFontSizeOverride("font_size", 36);
        title.AddThemeColorOverride("font_color", Cream);
        title.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.6f));
        title.AddThemeConstantOverride("shadow_offset_y", 2);
        header.AddChild(title);
        body.AddChild(Separator(6));

        void Section(string heading, params (string Lead, string Text)[] lines)
        {
            var block = new VBoxContainer();
            block.AddThemeConstantOverride("separation", 4);
            body.AddChild(block);
            block.AddChild(SectionLabel(heading));
            foreach (var (lead, text) in lines)
            {
                var paragraph = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(610, 0),
                    MouseFilter = Control.MouseFilterEnum.Ignore };
                paragraph.AddThemeFontOverride("normal_font", bodyFont);
                paragraph.AddThemeFontOverride("bold_font", headingFont ?? bodyFont);
                paragraph.AddThemeFontSizeOverride("normal_font_size", 21);
                paragraph.AddThemeFontSizeOverride("bold_font_size", 21);
                paragraph.AddThemeColorOverride("default_color", Body);
                paragraph.Text = lead.Length > 0 ? $"[color=#{Gold.ToHtml(false)}][b]{lead}[/b][/color]  {text}" : text;
                block.AddChild(paragraph);
            }
        }

        Section("INCLUDE IN RANDOM",
            ("", "Characters switched on can be picked by Custom Random. Everyone starts included, and your choices save automatically on this PC."));
        Section("REVEAL",
            ("Immediately", "Every Random click rolls and reveals a pick right away. The same character can come up again."),
            ("At lock-in", "Keep the mystery until Embark / Ready, then roll from your included characters. The pick is shown to you and the lobby at lock-in."));
        Section("CUSTOM RANDOM OFF",
            ("", "Restores the game's normal Random: resolved at run start from the run seed, with no filters."));
        Section("GOOD TO KNOW",
            ("", "Manual picks are never restricted. Friends don't need the mod, and your choices only affect you."),
            ("F8", "opens or closes the options.   [color=#" + Gold.ToHtml(false) + "][b]Esc[/b][/color]  closes them."));

        body.AddChild(Separator(6));
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 16);
        body.AddChild(footer);
        var credit = new Label { Text = "Built by Rodney Wells (WatersEdge)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center };
        credit.AddThemeFontSizeOverride("font_size", 19);
        credit.AddThemeColorOverride("font_color", new Color(Gold, 0.85f));
        footer.AddChild(credit);
        aboutClose = new Button { Text = "Got it", CustomMinimumSize = new Vector2(150, 48), FocusMode = Control.FocusModeEnum.All };
        aboutClose.AddThemeFontSizeOverride("font_size", 22);
        StyleButton(aboutClose, radius: 10);
        aboutClose.Pressed += () => CloseAbout();
        footer.AddChild(aboutClose);

        about = backdrop;
        aboutClose.GrabFocus();
    }

    /// <summary>Closes the about card if it is open. Returns false when there was nothing to close.</summary>
    internal bool CloseAbout()
    {
        if (about == null || !GodotObject.IsInstanceValid(about) || !about.Visible) return false;
        about.Hide();
        if (dropdown.Visible) info.GrabFocus();
        return true;
    }

    private void SetRevealMode(RevealMode mode)
    {
        // Switching to immediate mode resolves an existing mystery selection;
        // switching to lock-in affects the next Random activation, never manual picks.
        bool pending = screen.Lobby?.LocalPlayer.character is MegaCrit.Sts2.Core.Models.Characters.RandomCharacter;
        if (screen.Lobby?.LocalPlayer.isReady == true) { Refresh(); return; }
        if (Mod.Preferences.Enabled && mode == RevealMode.Immediately && pending &&
            (Mod.PreferenceError != null || EligibleCount() == 0))
        {
            Refresh();
            ShowMessage("Include an unlocked character before revealing this Random pick.");
            return;
        }
        Mod.Preferences.Reveal = mode;
        Save();
        if (Mod.Preferences.Enabled && mode == RevealMode.Immediately && pending) Mod.Roll(screen);
    }

    internal void Toggle()
    {
        if (!dropdown.Visible) previousFocus = screen.GetViewport().GuiGetFocusOwner();
        else CloseAbout();
        dropdown.Visible = !dropdown.Visible;
        toggle.SetPressedNoSignal(dropdown.Visible);
        if (dropdown.Visible) preview.Warm(PlayableButtons().Select(b => b.Character));
        else preview.Cancel();
        Callable.From(FitPanel).CallDeferred();
        Refresh();
        if (dropdown.Visible) enabled.GrabFocus();
        else if (previousFocus != null && GodotObject.IsInstanceValid(previousFocus) && previousFocus.IsVisibleInTree() && previousFocus.FocusMode != Control.FocusModeEnum.None) previousFocus.GrabFocus();
        else screen.GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
    }

    internal void CloseForLockIn()
    {
        // Restoring focus to Random here would run its native FocusEntered
        // selection and replace the concrete pick with a mystery again.
        dropdown.Hide();
        toggle.SetPressedNoSignal(false);
        preview.Cancel();
        previousFocus = null;
        Callable.From(FitPanel).CallDeferred();
    }

    internal void ShowMessage(string message) { if (!dropdown.Visible) Toggle(); status.Text = message; status.Visible = true; }
    internal void ShowResult(string name)
    {
        toggle.TooltipText = $"Random: {name}\nRandom options (F8)";
        resultTween?.Kill();
        toggle.Modulate = new Color(1f, 1f, 1f, 0.45f);
        resultTween = toggle.CreateTween();
        resultTween.TweenProperty(toggle, "modulate:a", 1f, 0.3);
        Refresh();
    }

    internal bool HandleConfirm(InputEvent input)
    {
        // STS2 remaps its confirm action; a stock Godot Button's ui_accept is not
        // necessarily bound. Keep confirm local to a focused control in this panel.
        var focus = screen.GetViewport().GuiGetFocusOwner();
        bool inAbout = about != null && GodotObject.IsInstanceValid(about) && about.Visible;
        if (focus is not BaseButton button || !(inAbout ? about!.IsAncestorOf(button) : root.IsAncestorOf(button))) return false;
        bool confirm = input is InputEventKey { Pressed: true, Echo: false } key &&
            (key.Keycode == Key.Enter || key.Keycode == Key.KpEnter || key.Keycode == Key.Space);
        confirm |= input.IsActionPressed("ui_select") && !input.IsEcho();
        if (!confirm) return false;
        if (button.Disabled) return true;
        if (button == immediate || button == atLockIn) button.EmitSignal(BaseButton.SignalName.Pressed);
        else if (button.ToggleMode) button.ButtonPressed = !button.ButtonPressed;
        else button.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    private void Save()
    {
        // Invalid loaded data requires an explicit reset, so a stray toggle cannot overwrite it.
        if (Mod.PreferenceError != null) { ShowMessage(Mod.PreferenceError); return; }
        try { Mod.Preferences.Save(Mod.PreferencePath); Refresh(); }
        catch (Exception error)
        {
            status.Text = "Choices apply this session, but could not be saved.";
            status.Visible = true;
            GD.PrintErr($"[{Mod.Id}] Save failed: {error.Message}");
        }
    }

    private void Refresh()
    {
        bool active = Mod.Preferences.Enabled;
        bool locked = screen.Lobby?.LocalPlayer.isReady == true;
        immediate.SetPressedNoSignal(Mod.Preferences.Reveal == RevealMode.Immediately);
        atLockIn.SetPressedNoSignal(Mod.Preferences.Reveal == RevealMode.AtLockIn);
        immediate.Disabled = atLockIn.Disabled = !active || locked;
        enabled.Disabled = locked;
        modeHint.Text = !active ? "Vanilla Random: revealed at run start. Character filters are paused." :
            Mod.Preferences.Reveal == RevealMode.AtLockIn ? "Keep the mystery until Embark / Ready. Your included characters still apply." :
            "Each Random click reveals a fresh roll. The same character can appear again.";
        int included = 0;
        foreach (var row in rows)
        {
            var character = row.Character.Character;
            bool on = !Mod.Preferences.ExcludedCharacters.Contains(character.Id.ToString());
            if (on) included++;
            row.Toggle.SetPressedNoSignal(on);
            row.Toggle.Text = character.Title.GetFormattedText() + (row.Character.IsLocked ? "  (locked)" : "");
            row.Toggle.Disabled = !active || locked;
            // Excluded characters fade back so the active pool reads at a glance.
            bool dim = !on || row.Character.IsLocked;
            var name = new Color(character.NameColor, dim ? 0.42f : 1f);
            foreach (string color in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
                row.Toggle.AddThemeColorOverride(color, name);
            row.Toggle.AddThemeColorOverride("font_disabled_color", new Color(character.NameColor, 0.35f));
            var iconTint = new Color(1, 1, 1, dim ? 0.4f : 1f);
            foreach (string color in new[] { "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color", "icon_focus_color" })
                row.Toggle.AddThemeColorOverride(color, iconTint);
        }
        counter.Text = $"{included} / {rows.Count}";
        reset.Disabled = locked || (included == rows.Count && Mod.PreferenceError == null);
        int count = EligibleCount();
        status.Text = Mod.PreferenceError ?? (active && count == 0 ? "Include at least one unlocked character to use Random." : "");
        status.Visible = status.Text.Length > 0;
        Callable.From(FitPanel).CallDeferred();
    }

    private int EligibleCount() => PlayableButtons().Count(b => !b.IsLocked && b.Visible && !Mod.Preferences.ExcludedCharacters.Contains(b.Character.Id.ToString()));
}
