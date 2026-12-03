extends Control

signal state_changed

const MANIFEST_PATH := "res://Miku_Hcxmmx/Assets/CombatHud/combat_hud.json"
const BADGE_SHADER := preload("res://Miku_Hcxmmx/Runtime/CombatHudBadge.gdshader")
const LEEK_GHOST_SHADER := preload("res://Miku_Hcxmmx/Runtime/CombatHudLeekGhost.gdshader")
const PROJECTOR := preload("res://Miku_Hcxmmx/Runtime/CombatHudProjector.gd")

const MELODY_KEYS := ["wah", "cho", "ki"]
const MELODY_DIRS := {
	"wah": "res://Miku_Hcxmmx/Assets/CombatHud/Melodies/Wah",
	"cho": "res://Miku_Hcxmmx/Assets/CombatHud/Melodies/Cho",
	"ki": "res://Miku_Hcxmmx/Assets/CombatHud/Melodies/Ki",
}

# Positions inside the 89x240 base rect matching vanilla NFoolCombatUi.
const BOW_POS := Vector2(23.0, -465.0)
const BOW_SIZE := Vector2(89.0, 240.0)
const VANILLA_SLOTS := [
	Vector2(14.0, 65.0),
	Vector2(26.0, 86.0),
	Vector2(41.0, 120.0),
	Vector2(26.0, 155.0),
	Vector2(14.0, 173.0),
]
const FIXED_SLOTS := {
	"wah": Vector2(40.0, 36.0),
	"cho": Vector2(46.0, 120.0),
	"ki": Vector2(40.0, 204.0),
}
const PROJECTOR_FIXED_SLOTS := {
	"wah": Vector2(44.5, 56.0),
	"cho": Vector2(44.5, 120.0),
	"ki": Vector2(44.5, 184.0),
}
const PROJECTOR_DYNAMIC_1 := [Vector2(44.5, 120.0)]
const PROJECTOR_DYNAMIC_2 := [Vector2(44.5, 84.0), Vector2(44.5, 156.0)]
const PROJECTOR_DYNAMIC_3 := [Vector2(44.5, 56.0), Vector2(44.5, 120.0), Vector2(44.5, 184.0)]

enum BaseStyle {
	HOLO_PROJECTOR = 0,
	TEXTURE = 1,
	NONE = 2,
}

enum IdleMotion {
	VERTICAL_FLOAT = 0,
	RHYTHM_SWAY = 1,
	STILL_HOLO = 2,
	VANILLA_WOBBLE = 3,
}


var fixed_slots := false:
	set(value):
		if fixed_slots == value:
			return
		fixed_slots = value
		_layout_melodies(true)

var show_standby_rings := false:
	set(value):
		show_standby_rings = value
		_refresh_standby_uniforms()

var avatar_size := 70.0:
	set(value):
		avatar_size = clampf(value, 40.0, 140.0)
		_refresh_melody_sizes()

var popout_ratio := 1.20:
	set(value):
		popout_ratio = clampf(value, 0.95, 1.6)
		_refresh_melody_sizes()

var glow_strength := 1.0:
	set(value):
		glow_strength = clampf(value, 0.1, 2.5)
		_refresh_standby_uniforms()
		_refresh_curtain_uniforms()

var leek_width := 40.0:
	set(value):
		leek_width = clampf(value, 20.0, 64.0)
		_refresh_arrow_sizes()

var base_style: int = BaseStyle.HOLO_PROJECTOR:
	set(value):
		if base_style == value:
			return
		base_style = value
		_refresh_base_style()
		_layout_melodies(false)

var idle_motion: int = IdleMotion.RHYTHM_SWAY:
	set(value):
		idle_motion = value
		_reset_idle_transforms()

var _manifest: Dictionary = {}
var _pools: Dictionary = {}
var _bags: Dictionary = {}
var _last_drawn_id: Dictionary = {}
var _leek_texture: Texture2D
var _rng := RandomNumberGenerator.new()

var _base_anchor: Control
var _projector: PROJECTOR
var _base_texture_rect: TextureRect
var _symbol_container: Control
var _arrow_container: HBoxContainer

