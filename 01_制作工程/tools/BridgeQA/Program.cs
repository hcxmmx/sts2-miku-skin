using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

var gameDir = Path.GetFullPath(args[0]);
var modPath = Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    var path = Path.Combine(gameDir, name.Name + ".dll");
    return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
};
var game = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(gameDir, "sts2.dll"));
var mod = AssemblyLoadContext.Default.LoadFromAssemblyPath(modPath);
const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
foreach (var type in mod.GetTypes())
foreach (var method in type.GetMethods(All | BindingFlags.DeclaredOnly))
    if (!method.ContainsGenericParameters && method.GetMethodBody() != null)
        RuntimeHelpers.PrepareMethod(method.MethodHandle);

var harmonyAssembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(gameDir, "0Harmony.dll"));
var harmonyType = harmonyAssembly.GetType("HarmonyLib.Harmony", true)!;
var command = game.GetType("MegaCrit.Sts2.Core.Commands.Builders.AttackCommand", true)!;
var state = (command.GetMethod("ExecuteInternal", All) ?? command.GetMethod("Execute", All))!
    .GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType;
var moveNext = state.GetMethod("MoveNext", All)!;
var otherMods = args.Skip(2).Where(value => value != "--miku-first").ToArray();
bool withRitsu = false;
void PatchOtherMods()
{
    foreach (var path in otherMods)
    {
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(path));
        if (assembly.GetType("YUSilentThreeStages.FakeMerchantAppearance") is Type hunterMerchant)
        {
            var hunter = Activator.CreateInstance(harmonyType, "YUSilentThreeStages")!;
            hunterMerchant.GetMethod("Install", All)!.Invoke(null, [hunter]);
            Console.WriteLine("COMPAT YUSilentThreeStages fake merchant patch");
            continue;
        }
        if (assembly.GetType("STS2RitsuLib.Combat.AttackHits.Patches.AttackCommandExecuteHitHookPatch") is Type ritsuPatch)
        {
            var harmonyMethod = harmonyAssembly.GetType("HarmonyLib.HarmonyMethod", true)!;
            var transpiler = Activator.CreateInstance(harmonyMethod, ritsuPatch.GetMethod("Transpiler", All))!;
            var ritsu = Activator.CreateInstance(harmonyType, "com.ritsukage.sts2-RitsuLib.framework-core")!;
            var patch = harmonyType.GetMethods().Single(method => method.Name == "Patch");
            patch.Invoke(ritsu, patch.GetParameters().Select(parameter =>
                    parameter.Name switch
                    {
                        "original" => (object)moveNext,
                        "transpiler" => transpiler,
                        _ => null
                    }).ToArray());
            withRitsu = true;
            Console.WriteLine("COMPAT RitsuLib per-hit patch");
            continue;
        }
        var kingGlobals = assembly.GetType("Hcxmmx.KingMod.Scripts.KingGlobals");
        var id = kingGlobals?.GetField("HarmonyId", All)?.GetRawConstantValue() as string
            ?? "miku.compat." + assembly.GetName().Name;
        var instance = Activator.CreateInstance(harmonyType, id)!;
        harmonyType.GetMethod("PatchAll", [typeof(Assembly)])!.Invoke(instance, [assembly]);
        Console.WriteLine("COMPAT " + assembly.GetName().Name);
    }
}
if (!args.Contains("--miku-first")) PatchOtherMods();
var harmony = Activator.CreateInstance(harmonyType, "miku.bridge.qa")!;
harmonyType.GetMethod("PatchAll", [typeof(Assembly)])!.Invoke(harmony, [mod]);
if (args.Contains("--miku-first")) PatchOtherMods();
var patched = ((IEnumerable<MethodBase>)harmonyType.GetMethod("GetPatchedMethods")!.Invoke(harmony, null)!).ToArray();
foreach (var method in patched) Console.WriteLine("PATCH " + method.DeclaringType!.FullName + "." + method.Name);
var melodyCommand = game.GetType("MegaCrit.Sts2.Core.Commands.MelodyCmd", true)!;
bool commandMelodyAudio = melodyCommand.GetMethod("HasMelody", All) != null;
var hudMelody = mod.GetType("Hcxmmx.MikuSkin.CombatHudMelodyAmountsPatch", true)!
    .GetField("HasMelody", All)!.GetValue(null) as Delegate;
