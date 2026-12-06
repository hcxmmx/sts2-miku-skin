using System.Reflection;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Events.Custom;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;

namespace Hcxmmx.MikuSkin;

internal static class IdleRooms
{
    private static readonly FieldInfo? MerchantPlayers = AccessTools.Field(typeof(NMerchantRoom), "_players");
    private static PackedScene? _scene;

    private static void Attach(Node2D root, string kind)
    {
        if (root.GetNodeOrNull("MikuIdle") != null) return;
        var originals = new Godot.Collections.Array<Node2D>();
        foreach (var child in root.GetChildren())
            if (child is Node2D node && node.GetClass() == "SpineSprite") originals.Add(node);
        if (originals.Count == 0) FindSpineChildren(root, originals, 3);
        if (originals.Count == 0) return;
        _scene ??= ResourceLoader.Load<PackedScene>("res://Miku_Hcxmmx/RoomIdle.tscn");
        if (_scene == null) return;
        var idle = _scene.Instantiate<Node2D>();
        idle.Name = "MikuIdle";
        root.AddChild(idle);
        // Keep native characters, animations, hitboxes and thought bubbles alive.
        // Hide only their drawing after the replacement's resources are ready.
        idle.CallDeferred("configure", originals, kind);
    }

    private static void FindSpineChildren(Node root, Godot.Collections.Array<Node2D> originals, int depth)
    {
        foreach (var child in root.GetChildren())
        {
            if (child.Name.ToString() is "MikuIdle" or "MikuSkin" or "MikuRestSprite") continue;
            if (child is Node2D node && node.GetClass() == "SpineSprite") originals.Add(node);
            else if (depth > 1) FindSpineChildren(child, originals, depth - 1);
        }
    }

    internal static void Merchant(NMerchantRoom room)
    {
        try
        {
            var players = MerchantPlayers?.GetValue(room) as IReadOnlyList<Player>;
            if (players == null || players.Count != room.PlayerVisuals.Count) return;
            for (int i = 0; i < players.Count; i++)
            {
                if (!IsMerchantTarget(players, i)) continue;
                Node2D visual = room.PlayerVisuals[i];
                var character = visual as NMerchantCharacter
                    ?? FindAncestor<NMerchantCharacter>(visual)
                    ?? visual.FindChildren("*", owned: false).OfType<NMerchantCharacter>().FirstOrDefault();
                Attach(character ?? visual, "merchant");
            }
        }
        catch (Exception ex) { GD.PushWarning("[MikuSkin] Merchant idle: " + ex.Message); }
    }

    internal static void MerchantCharacter(NMerchantCharacter character)
    {
        try
        {
            if (!GodotObject.IsInstanceValid(character) || !character.IsInsideTree()
                || character.GetNodeOrNull("MikuIdle") != null) return;

            var room = FindAncestor<NMerchantRoom>(character);
            if (room != null)
            {
                var players = MerchantPlayers?.GetValue(room) as IReadOnlyList<Player>;
                if (players == null) return;
                int index = -1;
                for (int i = 0; i < room.PlayerVisuals.Count; i++)
                {
                    Node2D visual = room.PlayerVisuals[i];
                    if (visual != character && !visual.IsAncestorOf(character) && !character.IsAncestorOf(visual))
                        continue;
                    index = i;
                    break;
                }
                if (index < 0 || index >= players.Count || !IsMerchantTarget(players, index)) return;
            }
            else if (!character.SceneFilePath.Contains("fool_merchant", StringComparison.OrdinalIgnoreCase)
                && !character.Name.ToString().Contains("FoolMerchant", StringComparison.OrdinalIgnoreCase))
                return;

            Attach(character, "merchant");
        }
        catch (Exception ex) { GD.PushWarning("[MikuSkin] Merchant character idle: " + ex.Message); }
    }

    private static T? FindAncestor<T>(Node node) where T : Node
    {
        for (Node? parent = node.GetParent(); parent != null; parent = parent.GetParent())
            if (parent is T match) return match;
        return null;
    }

    private static bool IsMerchantTarget(IReadOnlyList<Player> players, int index)
    {
        var player = players[index];
        return Visuals.IsTarget(player.Character)
            && (players.Count == 1 || MerchantSkinSelection.IsMikuSelected(player));
    }

    private static class MerchantSkinSelection
    {
        private static readonly Type? Sync = AccessTools.TypeByName("STS2SkinChanger.Core.MultiplayerSkinSync");
        private static readonly Type? Service = AccessTools.TypeByName("STS2SkinChanger.Core.SkinService");
        private static readonly MethodInfo? BeginScope = Sync == null ? null
            : AccessTools.Method(Sync, "BeginPlayerSelectionScopeForCharacter", [typeof(ulong), typeof(CharacterModel)]);
        private static readonly MethodInfo? GetProvider = Service == null ? null
            : AccessTools.Method(Service, "GetSelectedFullRuntimeProvider", [typeof(string)])
                ?? AccessTools.Method(Service, "GetSelectedRuntimeProvider", [typeof(string)]);