var _melody_slots: Dictionary = {}
var _arrows: Array[Dictionary] = []
var _clock := 0.0


func _ready() -> void:
	_rng.randomize()
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	_load_manifest()
	_build_tree()
	_refresh_base_style()
	_layout_melodies(false)
	set_arrow_count(1)


func _load_manifest() -> void:
	_pools = {"wah": [], "cho": [], "ki": []}
	_bags = {"wah": [], "cho": [], "ki": []}
	_last_drawn_id = {"wah": "", "cho": "", "ki": ""}

	if FileAccess.file_exists(MANIFEST_PATH):
		var parsed = JSON.parse_string(FileAccess.get_file_as_string(MANIFEST_PATH))
		if parsed is Dictionary:
			_manifest = parsed
	var leek_path: String = _manifest.get("leek_texture", "res://Miku_Hcxmmx/Assets/CombatHud/leek_arrow.png")
	if ResourceLoader.exists(leek_path):
		_leek_texture = load(leek_path)

	var fallback: Dictionary = _manifest.get("fallback_colors", {})
	var configured: Dictionary = _manifest.get("melodies", {})
	for key: String in MELODY_KEYS:
		var seen_paths := {}
		var items: Array = []
		for raw in configured.get(key, []):
			if not (raw is Dictionary):
				continue
			var tex_path := str(raw.get("texture", ""))
			if tex_path.is_empty() or not ResourceLoader.exists(tex_path):
				continue
			var tex: Texture2D = load(tex_path)
			if tex == null:
				continue
			seen_paths[tex_path] = true
			items.append({
				"id": str(raw.get("id", tex_path.get_file().get_basename())),
				"name": str(raw.get("name", tex_path.get_file().get_basename())),
				"texture": tex,
				"texture_path": tex_path,
				"color": Color(str(raw.get("color", fallback.get(key, "#39C5BB")))),
				"color_hex": str(raw.get("color", fallback.get(key, "#39C5BB"))),
			})
		# Also scan directory so newly dropped PNGs work automatically without editing JSON.
		var dir_path: String = MELODY_DIRS.get(key, "")
		if DirAccess.open(dir_path) != null:
			var files := ResourceLoader.list_directory(dir_path)
			files.sort()
			for fname in files:
				if fname.get_extension().to_lower() != "png":
					continue
				var fpath := dir_path.path_join(fname)
				if seen_paths.has(fpath) or not ResourceLoader.exists(fpath):
					continue
				var tex: Texture2D = load(fpath)
				if tex == null:
					continue
				var hex := str(fallback.get(key, "#39C5BB"))
				items.append({
					"id": fname.get_basename(),
					"name": fname.get_basename(),
					"texture": tex,
					"texture_path": fpath,
					"color": Color(hex),
					"color_hex": hex,
				})
		_pools[key] = items
		_refill_bag(key)


func _build_tree() -> void:
	_base_anchor = Control.new()
	_base_anchor.position = BOW_POS
	_base_anchor.size = BOW_SIZE
	_base_anchor.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(_base_anchor)

	_projector = PROJECTOR.new()
	_base_anchor.add_child(_projector)

	_base_texture_rect = TextureRect.new()
	_base_texture_rect.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_base_texture_rect.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	_base_texture_rect.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	_base_texture_rect.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_base_anchor.add_child(_base_texture_rect)

	_symbol_container = Control.new()
	_symbol_container.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_symbol_container.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_base_anchor.add_child(_symbol_container)

	for i in MELODY_KEYS.size():
		var key: String = MELODY_KEYS[i]
		var slot := _create_melody_slot(key, i)
		_symbol_container.add_child(slot.root)
		_melody_slots[key] = slot

	_arrow_container = HBoxContainer.new()
	_arrow_container.position = Vector2(117.0, -458.0)
	_arrow_container.size = Vector2(280.0, 196.0)
	_arrow_container.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_arrow_container.add_theme_constant_override("separation", 2)
	add_child(_arrow_container)


