using System.Reflection;
using System.Text.Json;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.FoolArrows;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;
using FileAccess = Godot.FileAccess;

namespace Hcxmmx.MikuSkin;

internal static class CombatHud
{
    internal const string ActiveMeta = "miku_combat_hud";
    internal const string SymbolMeta = "miku_symbol";
    internal const string ThemeMeta = "miku_theme_color";
    internal const string ExitGhostMeta = "miku_exit_ghost";
    internal const string ProjectorName = "MikuProjector";
    internal const string RuntimePath = "res://Miku_Hcxmmx/Runtime/";
    internal const string AssetPath = "res://Miku_Hcxmmx/Assets/CombatHud/";
    internal static readonly Color BaseTint = new("39C5BB");

    internal static void SetTints(Control projector, Color top, float topActive,
        Color mid, float midActive, Color bottom, float bottomActive, bool immediate = false) =>
        projector.Call("set_zone_tints", top, topActive, mid, midActive, bottom, bottomActive, immediate);

    internal static void ClearExitGhosts(Control? bow)
    {
        if (bow == null) return;
        foreach (var child in bow.GetChildren())
            if (child is Control ctrl && ctrl.GetMeta(ExitGhostMeta, false).AsBool())
                ctrl.QueueFree();
    }

    internal static void Warn(string method, Exception error) =>
        GD.PushWarning($"[MikuSkin] Combat HUD {method}: {error}");
}

[HarmonyPatch(typeof(NFoolCombatUi), nameof(NFoolCombatUi.Initialize))]
internal static class CombatHudInitializePatch
{
    private const string BowMeta = "miku_original_bow_tint";
    private const string PositionMeta = "miku_original_slot_position";
    private const string SeparationMeta = "miku_original_arrow_separation";
    private static readonly float[] SlotHeights = [56f, 84f, 120f, 156f, 184f];
    private static GDScript? _projectorScript;

    private static void Postfix(NFoolCombatUi __instance, Player? player)
    {
        try
        {
            var bow = __instance.GetNodeOrNull<TextureRect>("Bow");
            var arrows = __instance.GetNodeOrNull<HBoxContainer>("%ArrowContainer");
            if (!Visuals.IsTarget(player?.Character))
            {
                __instance.SetMeta(CombatHud.ActiveMeta, false);
                CombatHud.ClearExitGhosts(bow);
                if (bow?.HasMeta(BowMeta) != true) return;

                bow.SelfModulate = bow.GetMeta(BowMeta).AsColor();
                bow.GetNodeOrNull<Control>(CombatHud.ProjectorName)?.Hide();
                SetSlots(__instance, active: false);
                if (arrows?.HasMeta(SeparationMeta) == true)
                    arrows.AddThemeConstantOverride("separation", arrows.GetMeta(SeparationMeta).AsInt32());
                else
                    arrows?.RemoveThemeConstantOverride("separation");
                return;
            }

            if (bow == null) throw new InvalidOperationException("Missing Bow.");
            CombatHud.ClearExitGhosts(bow);
            var projector = bow.GetNodeOrNull<Control>(CombatHud.ProjectorName);
            if (projector == null)
            {
                _projectorScript ??= ResourceLoader.Load<GDScript>(CombatHud.RuntimePath + "CombatHudProjector.gd");
                projector = _projectorScript?.New().AsGodotObject() as Control
                    ?? throw new InvalidOperationException("Projector script could not load.");
                projector.Name = CombatHud.ProjectorName;
                bow.AddChild(projector);
                bow.MoveChild(projector, 0);
                projector.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            }
            CombatHud.SetTints(projector, CombatHud.BaseTint, 0f, CombatHud.BaseTint, 0f, CombatHud.BaseTint, 0f, immediate: true);
            projector.Call("set_glow_strength", 1f);
            if (!bow.HasMeta(BowMeta))
            {
                bow.SetMeta(BowMeta, bow.SelfModulate);
                if (arrows?.HasThemeConstantOverride("separation") == true)
                    arrows.SetMeta(SeparationMeta, arrows.GetThemeConstant("separation"));
            }
            SetSlots(__instance, active: true);
            arrows?.AddThemeConstantOverride("separation", 2);
            bow.SelfModulate = Colors.Transparent;
            bow.Show();
            projector.Show();
            __instance.SetMeta(CombatHud.ActiveMeta, true);
        }
        catch (Exception ex) { CombatHud.Warn(nameof(NFoolCombatUi.Initialize), ex); }
    }