if (hudMelody?.Method.Name != (commandMelodyAudio ? "HasMelody" : "PlayedThisTurn"))
    throw new Exception("Combat HUD is not reading the game's active melody state.");
var expectedHooks = game.GetType("MegaCrit.Sts2.Core.Nodes.Screens.Blitz.NBlitzScreen") != null ? 56 : 51;
if (commandMelodyAudio) expectedHooks -= 5;
if (patched.Length != expectedHooks) throw new Exception($"Expected {expectedHooks} bridge hooks, found " + patched.Length);
foreach (var (typeName, methodName) in new[]
{
    ("NFoolCombatUi", "Initialize"),
    ("NFoolCombatUi", "SetMelodyAmounts"),
    ("NFoolCombatSymbol", "_Ready"),
    ("NFoolCombatSymbol", "_Process"),
    ("NFoolArrowUi", "_Ready"),
})
    if (!patched.Any(method => method.DeclaringType?.FullName == "MegaCrit.Sts2.Core.Nodes.Combat." + typeName
        && method.Name == methodName))
        throw new Exception($"Expected combat HUD hook: {typeName}.{methodName}");
foreach (var name in new[] { "OnRoomEnter", "LoadDialogue", "ShowSpeechBubble", "AnimPlayerAttackIfNecessary", "AnimArchitectAttackIfNecessary" })
    if (!patched.Any(method => method.DeclaringType?.FullName == "MegaCrit.Sts2.Core.Models.Events.TheArchitect" && method.Name == name))
        throw new Exception("Expected Architect ending hook: " + name);
foreach (var name in new[] { "AfterOverlayOpened", "OpenSummaryScreen", "_ExitTree", "ReturnToMainMenu", "OpenTimeline" })
    if (!patched.Any(method => method.DeclaringType?.FullName == "MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen.NGameOverScreen" && method.Name == name))
        throw new Exception("Expected GameOver ending hook: " + name);
foreach (var (typeName, methodName) in new[]
{
    ("MegaCrit.Sts2.Core.Nodes.Audio.NAudioManager", "PlayMusic"),
    ("MegaCrit.Sts2.Core.Nodes.Audio.NRunMusicController", "UpdateAmbience"),
    ("MegaCrit.Sts2.Core.Runs.RunManager", "CleanUp"),
})
    if (!patched.Any(method => method.DeclaringType?.FullName == typeName && method.Name == methodName))
        throw new Exception($"Expected ending audio hook: {typeName}.{methodName}");
if (!patched.Any(method => method.DeclaringType?.FullName == "MegaCrit.Sts2.Core.Nodes.RestSite.NRestSiteCharacter"
    && method.Name == "_Ready"))
    throw new Exception("Expected rest site character hook.");
if (!patched.Any(method => method.DeclaringType?.FullName == "MegaCrit.Sts2.Core.Nodes.Screens.Shops.NMerchantCharacter"
    && method.Name == "_Ready"))
    throw new Exception("Expected merchant character hook.");
var playerType = game.GetType("MegaCrit.Sts2.Core.Entities.Players.Player", true)!;
if (!patched.Any(method => method.DeclaringType?.FullName == "MegaCrit.Sts2.Core.Commands.SfxCmd"
    && method.Name == "PlayDeath" && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual([playerType])))
    throw new Exception("Expected player death sound hook.");