func _create_melody_slot(key: String, idx: int) -> Dictionary:
	var root := Control.new()
	root.name = "MelodySlot_" + key
	root.mouse_filter = Control.MOUSE_FILTER_IGNORE
	root.position = FIXED_SLOTS[key]

	var wobble := Control.new()
	wobble.mouse_filter = Control.MOUSE_FILTER_IGNORE
	root.add_child(wobble)

	var mat := ShaderMaterial.new()
	mat.shader = BADGE_SHADER
	mat.set_shader_parameter("theme_color", Color(str(_manifest.get("fallback_colors", {}).get(key, "#39C5BB"))))
	mat.set_shader_parameter("active_amount", 0.0)
	mat.set_shader_parameter("glow_strength", glow_strength)
	mat.set_shader_parameter("pulse", 0.0)
	mat.set_shader_parameter("standby_alpha", 0.55 if show_standby_rings else 0.0)

	var badge := ColorRect.new()
	badge.material = mat
	badge.color = Color.WHITE
	badge.mouse_filter = Control.MOUSE_FILTER_IGNORE
	wobble.add_child(badge)

	var avatar := TextureRect.new()
	avatar.material = null
	avatar.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	avatar.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	avatar.mouse_filter = Control.MOUSE_FILTER_IGNORE
	avatar.modulate = Color(1, 1, 1, 0)
	avatar.visible = false
	wobble.add_child(avatar)

	var slot := {
		"key": key,
		"root": root,
		"wobble": wobble,
		"badge": badge,
		"mat": mat,
		"avatar": avatar,
		"active": false,
		"entry": {},
		"phase": _rng.randf_range(0.0, TAU) + float(idx) * 1.1,
		"base_avatar_pos": Vector2.ZERO,
		"spawn_tween": null,
		"exit_tween": null,
		"move_tween": null,
	}
	_apply_slot_geometry(slot)
	return slot


func _apply_slot_geometry(slot: Dictionary) -> void:
	var av := avatar_size
	var ring_diam := av / popout_ratio
	var badge_size := ring_diam / 0.62

	var badge: ColorRect = slot.badge
	badge.size = Vector2(badge_size, badge_size)
	badge.pivot_offset = Vector2(badge_size * 0.5, badge_size * 0.5)
	badge.position = Vector2(-badge_size * 0.5, -badge_size * 0.5)

	var avatar: TextureRect = slot.avatar
	avatar.size = Vector2(av, av)
	avatar.pivot_offset = Vector2(av * 0.5, av * 0.5)
	# Slight upward bias (-2px) lets top ahoge/twintails break out gracefully while balancing lower chin/scarf.
	var base_pos := Vector2(-av * 0.5, -av * 0.5 - 2.0)
	avatar.position = base_pos
	slot["base_avatar_pos"] = base_pos


func _refresh_melody_sizes() -> void:
	for key: String in MELODY_KEYS:
		if _melody_slots.has(key):
			_apply_slot_geometry(_melody_slots[key])


func _refresh_standby_uniforms() -> void:
	for key: String in MELODY_KEYS:
		if not _melody_slots.has(key):
			continue
		var slot: Dictionary = _melody_slots[key]
		var mat: ShaderMaterial = slot.mat
		mat.set_shader_parameter("glow_strength", glow_strength)
		mat.set_shader_parameter("standby_alpha", 0.55 if (show_standby_rings and fixed_slots) else 0.0)


func _refresh_base_style() -> void:
	if _base_texture_rect != null:
		_base_texture_rect.visible = (base_style == BaseStyle.TEXTURE and _base_texture_rect.texture != null)
	if _projector != null:
		_projector.visible = (base_style == BaseStyle.HOLO_PROJECTOR)


func _refresh_curtain_uniforms() -> void:
	if _projector == null:
		return
	var fallback := Color("39C5BB")
	var tint_top := fallback
	var tint_mid := fallback
	var tint_bot := fallback
	var active_top := 0.0
	var active_mid := 0.0
	var active_bot := 0.0

	for key: String in MELODY_KEYS:
		var slot: Dictionary = _melody_slots.get(key, {})
		if slot.is_empty() or not slot.get("active", false):
			continue
		var c: Color = slot.entry.get("color", fallback)
		var y: float = slot.get("target_y", slot.root.position.y)
		if y < 90.0:
			tint_top = c
			active_top = 1.0
		elif y <= 150.0:
			tint_mid = c
			active_mid = 1.0
		else:
			tint_bot = c
			active_bot = 1.0

	# For 2 active slots (top & bot), keep mid faintly blended so beam transitions smoothly.
	if active_top > 0.5 and active_bot > 0.5 and active_mid < 0.5:
		tint_mid = tint_top.lerp(tint_bot, 0.5)
		active_mid = 0.35

	_projector.set_zone_tints(tint_top, active_top, tint_mid, active_mid, tint_bot, active_bot)
	_projector.set_glow_strength(glow_strength)


