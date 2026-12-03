extends Control

const HOLO_CURTAIN_SHADER := preload("res://Miku_Hcxmmx/Runtime/CombatHudHoloCurtain.gdshader")
const BASE_COLOR := Color("39C5BB")

var _curtain_mat := ShaderMaterial.new()

var _cur_tint_top := BASE_COLOR
var _cur_tint_mid := BASE_COLOR
var _cur_tint_bot := BASE_COLOR
var _cur_active_top := 0.0
var _cur_active_mid := 0.0
var _cur_active_bot := 0.0

var _target_tint_top := BASE_COLOR
var _target_tint_mid := BASE_COLOR
var _target_tint_bot := BASE_COLOR
var _target_active_top := 0.0
var _target_active_mid := 0.0
var _target_active_bot := 0.0


func _ready() -> void:
	mouse_filter = MOUSE_FILTER_IGNORE
	set_anchors_and_offsets_preset(PRESET_FULL_RECT)

	_curtain_mat.shader = HOLO_CURTAIN_SHADER
	_curtain_mat.set_shader_parameter("base_color", BASE_COLOR)
	set_zone_tints(BASE_COLOR, 0.0, BASE_COLOR, 0.0, BASE_COLOR, 0.0, true)

	var curtain := ColorRect.new()
	curtain.name = "HoloCurtain"
	curtain.position = Vector2(4.5, 18.0)
	curtain.size = Vector2(80.0, 204.0)
	curtain.material = _curtain_mat
	curtain.mouse_filter = MOUSE_FILTER_IGNORE
	add_child(curtain)

	var caps := HoloProjectorCaps.new()
	caps.name = "HoloProjectorCaps"
	caps.mouse_filter = MOUSE_FILTER_IGNORE
	add_child(caps)
	caps.set_anchors_and_offsets_preset(PRESET_FULL_RECT)
	caps.resized.connect(caps.queue_redraw)


func _process(delta: float) -> void:
	var k := minf(1.0, delta * 6.5)
	_cur_tint_top = _cur_tint_top.lerp(_target_tint_top, k)
	_cur_tint_mid = _cur_tint_mid.lerp(_target_tint_mid, k)
	_cur_tint_bot = _cur_tint_bot.lerp(_target_tint_bot, k)
	_cur_active_top = lerpf(_cur_active_top, _target_active_top, k)
	_cur_active_mid = lerpf(_cur_active_mid, _target_active_mid, k)
	_cur_active_bot = lerpf(_cur_active_bot, _target_active_bot, k)
	_apply_curtain_uniforms()


func _apply_curtain_uniforms() -> void:
	_curtain_mat.set_shader_parameter("tint_top", _cur_tint_top)
	_curtain_mat.set_shader_parameter("active_top", _cur_active_top)
	_curtain_mat.set_shader_parameter("tint_mid", _cur_tint_mid)
	_curtain_mat.set_shader_parameter("active_mid", _cur_active_mid)
	_curtain_mat.set_shader_parameter("tint_bot", _cur_tint_bot)
	_curtain_mat.set_shader_parameter("active_bot", _cur_active_bot)


func set_zone_tints(tint_top: Color, active_top: float, tint_mid: Color, active_mid: float, tint_bot: Color, active_bot: float, immediate := false) -> void:
	_target_tint_top = tint_top
	_target_active_top = active_top
	_target_tint_mid = tint_mid
	_target_active_mid = active_mid
	_target_tint_bot = tint_bot
	_target_active_bot = active_bot
	if immediate:
		_cur_tint_top = tint_top
		_cur_active_top = active_top
		_cur_tint_mid = tint_mid
		_cur_active_mid = active_mid
		_cur_tint_bot = tint_bot
		_cur_active_bot = active_bot
		_apply_curtain_uniforms()


func set_glow_strength(strength: float) -> void:
	_curtain_mat.set_shader_parameter("glow_strength", strength)


class HoloProjectorCaps extends Control:
	const OUTLINE := Color("141923")
	const BODY := Color("222938")
	const HIGHLIGHT := Color("DCE8F4")
	const MAGENTA := Color("FF4F9A")
	const CYAN := Color("39C5BB")
	const CYAN_CORE := Color("C8FFF8")

	func _draw_cap(rx: float, base_y: float, dir: float) -> void:
		# dir = +1.0 for top cap projecting down, -1.0 for bottom cap projecting up.
		var outer := PackedVector2Array([
			Vector2(rx - 30.0, base_y + 2.0 * dir),
			Vector2(rx + 30.0, base_y + 2.0 * dir),
			Vector2(rx + 35.0, base_y + 8.0 * dir),
			Vector2(rx + 26.0, base_y + 18.0 * dir),
			Vector2(rx - 26.0, base_y + 18.0 * dir),
			Vector2(rx - 35.0, base_y + 8.0 * dir),
		])
		draw_colored_polygon(outer, BODY)

		# Cel highlight bevel
		var bevel := PackedVector2Array([
			Vector2(rx - 27.0, base_y + 3.0 * dir),
			Vector2(rx + 27.0, base_y + 3.0 * dir),
			Vector2(rx + 22.0, base_y + 7.5 * dir),
			Vector2(rx - 22.0, base_y + 7.5 * dir),
		])
		draw_colored_polygon(bevel, HIGHLIGHT)

		# Bold anime dark outline around cap housing
		var closed := PackedVector2Array(outer)
		closed.append(outer[0])
		draw_polyline(closed, OUTLINE, 2.4, true)

		# Twin Miku hairclip-style magenta accent strips on left & right wings
		var left_strip := PackedVector2Array([
			Vector2(rx - 29.5, base_y + 7.0 * dir),
			Vector2(rx - 23.5, base_y + 7.0 * dir),
			Vector2(rx - 19.5, base_y + 14.5 * dir),
			Vector2(rx - 25.5, base_y + 14.5 * dir),
		])
		var right_strip := PackedVector2Array([
			Vector2(rx + 23.5, base_y + 7.0 * dir),
			Vector2(rx + 29.5, base_y + 7.0 * dir),
			Vector2(rx + 25.5, base_y + 14.5 * dir),
			Vector2(rx + 19.5, base_y + 14.5 * dir),
		])
		draw_colored_polygon(left_strip, MAGENTA)
		draw_colored_polygon(right_strip, MAGENTA)

		# Glowing cyan emitter lens bar on inner face
		var lens_y := base_y + 18.0 * dir
		var lens_h := 4.5 * dir
		var lens := PackedVector2Array([
			Vector2(rx - 22.0, lens_y),
			Vector2(rx + 22.0, lens_y),
			Vector2(rx + 19.0, lens_y + lens_h),
			Vector2(rx - 19.0, lens_y + lens_h),
		])
		draw_colored_polygon(lens, CYAN)
		draw_line(Vector2(rx - 17.0, lens_y + 2.0 * dir), Vector2(rx + 17.0, lens_y + 2.0 * dir), CYAN_CORE, 1.8)
		draw_line(Vector2(rx - 22.0, lens_y), Vector2(rx + 22.0, lens_y), OUTLINE, 1.8)

	func _draw() -> void:
		var w := size.x
		var h := size.y
		if w <= 2.0 or h <= 2.0:
			return
		var rx := w * 0.5
		_draw_cap(rx, 0.0, 1.0)
		_draw_cap(rx, h, -1.0)
