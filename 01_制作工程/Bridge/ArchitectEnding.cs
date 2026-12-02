using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Ancients;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace Hcxmmx.MikuSkin;

internal static class ArchitectEnding
{
    private const string EndingBgmPath = "res://Miku_Hcxmmx/Assets/Ending/LoveWordsV_Inst.ogg";
    private const string EndingBgmScriptPath = "res://Miku_Hcxmmx/Runtime/EndingBgm.gd";
    private const string EndingTransitionScriptPath = "res://Miku_Hcxmmx/Runtime/EndingTransition.gd";
    private const string EndingArtShaderPath = "res://Miku_Hcxmmx/Runtime/EndingArtReveal.gdshader";
    private const string EndingBgPath = "res://Miku_Hcxmmx/Assets/Ending/LoveWordsV_Bg.jpg";
    private const string BackdropName = "MikuEndingBackdrop";

    private static readonly PropertyInfo? RunStateProp = AccessTools.Property(typeof(RunManager), "State");
    private static readonly FieldInfo? DialogueField = AccessTools.Field(typeof(TheArchitect), "_dialogue");
    private static readonly FieldInfo? LineIndexField = AccessTools.Field(typeof(TheArchitect), "_currentLineIndex");
    private static readonly FieldInfo? SpeechBubbleField = AccessTools.Field(typeof(TheArchitect), "_speechBubble");
    private static readonly FieldInfo? ArchitectCreatureField = AccessTools.Field(typeof(TheArchitect), "_architectCreature");
    private static readonly FieldInfo? ScoreField = AccessTools.Field(typeof(TheArchitect), "_score");
    private static readonly MethodInfo? DivideWildlyMethod = AccessTools.Method(
        typeof(TheArchitect), "DivideWildly", [typeof(int), typeof(int), typeof(Rng)]);

    private static readonly FieldInfo? HistoryField = AccessTools.Field(typeof(NGameOverScreen), "_history");
    private static readonly FieldInfo? LocalPlayerField = AccessTools.Field(typeof(NGameOverScreen), "_localPlayer");
    private static readonly FieldInfo? ScreenshakeField = AccessTools.Field(typeof(NGameOverScreen), "_screenshakeContainer");
    private static readonly FieldInfo? CreatureContainerField = AccessTools.Field(typeof(NGameOverScreen), "_creatureContainer");
    private static readonly FieldInfo? SummaryBackstopField = AccessTools.Field(typeof(NGameOverScreen), "_summaryBackstop");

    private static ImageTexture? _endingBgTexture;
    private static Shader? _artRevealShader;
    private static Node? _bgmNode;
    private static Node? _transitionNode;
    private static int _sessionId;
    private static bool _bgmActive;

    internal static bool Active { get; private set; }
    internal static bool HasBgmNode => _bgmNode != null && GodotObject.IsInstanceValid(_bgmNode);

    internal static bool IsSessionActive(int sessionId) =>
        Active && sessionId == _sessionId;

    private static bool IsSessionValid(int sessionId, TheArchitect architect) =>
        IsSessionActive(sessionId) &&
        RunManager.Instance is { IsInProgress: true, IsCleaningUp: false, IsAbandoned: false } &&
        architect.Owner?.RunState?.CurrentRoom?.IsVictoryRoom == true;

    internal static int BeginTestSessionForQa(bool bgmStarted)
    {
        _sessionId++;
        Active = true;
        _bgmActive = bgmStarted;
        return _sessionId;
    }

    internal static bool IsArchitectVictoryActive =>
        Active ||
        (RunManager.Instance is { IsAbandoned: false } manager &&
         (RunStateProp?.GetValue(manager) as IRunState)?.CurrentRoom?.IsVictoryRoom == true);

    private static bool ShouldCustomize(TheArchitect architect) =>
        Visuals.IsTarget(architect.Owner?.Character) &&
        LocalContext.IsMe(architect.Owner) &&
        Visuals.Skin(architect.Owner?.Creature) != null;

    internal static void OnEnterArchitectRoom(TheArchitect architect)
    {
        if (!Visuals.IsTarget(architect.Owner?.Character) || !LocalContext.IsMe(architect.Owner))
            return;

        _sessionId++;
        Active = true;
        _bgmActive = false;
        if (!UserAudio.UseNativeAudio && StartEndingBgm())
            StopNativeRoomMusic();
    }

