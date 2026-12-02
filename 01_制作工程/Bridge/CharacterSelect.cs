using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;

namespace Hcxmmx.MikuSkin;

internal static class CharacterSelect
{
    private static PackedScene? _scene;

    internal static Type? BlitzScreenType => AccessTools.TypeByName("MegaCrit.Sts2.Core.Nodes.Screens.Blitz.NBlitzScreen");
    internal static Type? DreadScreenType => AccessTools.TypeByName("MegaCrit.Sts2.Core.Nodes.Screens.Dread.NDreadScreen");

    internal static CharacterModel ResolveDreadCharacter(Control screen, CharacterModel requested)
    {
        if (!string.Equals(requested.Id.Entry, "ROTATING_CHARACTER", StringComparison.OrdinalIgnoreCase))
            return requested;
        var t = Traverse.Create(screen);
        return t.Field("_rotatingDisplayCharacterOverride").GetValue<CharacterModel>()
            ?? t.Field("_rotatingCharacter").GetValue<CharacterModel>()
            ?? requested;
    }

    internal static void ApplyDreadName(Control dreadScreen, CharacterModel requestedModel)
    {
        try
        {
            string lang = LocManager.Instance?.Language ?? "zhs";
            string customName = lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "初音未来" : "Hatsune Miku";
            var nameText = Traverse.Create(dreadScreen).Field("_nameText").GetValue();
            if (nameText == null) return;
            string displayText = customName;
            if (string.Equals(requestedModel.Id.Entry, "ROTATING_CHARACTER", StringComparison.OrdinalIgnoreCase))
            {
                var loc = new LocString("main_menu_ui", "DREAD_ROTATION_CHARACTER");
                loc.Add("CharacterName", customName);
                displayText = loc.GetFormattedText();
            }
            string upper = displayText.ToUpper();
            var nt = Traverse.Create(nameText);
            var nameLabel = nt.Field("_nameLabel").GetValue<RichTextLabel>();
            var shadowLabel = nt.Field("_shadowLabel").GetValue<RichTextLabel>();
            if (nameLabel == null || shadowLabel == null) return;
            var nameEffect = nt.Field("_nameEffect").GetValue();
            if (nameEffect != null)
            {
                var font = nameLabel.GetThemeFont(new StringName("normal_font"), "RichTextLabel");
                var fontSize = nameLabel.GetThemeFontSize(new StringName("normal_font_size"), "RichTextLabel");
                float center = nt.Method("GetTextCenterGlyphIndex", new object[] { upper, font, fontSize }).GetValue<float>();
                Traverse.Create(nameEffect).Property("CenterCharacter").SetValue(center);
            }
            string banner = "[ancient_banner]" + upper + "[/ancient_banner]";
            nameLabel.Text = banner;
            shadowLabel.Text = banner;
        }
        catch (Exception ex) { GD.PushWarning("[MikuSkin] DreadName: " + ex.Message); }
    }

    internal static void HideIfActive(Control screen)
    {
        try
        {
            var background = Traverse.Create(screen).Field("_bgContainer").GetValue<Control>();
            Node? host = background?.GetParent();
            var portrait = host?.GetNodeOrNull<Control>("MikuPortrait");
            if (portrait != null && portrait.Visible)
                portrait.Call("activate", false, new Godot.Collections.Array<Control>());
        }
        catch (Exception exception) { GD.PushWarning("[MikuSkin] Character select hide: " + exception.Message); }
    }