    private static void SetSlots(NFoolCombatUi hud, bool active)
    {
        for (int index = 0; index < SlotHeights.Length; index++)
        {
            var slot = hud.GetNodeOrNull<Node2D>($"%Pos{index}");
            if (slot == null) continue;
            if (active)
            {
                if (!slot.HasMeta(PositionMeta)) slot.SetMeta(PositionMeta, slot.Position);
                slot.Position = new Vector2(44.5f, SlotHeights[index]);
            }
            else if (slot.HasMeta(PositionMeta))
            {
                slot.Position = slot.GetMeta(PositionMeta).AsVector2();
            }
        }
    }
}

[HarmonyPatch(typeof(NFoolCombatUi), "SetMelodyAmounts")]
internal static class CombatHudMelodyAmountsPatch
{
    private static readonly FieldInfo PlayerField = AccessTools.Field(typeof(NFoolCombatUi), "_player");
    private static readonly Func<Player, CardTag, bool>? HasMelody =
        (AccessTools.Method(typeof(MelodyCmd), "HasMelody", [typeof(Player), typeof(CardTag)])
            ?? AccessTools.Method(typeof(MelodyCmd), "PlayedThisTurn", [typeof(Player), typeof(CardTag)]))
        ?.CreateDelegate<Func<Player, CardTag, bool>>();

    private static void Prefix(NFoolCombatUi __instance)
    {
        try
        {
            if (HasMelody == null || !__instance.GetMeta(CombatHud.ActiveMeta, false).AsBool()) return;
            if (PlayerField.GetValue(__instance) is not Player player) return;
            var bow = __instance.GetNodeOrNull<Control>("Bow");
            var container = __instance.GetNodeOrNull<Control>("%SymbolContainer");
            if (bow == null || container == null) return;

            foreach (var symbol in container.GetChildren().OfType<NFoolCombatSymbol>())
            {
                if (!symbol.Visible || !symbol.GetMeta(CombatHud.SymbolMeta, false).AsBool()) continue;
                if (HasMelody(player, symbol.symbolType)) continue;
                if (CombatHudSymbolReadyPatch.SymbolField.GetValue(symbol) is not TextureRect srcAvatar) continue;
                if (CombatHudSymbolReadyPatch.GetBadgeShader() is not { } badgeShader) continue;

                var color = symbol.GetMeta(CombatHud.ThemeMeta, CombatHud.BaseTint).AsColor();
                var ghost = new Control
                {
                    Name = "MikuExitGhost",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Size = new Vector2(84f, 84f),
                    Position = container.Position + symbol.Position,
                };
                ghost.SetMeta(CombatHud.ExitGhostMeta, true);

                var badgeMat = new ShaderMaterial { Shader = badgeShader };
                badgeMat.SetShaderParameter("theme_color", color);
                badgeMat.SetShaderParameter("glow_strength", 1f);
                badgeMat.SetShaderParameter("standby_alpha", 0f);
                badgeMat.SetShaderParameter("active_amount", 1f);
                badgeMat.SetShaderParameter("pulse", 0.35f);

                var badge = new ColorRect
                {
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Material = badgeMat,
                    Size = Vector2.One * CombatHudSymbolReadyPatch.BadgeSize,
                    PivotOffset = Vector2.One * (CombatHudSymbolReadyPatch.BadgeSize * 0.5f),
                    Position = Vector2.One * (42f - CombatHudSymbolReadyPatch.BadgeSize * 0.5f),
                };

                var ghostAvatar = new TextureRect
                {
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = srcAvatar.Texture,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    Size = srcAvatar.Size,
                    PivotOffset = srcAvatar.PivotOffset,
                    Position = srcAvatar.Position,
                    Rotation = srcAvatar.Rotation,
                    Scale = srcAvatar.Scale,
                    Modulate = srcAvatar.Modulate,
                };

                ghost.AddChild(badge);
                ghost.AddChild(ghostAvatar);
                bow.AddChild(ghost);

                var tween = ghost.CreateTween().SetParallel();
                tween.TweenProperty(ghostAvatar, "position:y", ghostAvatar.Position.Y - 10f, 0.30)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                tween.TweenProperty(ghostAvatar, "scale", Vector2.One * 0.72f, 0.30)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
                tween.TweenProperty(ghostAvatar, "modulate:a", 0f, 0.26)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                tween.TweenProperty(badge, "scale", Vector2.One * 1.18f, 0.34)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                tween.TweenMethod(Callable.From<float>(v => badgeMat.SetShaderParameter("active_amount", v)),
                    1f, 0f, 0.34).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                tween.TweenMethod(Callable.From<float>(v => badgeMat.SetShaderParameter("pulse", v)),
                    0.35f, 0f, 0.30).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                tween.Chain().TweenCallback(Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(ghost)) ghost.QueueFree();
                }));
            }
        }
        catch (Exception ex) { CombatHud.Warn("SetMelodyAmounts.Prefix", ex); }
    }

    private static void Postfix(NFoolCombatUi __instance)
    {
        try
        {
            if (!__instance.GetMeta(CombatHud.ActiveMeta, false).AsBool()) return;
            RefreshTints(__instance);
        }
        catch (Exception ex) { CombatHud.Warn("SetMelodyAmounts", ex); }
    }

    private static void RefreshTints(NFoolCombatUi hud)
    {
        var projector = hud.GetNodeOrNull<Control>("Bow/" + CombatHud.ProjectorName);
        var container = hud.GetNodeOrNull<Control>("%SymbolContainer");
        if (projector == null || container == null) return;

        var colors = container.GetChildren().OfType<NFoolCombatSymbol>()
            .Where(symbol => symbol.Visible)
            .OrderBy(symbol => symbol.symbolType)
            .Select(symbol => symbol.GetMeta(CombatHud.ThemeMeta, CombatHud.BaseTint).AsColor())
            .ToArray();
        var top = colors.Length >= 2 ? colors[0] : CombatHud.BaseTint;
        var bottom = colors.Length >= 2 ? colors[^1] : CombatHud.BaseTint;
        var (mid, midActive) = colors.Length switch
        {
            0 => (CombatHud.BaseTint, 0f),
            1 => (colors[0], 1f),
            2 => (top.Lerp(bottom, 0.5f), 0.35f),
            _ => (colors[1], 1f),
        };
        float endActive = colors.Length >= 2 ? 1f : 0f;
        CombatHud.SetTints(projector, top, endActive, mid, midActive, bottom, endActive);
    }
}

