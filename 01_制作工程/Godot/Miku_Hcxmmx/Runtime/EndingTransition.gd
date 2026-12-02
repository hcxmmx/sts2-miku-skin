extends CanvasLayer

const VeilShader = preload("res://Miku_Hcxmmx/Runtime/EndingLightVeil.gdshader")

var _rect: ColorRect
var _material: ShaderMaterial
var _mode := 0
var _elapsed := 0.0
var _duration := 0.01
var _hold_time := 0.0
var _bloom := 0.0
var _release := 0.0
var _origin := Vector2(0.34, 0.56)


func _init() -> void:
	layer = 95
	visible = false


func _ready() -> void:
	layer = 95
	_ensure_rect()


func _ensure_rect() -> void:
	if is_instance_valid(_rect) and _material != null:
		return
	_rect = ColorRect.new()
	_rect.name = "VeilRect"
	_rect.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_rect.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_material = ShaderMaterial.new()
	_material.shader = VeilShader
	_rect.material = _material
	add_child(_rect)
	_apply_shader()


func begin_bloom(origin_uv: Vector2, duration: float) -> void:
	_ensure_rect()
	_origin = origin_uv.clamp(Vector2(0.1, 0.1), Vector2(0.9, 0.9))
	_bloom = 0.0
	_release = 0.0
	_elapsed = 0.0
	_duration = maxf(0.01, duration)
	_hold_time = 0.0
	_mode = 1
	visible = true
	_apply_shader()


func release_reveal(duration: float) -> void:
	if _mode == 0:
		return
	_ensure_rect()
	_bloom = 1.0
	_release = 0.0
	_elapsed = 0.0
	_duration = maxf(0.01, duration)
	_mode = 3
	visible = true
	_apply_shader()


func force_clear() -> void:
	_mode = 0
	_bloom = 0.0
	_release = 0.0
	_hold_time = 0.0
	visible = false
	_apply_shader()


func is_active() -> bool:
	return visible and _mode != 0


func get_bloom() -> float:
	return _bloom


func get_release() -> float:
	return _release


func _process(delta: float) -> void:
	if _mode == 0:
		return
	if _mode == 1:
		_elapsed += delta
		var t := clampf(_elapsed / _duration, 0.0, 1.0)
		_bloom = t * t * (3.0 - 2.0 * t)
		if t >= 1.0:
			_bloom = 1.0
			_mode = 2
			_hold_time = 0.0
	elif _mode == 2:
		_hold_time += delta
		if _hold_time >= 6.0:
			release_reveal(0.6)
			return
	elif _mode == 3:
		_elapsed += delta
		var t := clampf(_elapsed / _duration, 0.0, 1.0)
		_release = 1.0 - pow(1.0 - t, 3.0)
		if t >= 1.0:
			force_clear()
			return
	_apply_shader()


func _apply_shader() -> void:
	if _material == null:
		return
	var aspect := 16.0 / 9.0
	var vp := get_viewport()
	if vp != null:
		var size := vp.get_visible_rect().size
		if size.y > 0.0:
			aspect = size.x / size.y
	_material.set_shader_parameter("bloom", _bloom)
	_material.set_shader_parameter("release", _release)
	_material.set_shader_parameter("origin", _origin)
	_material.set_shader_parameter("aspect", aspect)