var processor = harmonyAssembly.GetType("HarmonyLib.PatchProcessor", true)!;
var instructionsMethod = processor.GetMethods(All).Single(method => method.Name == "GetCurrentInstructions"
    && !method.GetParameters().Any(parameter => parameter.ParameterType.IsByRef));
var values = instructionsMethod.GetParameters().Select(parameter => parameter.ParameterType == typeof(MethodBase)
    ? (object)moveNext : parameter.ParameterType == typeof(int) ? int.MaxValue : null).ToArray();
var instructions = (System.Collections.IEnumerable)instructionsMethod.Invoke(null, values)!;
var calls = instructions.Cast<object>().Select(instruction => instruction.GetType().GetField("operand")!.GetValue(instruction))
    .OfType<MethodInfo>().ToArray();
var damageWrapper = withRitsu ? "DealDamageWithRitsu" : "DealDamage";
if (calls.Count(method => method.DeclaringType?.Name == "CombatVfx" && method.Name == damageWrapper) != 1
    || calls.Count(method => method.DeclaringType?.Name == "CombatVfx" && method.Name == "TriggerAttack") != 1)
    throw new Exception("Scoped damage or animation wrapper count mismatch.");
var damage = mod.GetType("Hcxmmx.MikuSkin.CombatPatchTargets", true)!.GetField("Damage", All)!.GetValue(null) as MethodInfo;
var damageState = damage!.GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType;
values = instructionsMethod.GetParameters().Select(parameter => parameter.ParameterType == typeof(MethodBase)
    ? (object)damageState.GetMethod("MoveNext", All)! : parameter.ParameterType == typeof(int) ? int.MaxValue : null).ToArray();
instructions = (System.Collections.IEnumerable)instructionsMethod.Invoke(null, values)!;
calls = instructions.Cast<object>().Select(instruction => instruction.GetType().GetField("operand")!.GetValue(instruction))
    .OfType<MethodInfo>().ToArray();
foreach (var name in new[] { "ObserveResult", "ReplacesSpark", "ReplacesDamageSound" })
    if (calls.Count(method => method.DeclaringType?.Name == "CombatVfx" && method.Name == name) != 1)
        throw new Exception("Expected one resolved-impact wrapper: " + name);
var melodyTargets = commandMelodyAudio
    ? new[] { melodyCommand.GetMethod("PlayMelodyVfx", All)!.GetCustomAttribute<AsyncStateMachineAttribute>()!
        .StateMachineType.GetMethod("MoveNext", All)! }
    : new[] { "NWahVfx", "NChoVfx", "NKiVfx" }.Select(name =>
        game.GetType("MegaCrit.Sts2.Core.Nodes.Vfx." + name, true)!.GetMethod("_Ready", All)!).ToArray();