[HarmonyPatch(typeof(NFoolCombatSymbol), nameof(NFoolCombatSymbol._Ready))]
internal static class CombatHudSymbolReadyPatch
{
    internal static readonly FieldInfo SymbolField = AccessTools.Field(typeof(NFoolCombatSymbol), "_symbol");
    private static readonly FieldInfo GlowField = AccessTools.Field(typeof(NFoolCombatSymbol), "_glow");
    internal static readonly Vector2 AvatarPosition = new(7f, 5f);
    internal const float BadgeSize = 70f / 1.20f / 0.62f;
    private static Shader? _badgeShader;

    internal static Shader? GetBadgeShader() =>
        _badgeShader ??= ResourceLoader.Load<Shader>(CombatHud.RuntimePath + "CombatHudBadge.gdshader");

    private static void Postfix(NFoolCombatSymbol __instance)
    {
        try
        {
            Node? parent = __instance.GetParent();
            while (parent != null && parent is not NFoolCombatUi) parent = parent.GetParent();
            if (parent is not NFoolCombatUi hud || !hud.GetMeta(CombatHud.ActiveMeta, false).AsBool()) return;

            string? key = __instance.symbolType switch
            {
                CardTag.Wah => "wah",
                CardTag.Cho => "cho",
                CardTag.Ki => "ki",
                _ => null,
            };
            if (key == null || SymbolField.GetValue(__instance) is not TextureRect avatar) return;
            var badgeShader = GetBadgeShader();
            if (badgeShader == null || CombatHudMelodyPool.Draw(key) is not { } entry) return;

            if (CombatHudSymbolProcessPatch.SpawnTween.GetValue(__instance) is Tween oldTween && oldTween.IsValid())
                oldTween.Kill();

            var material = new ShaderMaterial { Shader = badgeShader };
            material.SetShaderParameter("theme_color", entry.Color);
            material.SetShaderParameter("glow_strength", 1f);
            material.SetShaderParameter("standby_alpha", 0f);
            material.SetShaderParameter("active_amount", 0f);
            material.SetShaderParameter("pulse", 1f);
            var badge = new ColorRect
            {
                Name = "MikuBadge",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Material = material,
                Size = Vector2.One * BadgeSize,
                PivotOffset = Vector2.One * (BadgeSize * 0.5f),
                Position = Vector2.One * (42f - BadgeSize * 0.5f),
                Scale = Vector2.One * 0.58f,
            };

            __instance.Material = null;
            __instance.SelfModulate = Colors.White;
            (GlowField.GetValue(__instance) as TextureRect)?.Hide();
            __instance.AddChild(badge);
            __instance.MoveChild(badge, 0);

            avatar.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
            avatar.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
            avatar.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
            avatar.Material = null;
            avatar.Texture = entry.Texture;
            avatar.Size = new Vector2(70f, 70f);
            avatar.PivotOffset = new Vector2(35f, 35f);
            avatar.Position = AvatarPosition + new Vector2(0f, 10f);
            avatar.Scale = Vector2.One * 0.65f;
            avatar.Rotation = 0f;
            avatar.Modulate = new Color(1.16f, 1.16f, 1.16f, 0f);
            __instance.SetMeta(CombatHud.ThemeMeta, entry.Color);
            __instance.SetMeta(CombatHud.SymbolMeta, true);

            var tween = __instance.CreateTween().SetParallel();
            CombatHudSymbolProcessPatch.SpawnTween.SetValue(__instance, tween);
            tween.TweenProperty(avatar, "position", AvatarPosition, 0.36)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(avatar, "scale", Vector2.One, 0.36)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(avatar, "modulate", Colors.White, 0.32)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(badge, "scale", Vector2.One, 0.35)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tween.TweenMethod(Callable.From<float>(value => material.SetShaderParameter("active_amount", value)),
                0f, 1f, 0.32).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tween.TweenMethod(Callable.From<float>(value => material.SetShaderParameter("pulse", value)),
                1f, 0f, 0.52).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }
        catch (Exception ex) { CombatHud.Warn("NFoolCombatSymbol._Ready", ex); }
    }
}

