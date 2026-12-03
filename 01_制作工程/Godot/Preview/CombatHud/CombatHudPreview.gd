extends Control

const CombatHudScript = preload("res://Miku_Hcxmmx/Runtime/CombatHud.gd")
const ActorScript = preload("res://Miku_Hcxmmx/Runtime/Actor.gd")
const VANILLA_BOW_PATH := "res://Preview/CombatHud/vanilla_bow_ref.png"


class CombatBackdrop extends Control:
	var show_orb := true

	func _draw() -> void:
		var w := size.x
		var h := size.y
		if w <= 2.0 or h <= 2.0:
			return
		# Subtle dark olive-slate gradient echoing STS2 Spire combat scene
		draw_rect(Rect2(0.0, 0.0, w, h * 0.62), Color(0.075, 0.115, 0.095, 1.0), true)
		draw_rect(Rect2(0.0, h * 0.62, w, h * 0.38), Color(0.11, 0.145, 0.105, 1.0), true)
		# Floor horizon & subtle ruins columns
		draw_line(Vector2(0.0, h * 0.62), Vector2(w, h * 0.62), Color(0.18, 0.24, 0.17, 0.55), 2.0)
		for cx in [w * 0.14, w * 0.42, w * 0.72, w * 0.9]:
			draw_rect(Rect2(cx - 34.0, 0.0, 68.0, h * 0.62), Color(0.055, 0.085, 0.07, 0.5), true)
		# Soft top vignette
		draw_rect(Rect2(0.0, 0.0, w, 54.0), Color(0.03, 0.04, 0.05, 0.55), true)

		if show_orb:
			# EnergyCounterContainer sits at (100, -252) relative to bottom-left in combat_ui.tscn.
			var orb_center := Vector2(100.0, h - 186.0)
			draw_circle(orb_center, 46.0, Color(0.18, 0.14, 0.06, 0.92))
			draw_arc(orb_center, 46.0, 0.0, TAU, 48, Color(0.86, 0.68, 0.24, 0.85), 3.0)
			draw_circle(orb_center, 37.0, Color(0.88, 0.69, 0.22, 0.88))
			draw_string(ThemeDB.fallback_font, orb_center + Vector2(-20.0, 8.0), "3/3", HORIZONTAL_ALIGNMENT_CENTER, 40.0, 22, Color(1.0, 0.98, 0.86, 1.0))


var viewport_panel: Control
var backdrop: CombatBackdrop
var hud_zoom_layer: Control
var combat_hud: Control
var actor: Node2D
var _vanilla_bow_tex: Texture2D

var _melody_info: Dictionary = {}
var _arrow_label: Label
var _zoom_2x := false
var _show_actor := true


func _label(text: String, font_size := 15) -> Label:
	var node := Label.new()
	node.text = text
	node.add_theme_font_size_override("font_size", font_size)
	return node


func _button(text: String, callback: Callable, host: Node) -> Button:
	var node := Button.new()
	node.text = text
	node.pressed.connect(callback)
	host.add_child(node)
	return node


func _row(host: Node, sep := 8) -> HBoxContainer:
	var box := HBoxContainer.new()
	box.add_theme_constant_override("separation", sep)
	host.add_child(box)
	return box