    internal static void Show(Control screen, CharacterModel model, bool locked = false, bool dreadClean = false)
    {
        try
        {
            var background = Traverse.Create(screen).Field("_bgContainer").GetValue<Control>();
            if (background == null) return;
            Node? host = background.GetParent();
            if (host == null) return;
            var portrait = host.GetNodeOrNull<Control>("MikuPortrait");
            bool enabled = Visuals.IsTarget(model) && !locked;
            if (portrait == null && enabled)
            {
                _scene ??= ResourceLoader.Load<PackedScene>("res://Miku_Hcxmmx/Portrait.tscn");
                if (_scene == null) return;
                portrait = _scene.Instantiate<Control>();
                portrait.Name = "MikuPortrait";
                host.AddChild(portrait);
                portrait.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                host.MoveChild(portrait, background.GetIndex() + 1);
                portrait.Connect("light_clips_changed", Callable.From<bool>(UserAudio.SetLightClipsEnabled));
                portrait.Connect("clip_mix_changed", Callable.From<float, bool>(UserAudio.SetClipMix));
                portrait.Connect("voice_options_changed", Callable.From<bool, bool, bool>(UserAudio.SetVoiceOptions));
                portrait.Connect("native_audio_changed", Callable.From<bool>(UserAudio.SetNativeAudio));
            }
            if (portrait == null) return;
            var stagePanel = portrait.Get("panel").AsGodotObject() as Control;
            if (stagePanel != null) stagePanel.Visible = !dreadClean;
            var backgrounds = new Godot.Collections.Array<Control> { background };
            if (host.GetNodeOrNull<Control>("StaticBg") is { } still) backgrounds.Add(still);
            if (!dreadClean && screen.GetNodeOrNull<Control>("InfoPanel") is { } info) backgrounds.Add(info);
            if (enabled)
            {
                portrait.Call("set_language", LocManager.Instance?.Language ?? "zhs");
                portrait.Call("set_character_info", model.StartingHp, model.StartingGold, model.StartingRelics[0].Icon);
                portrait.Call("set_light_clips_enabled", UserAudio.LightClipsEnabled);
                portrait.Call("set_clip_mix", UserAudio.ClipVolume, UserAudio.ShootingImpactBoost);
                portrait.Call("set_voice_options", UserAudio.MelodyVoice, UserAudio.ShootingVoice, UserAudio.CharacterVoice);
                portrait.Call("set_native_audio", UserAudio.UseNativeAudio);
            }
            portrait.Call("activate", enabled, backgrounds);
        }
        catch (Exception exception) { GD.PushWarning("[MikuSkin] Character select: " + exception.Message); }
    }
}

[HarmonyPatch]
internal static class RandomCharacterPortraitPatch
{
    private static bool Prepare() => TargetMethods().Any();

    private static IEnumerable<MethodBase> TargetMethods()
    {
        var standard = AccessTools.DeclaredMethod(typeof(NCharacterSelectScreen), "DoRandomCharacterChange");
        if (standard != null) yield return standard;
        if (CharacterSelect.BlitzScreenType is { } blitzType)
        {
            var blitz = AccessTools.DeclaredMethod(blitzType, "DoRandomCharacterChange");
            if (blitz != null) yield return blitz;
        }
    }

    private static void Postfix(Control __instance, Player __0)
    {
        if (GodotObject.IsInstanceValid(__instance) && __instance.IsInsideTree() && __0 != null)
            CharacterSelect.Show(__instance, __0.Character);
    }
}

[HarmonyPatch]
internal static class DreadPortraitPatch
{
    private static bool Prepare() => TargetMethod() != null;

    private static MethodBase? TargetMethod() =>
        CharacterSelect.DreadScreenType is { } t
            ? AccessTools.DeclaredMethod(t, "SetSelectedCharacterVisuals", new[] { typeof(CharacterModel) })
            : null;

    private static void Prefix(Control __instance) => CharacterSelect.HideIfActive(__instance);

    private static void Postfix(Control __instance, CharacterModel __0)
    {
        var effective = CharacterSelect.ResolveDreadCharacter(__instance, __0);
        CharacterSelect.Show(__instance, effective, locked: false, dreadClean: true);
        if (Visuals.IsTarget(effective))
            CharacterSelect.ApplyDreadName(__instance, __0);
    }
}

[HarmonyPatch]
internal static class ModeSubmenuClosedPortraitPatch
{
    private static bool Prepare() => TargetMethods().Any();

    private static IEnumerable<MethodBase> TargetMethods()
    {
        if (CharacterSelect.BlitzScreenType is { } blitzType)
        {
            var blitz = AccessTools.DeclaredMethod(blitzType, "OnSubmenuClosed");
            if (blitz != null) yield return blitz;
        }
        if (CharacterSelect.DreadScreenType is { } dreadType)
        {
            var dread = AccessTools.DeclaredMethod(dreadType, "OnSubmenuClosed");
            if (dread != null) yield return dread;
        }
    }

    private static void Prefix(Control __instance) => CharacterSelect.HideIfActive(__instance);
}
