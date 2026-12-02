using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Events.Custom;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Hcxmmx.MikuSkin;

internal static class IdleRooms
{
    private static PackedScene? _scene;
    private static void Attach(Node2D root, string kind)
    {
        if (root.GetNodeOrNull("MikuIdle") != null) return;
        var originals = new Godot.Collections.Array<Node2D>();
        foreach (var child in root.GetChildren())
            if (child is Node2D node && node.GetClass() == "SpineSprite") originals.Add(node);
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

    internal static void Merchant(NMerchantRoom room)
    {
        try
        {
            var players = AccessTools.Field(typeof(NMerchantRoom), "_players").GetValue(room) as IReadOnlyList<Player>;
            if (players == null || players.Count != room.PlayerVisuals.Count) return;
            for (int i = 0; i < players.Count; i++)
                if (Visuals.IsTarget(players[i].Character)) Attach(room.PlayerVisuals[i], "merchant");
        }
        catch (Exception ex) { GD.PushWarning("[MikuSkin] Merchant idle: " + ex.Message); }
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