func _ready() -> void:
	DisplayServer.window_set_title("初音未来 · 战斗 HUD 预览（旋律与大葱）")
	var font := SystemFont.new()
	font.font_names = PackedStringArray(["Microsoft YaHei UI", "Microsoft YaHei"])
	var style := Theme.new()
	style.default_font = font
	style.default_font_size = 15
	theme = style

	if ResourceLoader.exists(VANILLA_BOW_PATH):
		_vanilla_bow_tex = load(VANILLA_BOW_PATH)

	var margin := MarginContainer.new()
	margin.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	for side in ["left", "top", "right", "bottom"]:
		margin.add_theme_constant_override("margin_" + side, 20)
	add_child(margin)

	var root_col := VBoxContainer.new()
	root_col.add_theme_constant_override("separation", 14)
	margin.add_child(root_col)

	# Heading
	var heading := _row(root_col, 12)
	var title := _label("初音未来 · 战斗 HUD 预览（旋律与大葱）", 26)
	title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	heading.add_child(title)
	_button("返回动作预览", func(): get_tree().change_scene_to_file("res://Preview/Preview.tscn"), heading)

	# Body split: simulated viewport left + controls right
	var body := _row(root_col, 16)
	body.size_flags_vertical = Control.SIZE_EXPAND_FILL

	viewport_panel = Control.new()
	viewport_panel.clip_contents = true
	viewport_panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	viewport_panel.size_flags_vertical = Control.SIZE_EXPAND_FILL
	viewport_panel.resized.connect(_layout_stage)
	body.add_child(viewport_panel)

	backdrop = CombatBackdrop.new()
	backdrop.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	backdrop.mouse_filter = Control.MOUSE_FILTER_IGNORE
	viewport_panel.add_child(backdrop)

	actor = ActorScript.new()
	actor.set_audio_enabled("voice", false)
	actor.set_audio_enabled("sfx", false)
	viewport_panel.add_child(actor)
	actor.load_drafts()

	hud_zoom_layer = Control.new()
	hud_zoom_layer.mouse_filter = Control.MOUSE_FILTER_IGNORE
	viewport_panel.add_child(hud_zoom_layer)

	combat_hud = CombatHudScript.new()
	hud_zoom_layer.add_child(combat_hud)
	if _vanilla_bow_tex != null:
		combat_hud.set_base_texture(_vanilla_bow_tex)
	combat_hud.state_changed.connect(_refresh_sidebar)

	# Right control panel inside ScrollContainer
	var scroll := ScrollContainer.new()
	scroll.custom_minimum_size.x = 340
	scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	body.add_child(scroll)

	var panel := VBoxContainer.new()
	panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	panel.add_theme_constant_override("separation", 12)
	scroll.add_child(panel)

	# Section 1: Melodies
	panel.add_child(_label("旋律测试（一角一色 · 洗牌轮换）", 17))
	var pool_counts: Dictionary = combat_hud.get_pool_counts()
	var melody_defs := [
		["wah", "哇 · 初音形态 (%d)" % int(pool_counts.get("wah", 0))],
		["cho", "啾 · 小伙伴 (%d)" % int(pool_counts.get("cho", 0))],
		["ki", "叽 · VSinger (%d)" % int(pool_counts.get("ki", 0))],
	]
	for item in melody_defs:
		var key: String = item[0]
		var btn_label: String = item[1]
		var r1 := _row(panel, 6)
		var trigger_btn := _button("触发/换人 " + btn_label, func(): combat_hud.trigger_melody(key, true), r1)
		trigger_btn.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		_button("×", func(): combat_hud.clear_melody(key), r1)

		var r2 := _row(panel, 8)
		var swatch := ColorRect.new()
		swatch.custom_minimum_size = Vector2(18, 18)
		swatch.size_flags_vertical = Control.SIZE_SHRINK_CENTER
		swatch.color = Color(0.3, 0.35, 0.4)
		r2.add_child(swatch)
		var status := _label("待机", 14)
		status.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		r2.add_child(status)
		_melody_info[key] = {"swatch": swatch, "label": status}

	var batch_row := _row(panel, 8)
	var all_btn := _button("一键全亮", func(): combat_hud.trigger_all_melodies(true), batch_row)
	all_btn.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var clear_btn := _button("回合结束（清空）", func(): combat_hud.clear_all_melodies(), batch_row)
	clear_btn.size_flags_horizontal = Control.SIZE_EXPAND_FILL

	panel.add_child(HSeparator.new())

	# Section 2: Leek Arrows
	panel.add_child(_label("大葱箭槽测试（奇偶交错）", 17))
	_arrow_label = _label("可用 1 / 总数 1", 14)
	panel.add_child(_arrow_label)

	var arrow_row1 := _row(panel, 6)
	var add_btn := _button("+1 大葱", func(): combat_hud.set_arrow_count(combat_hud.get_state_summary().arrows_total + 1), arrow_row1)
	add_btn.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var sub_btn := _button("-1 大葱", func(): combat_hud.set_arrow_count(combat_hud.get_state_summary().arrows_total - 1), arrow_row1)
	sub_btn.size_flags_horizontal = Control.SIZE_EXPAND_FILL

	var arrow_row2 := _row(panel, 6)
	var shoot_btn := _button("发射一根", func(): combat_hud.shoot_next_arrow(), arrow_row2)
	shoot_btn.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var ret_btn := _button("收回一根", func(): combat_hud.retrieve_one_arrow(), arrow_row2)
	ret_btn.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_button("全收", func(): combat_hud.retrieve_all_arrows(), arrow_row2)

	panel.add_child(HSeparator.new())

	# Section 3: Base & Layout Tuning
	panel.add_child(_label("底座与微破框调校", 17))
	panel.add_child(_label("底座参考：", 14))
	var base_opt := OptionButton.new()
	base_opt.add_item("方案 D · 双端头全息光柱（默认）")
	base_opt.add_item("原版木弓（对比参照）")
	base_opt.add_item("无底座（纯头像测试）")
	base_opt.select(combat_hud.base_style)
	base_opt.item_selected.connect(func(idx: int): combat_hud.base_style = idx)
	panel.add_child(base_opt)

	panel.add_child(_label("头像待机动态：", 14))
	var motion_opt := OptionButton.new()
	motion_opt.add_item("纯垂直全息慢浮（推荐）")
	motion_opt.add_item("节拍微歪头（萌系律动）")
	motion_opt.add_item("头像静止 + 全息流光（科技稳态）")
	motion_opt.add_item("原版双轴微晃（对比）")
	motion_opt.select(combat_hud.idle_motion)
	motion_opt.item_selected.connect(func(idx: int): combat_hud.idle_motion = idx)
	panel.add_child(motion_opt)

	_add_checkbox("固定三槽（关=原版动态排位）", combat_hud.fixed_slots, func(v: bool): combat_hud.fixed_slots = v, panel)
	_add_checkbox("显示未点亮待机微环", combat_hud.show_standby_rings, func(v: bool): combat_hud.show_standby_rings = v, panel)
	_add_checkbox("显示舞台初音参照", true, func(v: bool):
		_show_actor = v
		actor.visible = v, panel)
	_add_checkbox("1.5× 放大近看", false, func(v: bool):
		_zoom_2x = v
		_layout_stage(), panel)

	_add_slider("头像尺寸", 48.0, 116.0, 1.0, combat_hud.avatar_size, "%.0f px", func(v: float): combat_hud.avatar_size = v, panel)
	_add_slider("微破框比例", 1.00, 1.45, 0.02, combat_hud.popout_ratio, "%.2f×", func(v: float): combat_hud.popout_ratio = v, panel)
	_add_slider("光环强度", 0.30, 1.80, 0.05, combat_hud.glow_strength, "%.2f", func(v: float): combat_hud.glow_strength = v, panel)
	_add_slider("大葱宽度", 28.0, 52.0, 1.0, combat_hud.leek_width, "%.0f px", func(v: float): combat_hud.leek_width = v, panel)

	# Start with all 3 melodies lit & 2 leek arrows (1 available, 1 shot ghost) so preview shows everything at once!
	combat_hud.set_arrow_count(2)
	combat_hud.shoot_next_arrow()
	combat_hud.trigger_all_melodies(true)
	_layout_stage()
	_refresh_sidebar()