func _reset_idle_transforms() -> void:
	for key: String in MELODY_KEYS:
		var slot: Dictionary = _melody_slots.get(key, {})
		if slot.is_empty():
			continue
		slot.wobble.position = Vector2.ZERO
		var avatar: TextureRect = slot.avatar
		avatar.rotation = 0.0
		var st = slot.get("spawn_tween", null)
		if not (st is Tween and st.is_running()):
			avatar.scale = Vector2.ONE


func set_base_texture(tex: Texture2D) -> void:
	if _base_texture_rect == null:
		return
	_base_texture_rect.texture = tex
	_refresh_base_style()


func _process(delta: float) -> void:
	_clock += delta
	for key: String in MELODY_KEYS:
		var slot: Dictionary = _melody_slots.get(key, {})
		if slot.is_empty():
			continue
		var wobble: Control = slot.wobble
		var avatar: TextureRect = slot.avatar
		var st = slot.get("spawn_tween", null)
		var spawning: bool = st is Tween and st.is_running()
		var et = slot.get("exit_tween", null)
		if et is Tween and et.is_running():
			continue

		if not slot.active:
			wobble.position = Vector2.ZERO
			avatar.rotation = 0.0
			if not spawning:
				avatar.scale = Vector2.ONE
			continue

		if spawning:
			continue

		var t := _clock + float(slot.phase)
		var base_pos: Vector2 = slot.get("base_avatar_pos", avatar.position)
		avatar.position = base_pos
		match idle_motion:
			IdleMotion.VERTICAL_FLOAT:
				wobble.position = Vector2(0.0, sin(t * 1.5) * 3.5)
				avatar.rotation = 0.0
				avatar.scale = Vector2.ONE
			IdleMotion.RHYTHM_SWAY:
				wobble.position = Vector2.ZERO
				avatar.rotation = deg_to_rad(sin(t * 2.1) * 4.2)
				avatar.scale = Vector2.ONE * (1.0 + 0.025 * sin(t * 4.2))
			IdleMotion.STILL_HOLO:
				wobble.position = Vector2.ZERO
				avatar.rotation = 0.0
				avatar.scale = Vector2.ONE
			IdleMotion.VANILLA_WOBBLE:
				wobble.position = Vector2(sin(t) * 2.0, sin(t * 0.7 + 1.3) * 2.0)
				avatar.rotation = 0.0
				avatar.scale = Vector2.ONE


func _refill_bag(key: String) -> void:
	var pool: Array = _pools.get(key, [])
	var bag: Array = []
	for i in pool.size():
		bag.append(i)
	bag.shuffle()
	# Prevent back-to-back identical character across bag boundary when pool size >= 2.
	if bag.size() >= 2 and not str(_last_drawn_id.get(key, "")).is_empty():
		var first_entry: Dictionary = pool[bag[0]]
		if str(first_entry.get("id", "")) == str(_last_drawn_id[key]):
			var swap_idx := _rng.randi_range(1, bag.size() - 1)
			var tmp = bag[0]
			bag[0] = bag[swap_idx]
			bag[swap_idx] = tmp
	_bags[key] = bag


func _draw_next_entry(key: String) -> Dictionary:
	var pool: Array = _pools.get(key, [])
	if pool.is_empty():
		return {}
	var bag: Array = _bags.get(key, [])
	if bag.is_empty():
		_refill_bag(key)
		bag = _bags[key]
	var pick: int = bag.pop_front()
	var entry: Dictionary = pool[pick]
	_last_drawn_id[key] = str(entry.get("id", ""))
	return entry