    internal static void OverrideDialogue(TheArchitect architect)
    {
        if (!Visuals.IsTarget(architect.Owner?.Character) || DialogueField == null)
            return;

        if (DialogueField.GetValue(architect) is not AncientDialogue original || original.Lines.Count < 3)
            return;

        var custom = new AncientDialogue("", "", "")
        {
            VisitIndex = original.VisitIndex,
            IsRepeating = original.IsRepeating,
            StartAttackers = ArchitectAttackers.None,
            EndAttackers = ArchitectAttackers.Both
        };
        for (int i = 0; i < 3; i++)
        {
            custom.Lines[i].LineText = original.Lines[i].LineText;
            custom.Lines[i].NextButtonText = null;
        }
        custom.Lines[0].Speaker = AncientDialogueSpeaker.Character;
        custom.Lines[1].Speaker = AncientDialogueSpeaker.Ancient;
        custom.Lines[2].Speaker = AncientDialogueSpeaker.Character;
        DialogueField.SetValue(architect, custom);
    }

    internal static bool TryHandleSpeechBubble(TheArchitect architect, AncientDialogueLine line, Creature speaker)
    {
        if (!ShouldCustomize(architect))
            return false;

        int index = LineIndexField?.GetValue(architect) is int idx ? idx : 0;
        var text = GetLocalizedLine(index);
        if (text == null)
            return false;

        var color = line.Speaker == AncientDialogueSpeaker.Ancient
            ? VfxColor.DarkGray
            : architect.Owner!.Character.SpeechBubbleColor;
        var bubble = NSpeechBubbleVfx.Create(text, speaker, 999999999.0, color);
        if (bubble != null)
            speaker.GetVfxContainer()?.AddChildSafely(bubble);
        SpeechBubbleField?.SetValue(architect, bubble);

        var skin = Visuals.Skin(architect.Owner?.Creature);
        if (index == 0 && skin != null && GodotObject.IsInstanceValid(skin))
            skin.Call("architect_greet");
        return true;
    }

    private static string? GetLocalizedLine(int index)
    {
        var lang = LocManager.Instance?.Language?.ToLowerInvariant() ?? "eng";
        return (lang, index) switch
        {
            ("zhs", 0) => "哇，这里好大呀……你想听我唱歌吗？♪",
            ("zhs", 1) => "……你不属于这里。",
            ("zhs", 2) => "诶——那至少听完这一首歌再送我回去嘛！♪",
            ("zht", 0) => "哇，這裡好大呀……你想聽我唱歌嗎？♪",
            ("zht", 1) => "……你不屬於這裡。",
            ("zht", 2) => "欸——那至少聽完這一首歌再送我回去嘛！♪",
            ("jpn", 0) => "わあ、すごく広いね……ねえ、私の歌、聴いてくれる？♪",
            ("jpn", 1) => "……お前は、ここに属する者ではない。",
            ("jpn", 2) => "えーっ、じゃあせめてこの一曲だけ聴いてから送り返してよ！♪",
            (_, 0) => "Whoa, it's huge in here... Wanna hear me sing? ♪",
            (_, 1) => "...You do not belong here.",
            (_, 2) => "Eh—then at least listen to this one song before you send me back! ♪",
            _ => null
        };
    }

    internal static bool TryCreateSingAttackTask(TheArchitect architect, ArchitectAttackers attackers, out Task<bool> result)
    {
        if (!ShouldCustomize(architect))
        {
            result = default!;
            return false;
        }
        result = PlayMikuSingAttackAsync(architect, attackers);
        return true;
    }