func _add_checkbox(text: String, checked: bool, cb: Callable, host: Node) -> CheckBox:
	var box := CheckBox.new()
	box.text = text
	box.button_pressed = checked
	box.toggled.connect(cb)
	host.add_child(box)
	return box


func _add_slider(title_text: String, low: float, high: float, step: float, init_val: float, fmt: String, cb: Callable, host: Node) -> void:
	var header := _row(host, 6)
	var lbl := _label(title_text, 14)
	lbl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	header.add_child(lbl)
	var val_lbl := _label(fmt % init_val, 14)
	header.add_child(val_lbl)

	var sl := HSlider.new()
	sl.min_value = low
	sl.max_value = high
	sl.step = step
	sl.value = init_val
	sl.value_changed.connect(func(v: float):
		val_lbl.text = fmt % v
		cb.call(v))
	host.add_child(sl)


func _layout_stage() -> void:
	if viewport_panel == null:
		return
	var s := viewport_panel.size
	if hud_zoom_layer != null:
		hud_zoom_layer.position = Vector2(0.0, s.y)
		hud_zoom_layer.scale = Vector2(1.5, 1.5) if _zoom_2x else Vector2.ONE
	if backdrop != null:
		backdrop.show_orb = not _zoom_2x
		backdrop.queue_redraw()
	if actor != null:
		actor.visible = _show_actor and not _zoom_2x
		actor.position = Vector2(s.x * 0.34, s.y * 0.65)
		actor.scale = Vector2(0.76, 0.76)


func _refresh_sidebar() -> void:
	if combat_hud == null:
		return
	var summary: Dictionary = combat_hud.get_state_summary()
	var melodies: Dictionary = summary.melodies
	for key: String in ["wah", "cho", "ki"]:
		var info: Dictionary = _melody_info.get(key, {})
		if info.is_empty():
			continue
		var m: Dictionary = melodies[key]
		var swatch: ColorRect = info.swatch
		var lbl: Label = info.label
		swatch.color = m.color
		if m.active:
			lbl.text = "%s  (%s)" % [m.name, m.color_hex]
		else:
			lbl.text = "待机"
	if _arrow_label != null:
		_arrow_label.text = "可用 %d / 总数 %d" % [summary.arrows_available, summary.arrows_total]