func trigger_melody(key: String, force_reroll := true) -> Dictionary:
	if not _melody_slots.has(key):
		return {}
	var slot: Dictionary = _melody_slots[key]
	if slot.active and not force_reroll:
		return slot.entry

	var entry := _draw_next_entry(key)
	if entry.is_empty():
		return {}

	var was_active: bool = slot.active
	slot.active = true
	slot.entry = entry

	var avatar: TextureRect = slot.avatar
	avatar.texture = entry.texture
	avatar.visible = true

	var mat: ShaderMaterial = slot.mat
	mat.set_shader_parameter("theme_color", entry.color)
	mat.set_shader_parameter("glow_strength", glow_strength)
	mat.set_shader_parameter("standby_alpha", 0.55 if (show_standby_rings and fixed_slots) else 0.0)

	var prev_exit = slot.get("exit_tween", null)
	if prev_exit is Tween:
		prev_exit.kill()
	var prev_tween = slot.spawn_tween
	if prev_tween is Tween:
		prev_tween.kill()

	var badge: ColorRect = slot.badge
	var base_pos: Vector2 = slot.get("base_avatar_pos", avatar.position)
	var tween := create_tween().set_parallel(true)
	slot.spawn_tween = tween

	badge.scale = Vector2.ONE * (0.85 if was_active else 0.58)
	avatar.rotation = 0.0
	avatar.position = base_pos + (Vector2(0.0, 5.0) if was_active else Vector2(0.0, 10.0))
	avatar.scale = Vector2.ONE * (0.82 if was_active else 0.65)
	avatar.modulate = Color(1.16, 1.16, 1.16, 0.35 if was_active else 0.0)
	tween.tween_property(avatar, "position", base_pos, 0.36).set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	tween.tween_property(avatar, "scale", Vector2.ONE, 0.36).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	tween.tween_property(avatar, "modulate", Color.WHITE, 0.32).set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	tween.tween_property(badge, "scale", Vector2.ONE, 0.35).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	tween.tween_method(func(v: float): mat.set_shader_parameter("active_amount", v), 0.35 if was_active else 0.0, 1.0, 0.32).set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	tween.tween_method(func(v: float): mat.set_shader_parameter("pulse", v), 1.0, 0.0, 0.52).set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_OUT)

	_layout_melodies(not was_active)
	state_changed.emit()
	return entry


func _start_exit_tween(slot: Dictionary) -> void:
	var prev_spawn = slot.get("spawn_tween", null)
	if prev_spawn is Tween:
		prev_spawn.kill()
	var prev_exit = slot.get("exit_tween", null)
	if prev_exit is Tween:
		prev_exit.kill()
	var avatar: TextureRect = slot.avatar
	var badge: ColorRect = slot.badge
	var mat: ShaderMaterial = slot.mat
	var base_pos: Vector2 = slot.get("base_avatar_pos", avatar.position)
	var et := create_tween().set_parallel(true)
	slot.exit_tween = et
	et.tween_property(avatar, "position:y", base_pos.y - 10.0, 0.28).set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_OUT)
	et.tween_property(avatar, "scale", Vector2.ONE * 0.72, 0.28).set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_IN)
	et.tween_property(avatar, "modulate:a", 0.0, 0.26).set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_OUT)
	et.tween_property(badge, "scale", Vector2.ONE * 1.18, 0.32).set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_OUT)
	var cur_active := float(mat.get_shader_parameter("active_amount"))
	et.tween_method(func(v: float): mat.set_shader_parameter("active_amount", v), cur_active, 0.0, 0.32).set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_OUT)
	et.tween_method(func(v: float): mat.set_shader_parameter("pulse", v), 0.35, 0.0, 0.28).set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_OUT)
	et.chain().tween_callback(func():
		if not slot.active:
			avatar.visible = false
			avatar.position = base_pos
			avatar.scale = Vector2.ONE
			avatar.rotation = 0.0
			badge.scale = Vector2.ONE
			if not fixed_slots:
				slot.root.visible = false)


func clear_melody(key: String) -> void:
	if not _melody_slots.has(key):
		return
	var slot: Dictionary = _melody_slots[key]
	if not slot.active:
		return
	slot.active = false
	slot.entry = {}
	_start_exit_tween(slot)
	_layout_melodies(true)
	state_changed.emit()