foreach (var target in melodyTargets)
{
    if (!patched.Contains(target)) throw new Exception("Expected melody sound hook: " + target);
    var wrapper = commandMelodyAudio ? "CommandMelody" : "Melody";
    var wrappers = ReadInstructions(target).Count(instruction => instruction.Operand is MethodInfo method
        && method.DeclaringType?.Name == "UserAudio" && method.Name == wrapper);
    if (wrappers != 1) throw new Exception("Expected one scoped melody sound wrapper: " + target);
}
foreach (var target in patched.Where(method => method.Name == "RetrieveAndFree"
    || method.DeclaringType?.FullName?.Contains("Models.Cards.") == true))
{
    values = instructionsMethod.GetParameters().Select(parameter => parameter.ParameterType == typeof(MethodBase)
        ? (object)target : parameter.ParameterType == typeof(int) ? int.MaxValue : null).ToArray();
    instructions = (System.Collections.IEnumerable)instructionsMethod.Invoke(null, values)!;
    var wrappers = instructions.Cast<object>().Select(instruction => instruction.GetType().GetField("operand")!.GetValue(instruction))
        .OfType<MethodInfo>().Count(method => method.DeclaringType?.Name == "UserAudio"
            && method.Name is "CardSound" or "RetrieveSound");
    if (wrappers != 1) throw new Exception("Expected one scoped sound wrapper: " + target);
}
Console.WriteLine($"MIKU_BRIDGE_QA PASS JIT, {expectedHooks} hooks, combat HUD, scoped damage, melodies, music option, death/revive/victory, scoped card/retrieval sounds");
var creatureType = game.GetType("MegaCrit.Sts2.Core.Entities.Creatures.Creature", true)!;
var resultType = game.GetType("MegaCrit.Sts2.Core.Entities.Creatures.DamageResult", true)!;
var propsType = game.GetType("MegaCrit.Sts2.Core.ValueProps.ValueProp", true)!;
var receiver = RuntimeHelpers.GetUninitializedObject(creatureType);
var dealer = RuntimeHelpers.GetUninitializedObject(creatureType);
var move = Enum.Parse(propsType, "Move");
var result = Activator.CreateInstance(resultType, [receiver, move])!;
resultType.GetProperty("WasFullyBlocked")!.SetValue(result, true);
resultType.GetProperty("BlockedDamage")!.SetValue(result, 5);
var shouldBlock = mod.GetType("Hcxmmx.MikuSkin.CombatVfx", true)!.GetMethod("ShouldBlock", All)!;
bool Blocks(object? attacker, object props) => (bool)shouldBlock.Invoke(null, [result, attacker, props])!;
if (!Blocks(dealer, move) || Blocks(receiver, move) || Blocks(null, move))
    throw new Exception("Full-block/dealer classification failed.");
resultType.GetProperty("UnblockedDamage")!.SetValue(result, 1);
if (Blocks(dealer, move)) throw new Exception("HP loss must use hurt animation.");
resultType.GetProperty("UnblockedDamage")!.SetValue(result, 0);
foreach (var flag in new[] { "Unblockable", "SkipHurtAnim" })
{
    var combined = Enum.ToObject(propsType, Convert.ToInt64(move) | Convert.ToInt64(Enum.Parse(propsType, flag)));
    if (Blocks(dealer, combined)) throw new Exception("Unexpected block animation for " + flag);
}
Console.WriteLine("MIKU_DEFENSE_QA PASS full block, partial block, self damage, missing dealer, hurt exclusions");

var endingType = mod.GetType("Hcxmmx.MikuSkin.ArchitectEnding", true)!;
var beginQaMethod = endingType.GetMethod("BeginTestSessionForQa", All)!;
var isSessionActiveMethod = endingType.GetMethod("IsSessionActive", All)!;
var suppressMusicMethod = endingType.GetMethod("ShouldSuppressVanillaMusic", All)!;
var suppressAmbienceMethod = endingType.GetMethod("ShouldSuppressRoomAmbience", All)!;
var fadeOutMethod = endingType.GetMethod("FadeOutAndStop", All)!;

_ = beginQaMethod.Invoke(null, [false])!;
if ((bool)suppressMusicMethod.Invoke(null, ["event:/temp/sfx/game_over"])!
    || (bool)suppressAmbienceMethod.Invoke(null, null)!)
    throw new Exception("Vanilla audio should not be suppressed when ending BGM failed to start.");

int qaSessionId = (int)beginQaMethod.Invoke(null, [true])!;
if (!(bool)isSessionActiveMethod.Invoke(null, [qaSessionId])!
    || !(bool)suppressMusicMethod.Invoke(null, ["event:/temp/sfx/game_over"])!
    || !(bool)suppressAmbienceMethod.Invoke(null, null)!)
    throw new Exception("Active ending session should suppress vanilla game_over music and room ambience.");

fadeOutMethod.Invoke(null, [0.5f]);
if ((bool)isSessionActiveMethod.Invoke(null, [qaSessionId])!
    || (bool)suppressMusicMethod.Invoke(null, ["event:/temp/sfx/game_over"])!
    || (bool)suppressAmbienceMethod.Invoke(null, null)!)
    throw new Exception("FadeOutAndStop must cancel active ending session and restore vanilla audio gating.");