        internal static bool IsMikuSelected(Player player)
        {
            if (Sync == null && Service == null) return true;
            if (BeginScope != null && GetProvider != null)
            {
                try
                {
                    using var scope = BeginScope.Invoke(null, [player.NetId, player.Character]) as IDisposable;
                    if (scope != null)
                    {
                        var provider = GetProvider.Invoke(null, ["fool"]);
                        if (provider == null) return false;
                        if (provider is string id) return IsMikuId(id);

                        var providerType = provider.GetType();
                        var description = provider.ToString();
                        if (IsMikuId(description)) return true;
                        bool hasId = false;
                        foreach (var name in new[] { "ProviderId", "ModId", "SkinId", "Id" })
                        {
                            if (AccessTools.Property(providerType, name)?.GetValue(provider) is not string value)
                                continue;
                            if (IsMikuId(value)) return true;
                            hasId |= !string.IsNullOrEmpty(value);
                        }
                        if (hasId) return false;
                    }
                }
                catch (Exception) { /* Optional SkinChanger API may differ between versions. */ }
            }
            return LocalContext.IsMe(player);
        }

        private static bool IsMikuId(string? id) =>
            id?.Contains("MikuSkin", StringComparison.OrdinalIgnoreCase) == true;
    }

    internal static void Rest(NRestSiteCharacter character)
    {
        try
        {
            if (!Visuals.IsTarget(character.Player?.Character)) return;
            if (character.GetNodeOrNull("MikuRestSprite") != null) return;
            var spineNodes = new List<Node2D>();
            foreach (var child in character.GetChildren())
                if (child is Node2D node && node.GetClass() == "SpineSprite") spineNodes.Add(node);
            // Older STS2 builds already render a Sprite2D using our same-path placeholder override.
            if (spineNodes.Count == 0) return;
            var texture = ResourceLoader.Load<Texture2D>("res://images/rooms/rest_sites/rest_site_fool_placeholder.png");
            if (texture == null)
            {
                GD.PushWarning("[MikuSkin] Rest sitting texture missing.");
                return;
            }
            foreach (var node in spineNodes)
            {
                node.Hide();
                var color = node.Modulate;
                color.A = 0f;
                node.Modulate = color;
            }
            var sprite = new Sprite2D
            {
                Name = "MikuRestSprite",
                Texture = texture,
                Centered = true,
                Position = new Vector2(-23.684f, -209.209f),
                Scale = new Vector2(1.15024f, 1.15024f)
            };
            character.AddChild(sprite);
            character.MoveChild(sprite, 0);
        }
        catch (Exception ex) { GD.PushWarning("[MikuSkin] Rest idle: " + ex.Message); }
    }

    internal static void FakeMerchant(NCreatureVisuals visuals)
    {
        try
        {
            if (!GodotObject.IsInstanceValid(visuals) || !visuals.IsInsideTree()) return;
            for (Node? parent = visuals.GetParent(); parent != null; parent = parent.GetParent())
                if (parent is NFakeMerchant)
                {
                    GD.Print("[MikuSkin] Fake merchant visuals observed.");
                    Attach(visuals, "fake_merchant");
                    return;
                }
        }
        catch (Exception ex) { GD.PushWarning("[MikuSkin] Fake merchant idle: " + ex.Message); }
    }
}

[HarmonyPatch(typeof(NMerchantRoom), nameof(NMerchantRoom._Ready))]
internal static class MerchantIdlePatch
{
    private static void Postfix(NMerchantRoom __instance) => IdleRooms.Merchant(__instance);
}

[HarmonyPatch(typeof(NMerchantCharacter), nameof(NMerchantCharacter._Ready))]
internal static class MerchantCharacterIdlePatch
{
    private static void Postfix(NMerchantCharacter __instance) =>
        Callable.From(() => IdleRooms.MerchantCharacter(__instance)).CallDeferred();
}

[HarmonyPatch(typeof(CharacterModel), nameof(CharacterModel.CreateVisuals))]
internal static class FakeMerchantIdlePatch
{
    private static void Postfix(CharacterModel __instance, NCreatureVisuals __result)
    {
        if (!Visuals.IsTarget(__instance) || !GodotObject.IsInstanceValid(__result)) return;
        // Let the caller parent the visuals before checking whether they belong to the event.
        Callable.From(() => IdleRooms.FakeMerchant(__result)).CallDeferred();
    }
}

[HarmonyPatch(typeof(NRestSiteCharacter), nameof(NRestSiteCharacter._Ready))]
internal static class RestIdlePatch
{
    private static void Postfix(NRestSiteCharacter __instance) => IdleRooms.Rest(__instance);
}
