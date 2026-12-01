using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace RandomCharacterBlacklist;

[ModInitializer(nameof(Initialize))]
public static class Mod
{
    public const string Id = "RandomCharacterBlacklist";
    private static readonly ConditionalWeakTable<NCharacterSelectScreen, BlacklistPanel> Panels = new();
    internal static Preferences Preferences = new();
    internal static string? PreferenceError;
    internal static string PreferencePath = "";

    public static void Initialize()
    {
        PreferencePath = Path.Combine(OS.GetUserDataDir(), Id, "preferences.json");
        try { Preferences = Preferences.Load(PreferencePath); }
        catch (Exception error)
        {
            // Preserve the invalid file; do not silently discard a previously saved blacklist.
            PreferenceError = "Saved choices could not be read. Open Random options and reset to continue.";
            GD.PrintErr($"[{Id}] Preferences: {error.Message}");
        }
        var harmony = new Harmony("rodneywells.randomcharacterblacklist");
        // Since game v0.114 the Random button is created in _Ready but only initialized
        // in OnSubmenuOpened, so the panel is built after the roster is complete.
        Patch(harmony, typeof(NCharacterSelectScreen), "OnSubmenuOpened", nameof(ScreenOpened), false);
        Patch(harmony, typeof(NCharacterSelectScreen), "_Input", nameof(ScreenInput), true);
        Patch(harmony, typeof(NCharacterSelectButton), "Select", nameof(SelectPrefix), true);
        Patch(harmony, typeof(NCharacterSelectScreen), "OnEmbarkPressed", nameof(EmbarkPrefix), true);
        GD.Print($"[{Id}] 0.1.5 loaded; local choice patches installed. Preferences: {PreferencePath}");
    }

    private static void Patch(Harmony harmony, Type type, string target, string patch, bool prefix)
    {
        var method = AccessTools.DeclaredMethod(type, target) ?? throw new MissingMethodException(type.FullName, target);
        var hook = new HarmonyMethod(typeof(Mod).GetMethod(patch, BindingFlags.Static | BindingFlags.NonPublic)!);
        harmony.Patch(method, prefix: prefix ? hook : null, postfix: prefix ? null : hook);
    }

    private static void ScreenOpened(NCharacterSelectScreen __instance)
    {
        BlacklistPanel panel;
        try { panel = Panels.GetValue(__instance, screen => new BlacklistPanel(screen)); }
        catch (Exception error) { GD.PrintErr($"[{Id}] Panel creation failed: {error}"); return; }
        try
        {
            panel.OnScreenOpened();
            // The game reselects the last embarked button, which may be Random. Immediate
            // mode suppresses that placeholder, so resolve it now instead of leaving the
            // screen without a selection. A pending unlock animation selects on its own.
            bool unlockPending = MegaCrit.Sts2.Core.Saves.SaveManager.Instance.Progress.PendingCharacterUnlock != MegaCrit.Sts2.Core.Models.ModelId.none;
            if (!unlockPending && Preferences.Enabled && Preferences.Reveal == RevealMode.Immediately &&
                !panel.CharacterButtons().Any(button => button.IsSelected))
                Roll(__instance);
        }
        catch (Exception error) { GD.PrintErr($"[{Id}] Panel refresh failed: {error}"); }
    }

    private static bool ScreenInput(NCharacterSelectScreen __instance, InputEvent inputEvent)
    {
        if (!__instance.IsVisibleInTree()) return true;
        if (Panels.TryGetValue(__instance, out var focusedPanel) && focusedPanel.HandleConfirm(inputEvent))
        {
            __instance.GetViewport().SetInputAsHandled();
            return false;
        }
        if (inputEvent is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F8 } && Panels.TryGetValue(__instance, out var panel))
        {
            panel.Toggle();
            __instance.GetViewport().SetInputAsHandled();
            return false;
        }
        if (inputEvent is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } &&
            Panels.TryGetValue(__instance, out var openPanel))
        {
            // Escape closes the about card first, then the options panel.
            bool handled = openPanel.CloseAbout();
            if (!handled && openPanel.IsOpen) { openPanel.Toggle(); handled = true; }
            if (handled)
            {
                __instance.GetViewport().SetInputAsHandled();
                return false;
            }
        }
        return true;
    }

    private static bool SelectPrefix(NCharacterSelectButton __instance, ICharacterSelectButtonDelegate ____delegate)
    {
        if (!__instance.IsRandom || ____delegate is not NCharacterSelectScreen screen) return true;
        // Vanilla selects on FocusEntered, which doesn't fire on repeated clicks.
        // Immediate mode rolls on Released instead. Lock-in mode keeps the native
        // placeholder until Embark; disabling restores the seeded resolver too.
        return !Preferences.Enabled || Preferences.Reveal == RevealMode.AtLockIn;
    }

    private static bool EmbarkPrefix(NCharacterSelectScreen __instance,
        MegaCrit.Sts2.Core.Nodes.GodotExtensions.NButton ____embarkButton)
    {
        if (!MegaCrit.Sts2.Core.Saves.SaveManager.Instance.SeenFtue("accept_tutorials_ftue")) return true;
        // Resolve before the native handler disables controls and sends Ready.
        // Selecting the ordinary button sends the character message first, on
        // the game's reliable ordered channel. Run-start RNG remains untouched.
        if (!Preferences.Enabled || Preferences.Reveal != RevealMode.AtLockIn ||
            __instance.Lobby?.LocalPlayer.character is not MegaCrit.Sts2.Core.Models.Characters.RandomCharacter)
            return true;
        bool selected = Roll(__instance, lockIn: true);
        if (selected && Panels.TryGetValue(__instance, out var panel)) panel.CloseForLockIn();
        // The tutorial's native callback can re-enter with Embark already disabled.
        if (!selected) ____embarkButton.Enable();
        return selected;
    }

    internal static bool Roll(NCharacterSelectScreen screen, bool lockIn = false)
    {
        if (!Preferences.Enabled || screen.Lobby == null || screen.Lobby.LocalPlayer.isReady ||
            (Preferences.Reveal == RevealMode.AtLockIn && !lockIn)) return false;
        try
        {
            var panel = Panels.GetValue(screen, value => new BlacklistPanel(value));
            if (PreferenceError != null) { panel.ShowMessage(PreferenceError); return false; }
            var pool = SelectionPool.Eligible(panel.PlayableButtons(), b => b.Character.Id.ToString(),
                b => !b.IsLocked && b.Visible, Preferences.ExcludedCharacters);
            if (!SelectionPool.TryPick(pool, System.Random.Shared.Next, out var chosen))
            {
                panel.ShowMessage("Include at least one unlocked character to use Random.");
                return false;
            }
            // Native Select() skips an already-selected button. Replay only its feedback
            // in that case; a changed selection already plays both effects itself.
            bool repeated = chosen!.IsSelected;
            chosen!.Select();
            if (repeated)
            {
                SfxCmd.Play(chosen.Character.CharacterSelectSfx);
                NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short, 90f);
            }
            panel.ShowResult(chosen.Character.Title.GetFormattedText());
            GD.Print($"[{Id}] Random chose {chosen.Character.Id} from {pool.Count} eligible characters.");
            return screen.Lobby.LocalPlayer.character == chosen.Character;
        }
        catch (Exception error)
        {
            GD.PrintErr($"[{Id}] Random selection stopped: {error}");
            if (Panels.TryGetValue(screen, out var panel)) panel.ShowMessage("Random could not select a character. See the game log.");
            return false;
        }
    }
}