(string OpName, object? Operand, IReadOnlyList<System.Reflection.Emit.Label> Labels)[] ReadInstructions(MethodBase method)
{
    var vals = instructionsMethod.GetParameters().Select(parameter => parameter.ParameterType == typeof(MethodBase)
        ? (object)method : parameter.ParameterType == typeof(int) ? int.MaxValue : null).ToArray();
    var insts = (System.Collections.IEnumerable)instructionsMethod.Invoke(null, vals)!;
    return insts.Cast<object>().Select(instruction =>
    {
        var type = instruction.GetType();
        var opObj = type.GetField("opcode")!.GetValue(instruction);
        string opName = (opObj is System.Reflection.Emit.OpCode op ? op.Name : opObj?.ToString()) ?? string.Empty;
        var operand = type.GetField("operand")!.GetValue(instruction);
        var labels = type.GetField("labels")!.GetValue(instruction) as IEnumerable<System.Reflection.Emit.Label>
            ?? Array.Empty<System.Reflection.Emit.Label>();
        return (OpName: opName, Operand: operand, Labels: (IReadOnlyList<System.Reflection.Emit.Label>)labels.ToArray());
    }).ToArray();
}

Dictionary<System.Reflection.Emit.Label, int> BuildLabelMap((string OpName, object? Operand, IReadOnlyList<System.Reflection.Emit.Label> Labels)[] insts)
{
    var map = new Dictionary<System.Reflection.Emit.Label, int>();
    for (int i = 0; i < insts.Length; i++)
        foreach (var label in insts[i].Labels)
            map[label] = i;
    return map;
}

bool IsPureExitTail((string OpName, object? Operand, IReadOnlyList<System.Reflection.Emit.Label> Labels)[] insts, int startIdx)
{
    if (startIdx < 0 || startIdx >= insts.Length)
        return false;
    int retIdx = Array.FindIndex(insts, startIdx, item => item.OpName == "ret");
    if (retIdx < 0)
        return false;
    for (int i = startIdx; i <= retIdx; i++)
    {
        if (insts[i].Operand is MethodInfo m && m.Name is "Wait" or "TriggerAnim" or "BeginTeleportBloom" or "StopNativeRoomMusic")
            return false;
    }
    return true;
}

void AssertTrueGuardsAction((string OpName, object? Operand, IReadOnlyList<System.Reflection.Emit.Label> Labels)[] insts, int checkIdx, int actionIdx, string desc)
{
    var map = BuildLabelMap(insts);
    int brIdx = checkIdx + 1;
    if (brIdx >= actionIdx)
        throw new Exception($"{desc}: expected branch immediately after check.");
    var (opName, operand, _) = insts[brIdx];
    if (operand is not System.Reflection.Emit.Label targetLabel || !map.TryGetValue(targetLabel, out int targetIdx))
        throw new Exception($"{desc}: check branch must target a valid label (found {opName}).");
    if (opName.StartsWith("brfalse", StringComparison.Ordinal))
    {
        if (targetIdx <= actionIdx || !IsPureExitTail(insts, targetIdx))
            throw new Exception($"{desc}: brfalse must jump to a pure exit tail past guarded action ({targetIdx} <= {actionIdx}).");
        return;
    }
    if (opName.StartsWith("brtrue", StringComparison.Ordinal))
    {
        if (targetIdx <= brIdx + 1 || targetIdx > actionIdx)
            throw new Exception($"{desc}: brtrue must land before guarded action.");
        for (int i = brIdx + 1; i < targetIdx; i++)
        {
            if (insts[i].Operand is MethodInfo m && m.Name is "Wait" or "TriggerAnim" or "BeginTeleportBloom" or "StopNativeRoomMusic")
                throw new Exception($"{desc}: false path must not invoke {m.Name}.");
        }
        var exitInst = insts[targetIdx - 1];
        bool exitsCleanly = exitInst.OpName == "ret" ||
            ((exitInst.OpName is "leave" or "leave.s" or "br" or "br.s") &&
             exitInst.Operand is System.Reflection.Emit.Label leaveLbl &&
             map.TryGetValue(leaveLbl, out int leaveTarget) &&
             leaveTarget > actionIdx &&
             IsPureExitTail(insts, leaveTarget));
        if (!exitsCleanly)
            throw new Exception($"{desc}: brtrue false-path must exit directly to a pure exit tail.");
        return;
    }
    throw new Exception($"{desc}: expected brfalse/brtrue after check, found {opName}.");
}