    private static async Task<bool> PlayMikuSingAttackAsync(TheArchitect architect, ArchitectAttackers attackers)
    {
        if (attackers != ArchitectAttackers.Player && attackers != ArchitectAttackers.Both)
            return false;

        var architectCreature = ArchitectCreatureField?.GetValue(architect) as Creature;
        if (architectCreature == null)
            return false;

        int session = _sessionId;
        SwellForFinale();

        var skin = Visuals.Skin(architect.Owner?.Creature);
        CombatVfx.Aim(architect.Owner?.Creature, architectCreature);
        if (skin != null && GodotObject.IsInstanceValid(skin))
            skin.Call("architect_sing");

        int score = ScoreField?.GetValue(architect) is int s ? s : 0;
        int hitCount = Math.Max(1, architect.Owner!.Character.GetArchitectAttackVfx().Count);
        int[] parts = DivideWildlyMethod?.Invoke(null, [score, hitCount, Rng.Chaotic]) as int[]
            ?? [score];

        var vfxContainer = NCombatRoom.Instance?.CombatVfxContainer;
        var archNode = NCombatRoom.Instance?.GetCreatureNode(architectCreature);

        await Cmd.Wait(0.24f);
        if (!IsSessionValid(session, architect))
            return false;

        for (int i = 0; i < parts.Length; i++)
        {
            if (!IsSessionValid(session, architect))
                return false;

            bool isFinal = i == parts.Length - 1;
            if (skin != null && GodotObject.IsInstanceValid(skin) &&
                archNode?.Visuals != null && vfxContainer != null && archNode.Body != null)
            {
                skin.Call(
                    "confirm_hit",
                    isFinal ? "shootBow" : "Attack",
                    archNode.Visuals,
                    archNode.VfxSpawnPosition,
                    vfxContainer,
                    archNode.Body,
                    false,
                    true);
            }
            vfxContainer?.AddChildSafely(NDamageNumVfx.Create(architectCreature, parts[i], requireInteractable: false));
            await CreatureCmd.TriggerAnim(architectCreature, "Hit", 0f);
            if (!IsSessionValid(session, architect))
                return false;
            NGame.Instance?.ScreenShake(
                isFinal ? ShakeStrength.Strong : ShakeStrength.Weak,
                isFinal ? ShakeDuration.Normal : ShakeDuration.Short);
            if (!isFinal)
            {
                await Cmd.Wait(0.32f);
                if (!IsSessionValid(session, architect))
                    return false;
            }
        }

        await Cmd.Wait(0.95f);
        return IsSessionValid(session, architect);
    }

    internal static bool TryCreateTeleportTask(TheArchitect architect, ArchitectAttackers attackers, out Task result)
    {
        if (!ShouldCustomize(architect))
        {
            result = default!;
            return false;
        }
        result = PlayArchitectTeleportAsync(architect, attackers);
        return true;
    }

    private static async Task PlayArchitectTeleportAsync(TheArchitect architect, ArchitectAttackers attackers)
    {
        if ((uint)(attackers - 2) > 1u)
            return;

        var architectCreature = ArchitectCreatureField?.GetValue(architect) as Creature;
        if (architectCreature == null)
            return;

        int session = _sessionId;
        SwellForFinale();
        await CreatureCmd.TriggerAnim(architectCreature, "Attack", 0.45f);
        if (!IsSessionValid(session, architect))
            return;
        var skin = Visuals.Skin(architect.Owner?.Creature);
        if (skin != null && GodotObject.IsInstanceValid(skin))
            skin.Call("architect_teleport_exit");
        await Cmd.Wait(1.55f);
        if (!IsSessionValid(session, architect))
            return;
        BeginTeleportBloom(GetMikuScreenUv(architect), 0.95f);
        await Cmd.Wait(1.05f);
    }