func clear_all_melodies() -> void:
	var any_active := false
	for key: String in MELODY_KEYS:
		var slot: Dictionary = _melody_slots.get(key, {})
		if slot.is_empty() or not slot.active:
			continue
		any_active = true
		slot.active = false
		slot.entry = {}
		_start_exit_tween(slot)
	_layout_melodies(false)
	if any_active:
		state_changed.emit()


func trigger_all_melodies(force_reroll := true) -> void:
	for key: String in MELODY_KEYS:
		trigger_melody(key, force_reroll)


func _layout_melodies(animate: bool) -> void:
	_refresh_standby_uniforms()
	var use_bow_curve := (base_style == BaseStyle.TEXTURE)
	if fixed_slots:
		var fixed_map := FIXED_SLOTS if use_bow_curve else PROJECTOR_FIXED_SLOTS
		for key: String in MELODY_KEYS:
			if not _melody_slots.has(key):
				continue
			var slot: Dictionary = _melody_slots[key]
			slot.root.visible = true
			var target: Vector2 = fixed_map[key]
			slot["target_y"] = target.y
			_move_slot(slot, target, animate)
		_refresh_curtain_uniforms()
		return

	var active_slots: Array[Dictionary] = []
	for key: String in MELODY_KEYS:
		var slot: Dictionary = _melody_slots[key]
		if slot.active:
			slot.root.visible = true
			active_slots.append(slot)
		else:
			var et = slot.get("exit_tween", null)
			slot.root.visible = (et is Tween and et.is_running())

	var targets: Array[Vector2] = []
	if use_bow_curve:
		match active_slots.size():
			1:
				targets = [VANILLA_SLOTS[2]]
			2:
				targets = [VANILLA_SLOTS[1], VANILLA_SLOTS[3]]
			3:
				targets = [VANILLA_SLOTS[0], VANILLA_SLOTS[2], VANILLA_SLOTS[4]]
	else:
		match active_slots.size():
			1:
				targets.assign(PROJECTOR_DYNAMIC_1)
			2:
				targets.assign(PROJECTOR_DYNAMIC_2)
			3:
				targets.assign(PROJECTOR_DYNAMIC_3)

	for i in active_slots.size():
		var target: Vector2 = targets[i]
		active_slots[i]["target_y"] = target.y
		_move_slot(active_slots[i], target, animate and active_slots.size() > 1)
	_refresh_curtain_uniforms()


func _move_slot(slot: Dictionary, target_pos: Vector2, animate: bool) -> void:
	var prev = slot.move_tween
	if prev is Tween:
		prev.kill()
	var root: Control = slot.root
	if not animate:
		root.position = target_pos
		return
	var tween := create_tween()
	slot.move_tween = tween
	tween.tween_property(root, "position", target_pos, 0.42).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)


func set_arrow_count(count: int) -> void:
	count = clampi(count, 0, 8)
	while _arrows.size() < count:
		add_arrow()
	while _arrows.size() > count:
		remove_arrow()


func add_arrow() -> void:
	if _arrows.size() >= 8:
		return
	var idx := _arrows.size()
	var holder := Control.new()
	holder.custom_minimum_size = Vector2(leek_width, 196.0)
	holder.size = Vector2(leek_width, 196.0)
	holder.mouse_filter = Control.MOUSE_FILTER_IGNORE
	holder.modulate = Color(1, 1, 1, 0)

	var ghost := TextureRect.new()
	ghost.texture = _leek_texture
	ghost.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	ghost.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	ghost.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var ghost_mat := ShaderMaterial.new()
	ghost_mat.shader = LEEK_GHOST_SHADER
	ghost.material = ghost_mat

	var visual := TextureRect.new()
	visual.texture = _leek_texture
	visual.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	visual.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	visual.mouse_filter = Control.MOUSE_FILTER_IGNORE

	var flip := (idx % 2 == 1)
	var base_y := -8.0 if flip else 0.0
	for tex_node: TextureRect in [ghost, visual]:
		tex_node.size = Vector2(leek_width, 196.0)
		tex_node.pivot_offset = Vector2(leek_width * 0.5, 98.0)
		tex_node.flip_v = flip
		tex_node.position = Vector2(0.0, base_y)

	holder.add_child(ghost)
	holder.add_child(visual)
	_arrow_container.add_child(holder)

	var create_tween := create_tween().set_parallel(true)
	create_tween.tween_property(holder, "modulate:a", 1.0, 0.25)
	create_tween.tween_property(visual, "position:y", base_y, 0.25).from(base_y + ( -16.0 if flip else 16.0 )).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	create_tween.tween_property(ghost, "position:y", base_y, 0.25).from(base_y + ( -16.0 if flip else 16.0 )).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)

	_arrows.append({
		"holder": holder,
		"ghost": ghost,
		"visual": visual,
		"available": true,
		"flip": flip,
		"base_y": base_y,
		"create_tween": create_tween,
		"shoot_tween": null,
	})
	state_changed.emit()