[HarmonyPatch(typeof(NFoolCombatSymbol), nameof(NFoolCombatSymbol._Process))]
internal static class CombatHudSymbolProcessPatch
{
    private static readonly FieldInfo TimeOffset = AccessTools.Field(typeof(NFoolCombatSymbol), "_timeOffset");
    internal static readonly FieldInfo SpawnTween = AccessTools.Field(typeof(NFoolCombatSymbol), "_spawnTween");

    private static bool Prefix(NFoolCombatSymbol __instance)
    {
        try
        {
            if (!__instance.GetMeta(CombatHud.SymbolMeta, false).AsBool()) return true;
            if (CombatHudSymbolReadyPatch.SymbolField.GetValue(__instance) is not TextureRect avatar) return true;

            if (SpawnTween.GetValue(__instance) is Tween tween && tween.IsValid() && tween.IsRunning())
                return false;

            float t = Time.GetTicksMsec() * 0.001f + (float)TimeOffset.GetValue(__instance)!;
            avatar.Position = CombatHudSymbolReadyPatch.AvatarPosition;
            avatar.Rotation = Mathf.DegToRad(Mathf.Sin(t * 2.1f) * 4.2f);
            avatar.Scale = Vector2.One * (1f + 0.025f * Mathf.Sin(t * 4.2f));
            return false;
        }
        catch (Exception ex)
        {
            CombatHud.Warn("NFoolCombatSymbol._Process", ex);
            return true;
        }
    }
}

[HarmonyPatch(typeof(NFoolArrowUi), nameof(NFoolArrowUi._Ready))]
internal static class CombatHudArrowReadyPatch
{
    private static readonly FieldInfo Slot = AccessTools.Field(typeof(NFoolArrowUi), "_arrowSlot");
    private static readonly FieldInfo Visual = AccessTools.Field(typeof(NFoolArrowUi), "_visual");
    private static readonly FieldInfo Outline = AccessTools.Field(typeof(NFoolArrowUi), "_outline");
    private static Texture2D? _leek;
    private static Shader? _ghostShader;