    internal static void ApplyGameOverBackdrop(NGameOverScreen screen)
    {
        try
        {
            var history = HistoryField?.GetValue(screen) as RunHistory;
            var localPlayer = LocalPlayerField?.GetValue(screen) as Player;
            if (history?.Win != true || !Visuals.IsTarget(localPlayer?.Character))
                return;

            var screenshake = ScreenshakeField?.GetValue(screen) as Control;
            var creatureContainer = CreatureContainerField?.GetValue(screen) as Control;
            if (screenshake == null || !GodotObject.IsInstanceValid(screenshake))
                return;
            if (screenshake.GetNodeOrNull(BackdropName) != null)
                return;

            var texture = LoadEndingBgTexture();
            if (texture == null)
                return;

            if (creatureContainer != null && GodotObject.IsInstanceValid(creatureContainer))
            {
                creatureContainer.Visible = false;
                creatureContainer.Modulate = new Color(1f, 1f, 1f, 0f);
            }

            var viewportSize = screen.GetViewportRect().Size;
            float aspect = viewportSize.Y > 0f ? viewportSize.X / viewportSize.Y : 16f / 9f;

            var backdrop = new Control
            {
                Name = BackdropName,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Modulate = Colors.White
            };
            backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            var art = new TextureRect
            {
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Scale = new Vector2(1.05f, 1.05f)
            };
            art.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            art.PivotOffset = viewportSize * 0.5f;

            ShaderMaterial? artMaterial = null;
            var revealShader = LoadArtRevealShader();
            if (revealShader != null)
            {
                artMaterial = new ShaderMaterial { Shader = revealShader };
                artMaterial.SetShaderParameter("reveal", 0f);
                artMaterial.SetShaderParameter("scrim_alpha", 0.34f);
                artMaterial.SetShaderParameter("aspect", aspect);
                art.Material = artMaterial;
                backdrop.AddChild(art);
            }
            else
            {
                backdrop.Modulate = new Color(1f, 1f, 1f, 0f);
                backdrop.AddChild(art);
                var scrim = new ColorRect
                {
                    Color = new Color(0.04f, 0.06f, 0.12f, 0.42f),
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                scrim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                backdrop.AddChild(scrim);
            }

            screenshake.AddChild(backdrop);
            if (creatureContainer != null && GodotObject.IsInstanceValid(creatureContainer))
                screenshake.MoveChild(backdrop, creatureContainer.GetIndex() + 1);
            else
                screenshake.MoveChild(backdrop, 0);

            var tween = screen.CreateTween().SetParallel();
            if (artMaterial != null)
            {
                tween.TweenProperty(artMaterial, "shader_parameter/reveal", 1f, 2.2f)
                    .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            }
            else
            {
                tween.TweenProperty(backdrop, "modulate:a", 1f, 1.8f)
                    .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Sine);
            }
            tween.TweenProperty(art, "scale", Vector2.One, 7.5f)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Sine);

            ReleaseTeleportBloom(1.45f);
        }
        catch (Exception ex)
        {
            ForceClearTransition();
            GD.PushWarning("[MikuSkin] Game over ending backdrop failed: " + ex.Message);
        }
    }

    internal static void AdjustSummaryBackstop(NGameOverScreen screen)
    {
        if (ScreenshakeField?.GetValue(screen) is not Control screenshake ||
            screenshake.GetNodeOrNull(BackdropName) == null)
            return;

        if (SummaryBackstopField?.GetValue(screen) is ColorRect summaryBackstop &&
            GodotObject.IsInstanceValid(summaryBackstop))
        {
            summaryBackstop.Color = new Color(0.04f, 0.06f, 0.12f, 0.52f);
        }
    }

    private static void StopNativeRoomMusic()
    {
        try
        {
            NRunMusicController.Instance?.StopMusic();
        }
        catch (Exception ex)
        {
            GD.PushWarning("[MikuSkin] Stop room music warning: " + ex.Message);
        }
    }

    private static bool StartEndingBgm()
    {
        if (Engine.GetMainLoop() is not SceneTree tree)
        {
            _bgmActive = false;
            return false;
        }

        var save = SaveManager.Instance;
        var settings = save?.SettingsSave;
        float bgmMix = settings != null ? settings.VolumeMaster * settings.VolumeBgm : 1f;
        bool muteBg = save?.PrefsSave?.MuteInBackground ?? false;
        var node = EnsureBgmNode(tree);
        if (node == null || !node.IsInsideTree())
        {
            _bgmActive = false;
            return false;
        }
        bool started = node.Call("start_track", EndingBgmPath, 0.42f, 1.5f, bgmMix, muteBg).AsBool()
            && node.Call("is_playing").AsBool();
        _bgmActive = started;
        return started;
    }

    internal static void SwellForFinale()
    {
        if (_bgmActive && GodotObject.IsInstanceValid(_bgmNode))
            _bgmNode!.Call("ramp_to", 0.78f, 1.0f);
    }

    internal static void FadeOutAndStop(float duration = 0.8f)
    {
        _sessionId++;
        Active = false;
        _bgmActive = false;
        if (GodotObject.IsInstanceValid(_bgmNode))
            _bgmNode!.Call("fade_out", duration);
    }

    internal static void SyncNativeAudio(bool useNativeAudio)
    {
        if (!useNativeAudio)
            return;
        _bgmActive = false;
        if (GodotObject.IsInstanceValid(_bgmNode))
            _bgmNode!.Call("fade_out", 0.35f);
    }

    internal static void SyncMix(float bgmMix, bool muteInBackground)
    {
        if (GodotObject.IsInstanceValid(_bgmNode))
            _bgmNode!.Call("set_mix", bgmMix, muteInBackground);
    }

    internal static bool ShouldSuppressVanillaMusic(string? music) =>
        Active && _bgmActive && !UserAudio.UseNativeAudio &&
        string.Equals(music, "event:/temp/sfx/game_over", StringComparison.OrdinalIgnoreCase);

    internal static bool ShouldSuppressRoomAmbience() =>
        Active && _bgmActive && !UserAudio.UseNativeAudio;

    private static Node? EnsureBgmNode(SceneTree tree)
    {
        if (_bgmNode != null && GodotObject.IsInstanceValid(_bgmNode))
            return _bgmNode;

        var script = ResourceLoader.Load<GDScript>(EndingBgmScriptPath);
        if (script?.New().AsGodotObject() is not Node node)
        {
            GD.PushWarning("[MikuSkin] Could not instantiate ending BGM script: " + EndingBgmScriptPath);
            return null;
        }
        node.Name = "MikuEndingBgm";
        tree.Root.AddChild(node);
        if (!node.IsInsideTree())
        {
            node.QueueFree();
            GD.PushWarning("[MikuSkin] Ending BGM node failed to enter SceneTree.");
            return null;
        }
        _bgmNode = node;
        return _bgmNode;
    }

    private static Node? EnsureTransitionNode(SceneTree tree)
    {
        if (_transitionNode != null && GodotObject.IsInstanceValid(_transitionNode))
            return _transitionNode;

        var script = ResourceLoader.Load<GDScript>(EndingTransitionScriptPath);
        if (script?.New().AsGodotObject() is not Node node)
        {
            GD.PushWarning("[MikuSkin] Could not instantiate ending transition script: " + EndingTransitionScriptPath);
            return null;
        }
        node.Name = "MikuEndingTransition";
        tree.Root.AddChild(node);
        _transitionNode = node;
        return _transitionNode;
    }

    private static Vector2 GetMikuScreenUv(TheArchitect architect)
    {
        var fallback = new Vector2(0.34f, 0.56f);
        var node = NCombatRoom.Instance?.GetCreatureNode(architect.Owner?.Creature);
        if (node == null || !GodotObject.IsInstanceValid(node))
            return fallback;

        var viewportSize = node.GetViewportRect().Size;
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
            return fallback;

        var uv = node.GetGlobalTransformWithCanvas().Origin / viewportSize;
        uv.Y -= 0.08f;
        return uv.Clamp(new Vector2(0.12f, 0.12f), new Vector2(0.88f, 0.88f));
    }

    private static void BeginTeleportBloom(Vector2 originUv, float duration = 0.95f)
    {
        if (!Active || RunManager.Instance is not { IsInProgress: true, IsCleaningUp: false, IsAbandoned: false })
            return;
        if (Engine.GetMainLoop() is not SceneTree tree)
            return;

        EnsureTransitionNode(tree)?.Call("begin_bloom", originUv, duration);
    }

    private static void ReleaseTeleportBloom(float duration = 1.45f)
    {
        if (_transitionNode != null && GodotObject.IsInstanceValid(_transitionNode))
            _transitionNode.Call("release_reveal", duration);
    }

    internal static void ForceClearTransition()
    {
        if (_transitionNode != null && GodotObject.IsInstanceValid(_transitionNode))
            _transitionNode.Call("force_clear");
    }

    private static Shader? LoadArtRevealShader()
    {
        if (_artRevealShader != null && GodotObject.IsInstanceValid(_artRevealShader))
            return _artRevealShader;

        _artRevealShader = ResourceLoader.Load<Shader>(EndingArtShaderPath);
        if (_artRevealShader == null)
            GD.PushWarning("[MikuSkin] Ending art reveal shader missing: " + EndingArtShaderPath);
        return _artRevealShader;
    }

    private static ImageTexture? LoadEndingBgTexture()
    {
        if (_endingBgTexture != null && GodotObject.IsInstanceValid(_endingBgTexture))
            return _endingBgTexture;

        if (!Godot.FileAccess.FileExists(EndingBgPath))
        {
            GD.PushWarning("[MikuSkin] Ending illustration missing: " + EndingBgPath);
            return null;
        }

        var bytes = Godot.FileAccess.GetFileAsBytes(EndingBgPath);
        using var image = new Image();
        var err = image.LoadJpgFromBuffer(bytes);
        if (err != Error.Ok)
        {
            GD.PushWarning($"[MikuSkin] Failed to decode ending art ({err}): {EndingBgPath}");
            return null;
        }
        _endingBgTexture = ImageTexture.CreateFromImage(image);
        return _endingBgTexture;
    }
}