func remove_arrow() -> void:
	if _arrows.is_empty():
		return
	var item: Dictionary = _arrows.pop_back()
	if item.create_tween is Tween:
		item.create_tween.kill()
	if item.shoot_tween is Tween:
		item.shoot_tween.kill()
	var holder: Control = item.holder
	_arrow_container.remove_child(holder)
	holder.queue_free()
	state_changed.emit()


func _refresh_arrow_sizes() -> void:
	for item: Dictionary in _arrows:
		var holder: Control = item.holder
		holder.custom_minimum_size = Vector2(leek_width, 196.0)
		holder.size = Vector2(leek_width, 196.0)
		for tex_node: TextureRect in [item.ghost, item.visual]:
			tex_node.size = Vector2(leek_width, 196.0)
			tex_node.pivot_offset = Vector2(leek_width * 0.5, 98.0)


func shoot_next_arrow() -> bool:
	for i in range(_arrows.size() - 1, -1, -1):
		if _arrows[i].available:
			_set_arrow_available(_arrows[i], false)
			state_changed.emit()
			return true
	return false


func retrieve_one_arrow() -> bool:
	for i in range(_arrows.size()):
		if not _arrows[i].available:
			_set_arrow_available(_arrows[i], true)
			state_changed.emit()
			return true
	return false


func retrieve_all_arrows() -> void:
	var changed := false
	for item: Dictionary in _arrows:
		if not item.available:
			_set_arrow_available(item, true)
			changed = true
	if changed:
		state_changed.emit()


func _set_arrow_available(item: Dictionary, available: bool) -> void:
	item.available = available
	var prev = item.shoot_tween
	if prev is Tween:
		prev.kill()
	var visual: TextureRect = item.visual
	var tween := create_tween().set_parallel(true)
	item.shoot_tween = tween
	if available:
		tween.tween_property(visual, "modulate:a", 1.0, 0.25)
		tween.tween_property(visual, "scale", Vector2.ONE, 0.50).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	else:
		tween.tween_property(visual, "modulate:a", 0.0, 0.25)
		tween.tween_property(visual, "scale", Vector2.ONE * 1.4, 0.50).set_trans(Tween.TRANS_EXPO).set_ease(Tween.EASE_OUT)


func get_pool_counts() -> Dictionary:
	return {
		"wah": _pools.get("wah", []).size(),
		"cho": _pools.get("cho", []).size(),
		"ki": _pools.get("ki", []).size(),
	}


func get_state_summary() -> Dictionary:
	var melodies := {}
	for key: String in MELODY_KEYS:
		var slot: Dictionary = _melody_slots.get(key, {})
		if slot.get("active", false):
			var entry: Dictionary = slot.entry
			melodies[key] = {
				"active": true,
				"id": str(entry.get("id", "")),
				"name": str(entry.get("name", "")),
				"color_hex": str(entry.get("color_hex", "")),
				"color": entry.get("color", Color.WHITE),
			}
		else:
			melodies[key] = {"active": false, "name": "待机", "color_hex": "-", "color": Color(0.35, 0.42, 0.48)}

	var available := 0
	for item: Dictionary in _arrows:
		if item.available:
			available += 1

	return {
		"melodies": melodies,
		"arrows_available": available,
		"arrows_total": _arrows.size(),
	}