void AssertInsideTreeExitsFalse(MethodBase method, bool requireQueueFree, bool requireReturnFalse, string desc)
{
    var insts = ReadInstructions(method);
    var map = BuildLabelMap(insts);
    int idx = Array.FindIndex(insts, item => (item.Operand as MethodInfo)?.Name == "IsInsideTree");
    if (idx < 0 || idx + 1 >= insts.Length)
        throw new Exception($"{desc}: missing IsInsideTree check.");
    var (opName, operand, _) = insts[idx + 1];
    if (operand is not System.Reflection.Emit.Label targetLabel || !map.TryGetValue(targetLabel, out int targetIdx))
        throw new Exception($"{desc}: IsInsideTree must branch to a valid label.");
    int failStart, failEnd;
    if (opName.StartsWith("brtrue", StringComparison.Ordinal))
    {
        if (targetIdx <= idx + 1)
            throw new Exception($"{desc}: brtrue must branch forward past failure block.");
        failStart = idx + 2;
        failEnd = targetIdx;
    }
    else if (opName.StartsWith("brfalse", StringComparison.Ordinal))
    {
        int retIdx = Array.FindIndex(insts, targetIdx, item => item.OpName == "ret");
        if (retIdx < 0)
            throw new Exception($"{desc}: brfalse target must return.");
        failStart = targetIdx;
        failEnd = retIdx + 1;
    }
    else
    {
        throw new Exception($"{desc}: expected brtrue/brfalse after IsInsideTree, found {opName}.");
    }
    var failSlice = Enumerable.Range(failStart, failEnd - failStart).Select(i => insts[i]).ToArray();
    if (failSlice.Length < 2 || failSlice[^1].OpName != "ret")
        throw new Exception($"{desc}: false branch must end directly in ret.");
    if (failSlice.Any(item => item.OpName.StartsWith("br", StringComparison.Ordinal)))
        throw new Exception($"{desc}: false branch must be straight-line without internal branches.");
    if (requireQueueFree && (!failSlice.Any(item => (item.Operand as MethodInfo)?.Name == "QueueFree") || failSlice[^2].OpName != "ldnull"))
        throw new Exception($"{desc}: false branch must QueueFree detached node and return null.");
    if (requireReturnFalse && failSlice[^2].OpName != "ldc.i4.0")
        throw new Exception($"{desc}: false branch must return false.");
}

var enterInsts = ReadInstructions(endingType.GetMethod("OnEnterArchitectRoom", All)!);
int startIdx = Array.FindIndex(enterInsts, item => (item.Operand as MethodInfo) is { } m && m.DeclaringType == endingType && m.Name == "StartEndingBgm");
int stopIdx = Array.FindIndex(enterInsts, item => (item.Operand as MethodInfo) is { } m && m.DeclaringType == endingType && m.Name == "StopNativeRoomMusic");
if (startIdx < 0 || stopIdx <= startIdx)
    throw new Exception("OnEnterArchitectRoom must call StartEndingBgm before StopNativeRoomMusic.");
AssertTrueGuardsAction(enterInsts, startIdx, stopIdx, "OnEnterArchitectRoom");