[HarmonyPatch(typeof(TheArchitect), nameof(TheArchitect.OnRoomEnter))]
internal static class ArchitectEnterPatch
{
    private static void Postfix(TheArchitect __instance) => ArchitectEnding.OnEnterArchitectRoom(__instance);
}

[HarmonyPatch(typeof(TheArchitect), "LoadDialogue")]
internal static class ArchitectDialogueLoadPatch
{
    private static void Postfix(TheArchitect __instance) => ArchitectEnding.OverrideDialogue(__instance);
}

[HarmonyPatch(typeof(TheArchitect), "ShowSpeechBubble")]
internal static class ArchitectBubblePatch
{
    private static bool Prefix(TheArchitect __instance, AncientDialogueLine line, Creature speaker) =>
        !ArchitectEnding.TryHandleSpeechBubble(__instance, line, speaker);
}

[HarmonyPatch(typeof(TheArchitect), "AnimPlayerAttackIfNecessary")]
internal static class ArchitectPlayerAttackPatch
{
    private static bool Prefix(TheArchitect __instance, ArchitectAttackers attackers, ref Task<bool> __result) =>
        !ArchitectEnding.TryCreateSingAttackTask(__instance, attackers, out __result);
}

[HarmonyPatch(typeof(TheArchitect), "AnimArchitectAttackIfNecessary")]
internal static class ArchitectRetaliatePatch
{
    private static bool Prefix(TheArchitect __instance, ArchitectAttackers attackers, ref Task __result) =>
        !ArchitectEnding.TryCreateTeleportTask(__instance, attackers, out __result);
}