    private static void Postfix(NFoolArrowUi __instance)
    {
        try
        {
            var arrowSlot = Slot.GetValue(__instance) as ArrowSlot;
            if (!Visuals.IsTarget(arrowSlot?.owner?.Character)) return;
            if (Visual.GetValue(__instance) is not TextureRect visual ||
                Outline.GetValue(__instance) is not TextureRect outline) return;
            _leek ??= ResourceLoader.Load<Texture2D>(CombatHud.AssetPath + "leek_arrow.png");
            _ghostShader ??= ResourceLoader.Load<Shader>(CombatHud.RuntimePath + "CombatHudLeekGhost.gdshader");
            if (_leek == null || _ghostShader == null) return;

            var pivot = new Vector2(20f, 98f);
            __instance.CustomMinimumSize = new Vector2(40f, 147f);
            __instance.PivotOffset = pivot;
            visual.PivotOffset = pivot;
            outline.PivotOffset = pivot;
            visual.Texture = _leek;
            outline.Texture = _leek;
            outline.Material = new ShaderMaterial { Shader = _ghostShader };
        }
        catch (Exception ex) { CombatHud.Warn("NFoolArrowUi._Ready", ex); }
    }
}

internal sealed class CombatHudMelodyPool
{
    internal sealed record Entry(Texture2D Texture, Color Color);

    private static readonly Lazy<Dictionary<string, CombatHudMelodyPool>> Pools = new(Load);
    private readonly List<Entry> _entries = [];
    private int[] _bag = [];
    private int _next;
    private int _last = -1;

    internal static Entry? Draw(string key) => Pools.Value[key].Draw();

    private Entry? Draw()
    {
        if (_entries.Count == 0) return null;
        if (_next == _bag.Length)
        {
            _bag = Enumerable.Range(0, _entries.Count).ToArray();
            Random.Shared.Shuffle(_bag);
            if (_bag.Length >= 2 && _bag[0] == _last)
            {
                int swap = Random.Shared.Next(1, _bag.Length);
                (_bag[0], _bag[swap]) = (_bag[swap], _bag[0]);
            }
            _next = 0;
        }
        _last = _bag[_next++];
        return _entries[_last];
    }

    private static Dictionary<string, CombatHudMelodyPool> Load()
    {
        var manifestPath = CombatHud.AssetPath + "combat_hud.json";
        using var manifest = FileAccess.FileExists(manifestPath)
            ? JsonDocument.Parse(FileAccess.GetFileAsString(manifestPath))
            : null;
        var root = manifest?.RootElement ?? default;
        var fallbackColors = Property(root, "fallback_colors");
        var melodies = Property(root, "melodies");
        var pools = new Dictionary<string, CombatHudMelodyPool>();
        foreach (var (key, folder) in new[] { ("wah", "Wah"), ("cho", "Cho"), ("ki", "Ki") })
        {
            var pool = new CombatHudMelodyPool();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var fallback = Color.FromString(StringProperty(fallbackColors, key), CombatHud.BaseTint);
            var configured = Property(melodies, key);
            if (configured.ValueKind == JsonValueKind.Array)
                foreach (var item in configured.EnumerateArray())
                    Add(StringProperty(item, "texture"), Color.FromString(StringProperty(item, "color"), fallback));

            string directory = CombatHud.AssetPath + "Melodies/" + folder;
            using var access = DirAccess.Open(directory);
            if (access != null)
            {
                // ResourceLoader exposes imported PNG paths in exported packs.
                foreach (var file in ResourceLoader.ListDirectory(directory))
                    if (file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                        Add(directory + "/" + file, fallback);
            }
            pools.Add(key, pool);

            void Add(string path, Color color)
            {
                if (path.Length == 0 || !seen.Add(path) || !ResourceLoader.Exists(path)) return;
                if (ResourceLoader.Load<Texture2D>(path) is { } texture)
                    pool._entries.Add(new Entry(texture, color));
            }
        }
        return pools;
    }

    private static JsonElement Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    private static string StringProperty(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() ?? "" : "";
}