var teleportMoveNext = endingType.GetMethod("PlayArchitectTeleportAsync", All)!
    .GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType.GetMethod("MoveNext", All)!;
var tpInsts = ReadInstructions(teleportMoveNext);
int tpWaitIdx = Array.FindLastIndex(tpInsts, item => (item.Operand as MethodInfo)?.Name == "Wait");
int tpTriggerIdx = Array.FindIndex(tpInsts, item => (item.Operand as MethodInfo)?.Name == "TriggerAnim");
int tpFirstWait = Array.FindIndex(tpInsts, item => (item.Operand as MethodInfo)?.Name == "Wait");
int tpBloomIdx = Array.FindIndex(tpInsts, item => (item.Operand as MethodInfo) is { } m && m.DeclaringType == endingType && m.Name == "BeginTeleportBloom");
int tpGuard1 = tpTriggerIdx >= 0 && tpFirstWait > tpTriggerIdx
    ? Array.FindIndex(tpInsts, tpTriggerIdx + 1, tpFirstWait - tpTriggerIdx - 1, item => (item.Operand as MethodInfo) is { } m && m.DeclaringType == endingType && m.Name == "IsSessionValid")
    : -1;
int tpGuard2 = tpFirstWait >= 0 && tpBloomIdx > tpFirstWait
    ? Array.FindIndex(tpInsts, tpFirstWait + 1, tpBloomIdx - tpFirstWait - 1, item => (item.Operand as MethodInfo) is { } m && m.DeclaringType == endingType && m.Name == "IsSessionValid")
    : -1;
if (tpFirstWait < 0 || tpBloomIdx <= tpFirstWait || tpGuard1 < 0 || tpGuard2 < 0 || tpWaitIdx <= tpBloomIdx)
    throw new Exception("PlayArchitectTeleportAsync must verify IsSessionValid after TriggerAnim and after 1.55s Wait before BeginTeleportBloom.");
AssertTrueGuardsAction(tpInsts, tpGuard1, tpFirstWait, "PlayArchitectTeleportAsync(post-TriggerAnim)");
AssertTrueGuardsAction(tpInsts, tpGuard2, tpBloomIdx, "PlayArchitectTeleportAsync(post-Wait)");

var singMoveNext = endingType.GetMethod("PlayMikuSingAttackAsync", All)!
    .GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType.GetMethod("MoveNext", All)!;
var singInsts = ReadInstructions(singMoveNext);
int singWaitIdx = Array.FindIndex(singInsts, item => (item.Operand as MethodInfo)?.Name == "Wait");
int singHitIdx = Array.FindIndex(singInsts, singWaitIdx + 1, item => (item.Operand as MethodInfo)?.Name == "TriggerAnim");
int singGuardIdx = singWaitIdx >= 0 && singHitIdx > singWaitIdx
    ? Array.FindIndex(singInsts, singWaitIdx + 1, singHitIdx - singWaitIdx - 1, item => (item.Operand as MethodInfo) is { } m && m.DeclaringType == endingType && m.Name == "IsSessionValid")
    : -1;
if (singWaitIdx < 0 || singHitIdx <= singWaitIdx || singGuardIdx < 0)
    throw new Exception("PlayMikuSingAttackAsync must verify IsSessionValid after Wait before TriggerAnim.");
AssertTrueGuardsAction(singInsts, singGuardIdx, singHitIdx, "PlayMikuSingAttackAsync");

AssertInsideTreeExitsFalse(endingType.GetMethod("StartEndingBgm", All)!, requireQueueFree: false, requireReturnFalse: true, "StartEndingBgm");
AssertInsideTreeExitsFalse(endingType.GetMethod("EnsureBgmNode", All)!, requireQueueFree: true, requireReturnFalse: false, "EnsureBgmNode");

Console.WriteLine("MIKU_ENDING_QA PASS session_cancel, bgm_fallback_suppression, il_branch_polarity_and_targets");
Console.WriteLine("GAME " + game.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion);