[HarmonyPatch(typeof(NGameOverScreen), nameof(NGameOverScreen.AfterOverlayOpened))]
internal static class GameOverBackdropPatch
{
    private static void Postfix(NGameOverScreen __instance) => ArchitectEnding.ApplyGameOverBackdrop(__instance);
}

[HarmonyPatch(typeof(NGameOverScreen), "OpenSummaryScreen")]
internal static class GameOverSummaryBackstopPatch
{
    private static void Postfix(NGameOverScreen __instance) => ArchitectEnding.AdjustSummaryBackstop(__instance);
}

[HarmonyPatch(typeof(NGameOverScreen), nameof(NGameOverScreen._ExitTree))]
internal static class GameOverExitAudioPatch
{
    private static void Postfix()
    {
        ArchitectEnding.ForceClearTransition();
        ArchitectEnding.FadeOutAndStop(0.5f);
    }
}

[HarmonyPatch(typeof(NGameOverScreen), "ReturnToMainMenu")]
internal static class GameOverReturnAudioPatch
{
    private static void Prefix() => ArchitectEnding.FadeOutAndStop(0.8f);
}

[HarmonyPatch(typeof(NGameOverScreen), "OpenTimeline")]
internal static class GameOverTimelineAudioPatch
{
    private static void Prefix() => ArchitectEnding.FadeOutAndStop(0.8f);
}

[HarmonyPatch(typeof(NAudioManager), nameof(NAudioManager.PlayMusic))]
internal static class EndingGameOverMusicPatch
{
    private static bool Prefix(string music) => !ArchitectEnding.ShouldSuppressVanillaMusic(music);
}

[HarmonyPatch(typeof(NRunMusicController), nameof(NRunMusicController.UpdateAmbience))]
internal static class EndingSuppressAmbiencePatch
{
    private static bool Prefix() => !ArchitectEnding.ShouldSuppressRoomAmbience();
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.CleanUp))]
internal static class EndingRunCleanUpPatch
{
    private static void Prefix()
    {
        ArchitectEnding.ForceClearTransition();
        ArchitectEnding.FadeOutAndStop(0.5f);
    }
}
