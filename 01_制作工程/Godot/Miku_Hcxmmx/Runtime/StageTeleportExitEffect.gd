extends "res://Miku_Hcxmmx/Runtime/StageCastEffect.gd"

const DissolveShader = preload("res://Miku_Hcxmmx/Runtime/TeleportDissolve.gdshader")
const GOLD = Color("ffe4a3")

var _body_material := ShaderMaterial.new()
var _dissolve := 0.0
var _beam := 0.0
var _circle := 0.0
var _particles: Array[Dictionary] = []


func configure(data: Dictionary) -> void:
	_body_material.shader = DissolveShader
	super.configure(data)
	_build_particles()


func _build_particles() -> void:
	_particles.clear()
	for index in 28:
		var lane := -78.0 + fposmod(index * 53.7, 156.0)
		var start_y := -18.0 - fposmod(index * 41.3, 210.0)
		_particles.append({
			"x": lane,
			"y": start_y,
			"delay": 0.45 + (index % 7) * 0.095 + float(index) * 0.015,
			"speed": 115.0 + float(index % 5) * 32.0,
			"sway": 8.0 + float(index % 4) * 4.0,
			"phase": float(index) * 1.15,
			"size": 17.0 + float(index % 4) * 3.0,
			"kind": index % 3,
			"is_star": index % 4 == 1,
		})


func restart() -> void:
	_dissolve = 0.0
	_beam = 0.0
	_circle = 0.0


func sample(time: float, _target: Vector2, _target_enabled: bool) -> void:
	_time = maxf(time, 0.0)
	_circle = smoothstep(0.0, 0.32, _time) * (1.0 - smoothstep(1.85, 2.38, _time))
	_beam = smoothstep(0.32, 0.72, _time) * (1.0 - smoothstep(1.75, 2.32, _time))
	_dissolve = smoothstep(0.65, 1.95, _time)
	var stage_power := 1.0 - smoothstep(1.15, 2.05, _time)
	var pulse := smoothstep(0.30, 0.55, _time) * (1.0 - smoothstep(0.85, 1.45, _time))
	music_stage.material = music_stage._default_material
	music_stage.sample(_time, {}, 0, pulse * 0.65)
	music_stage.wave_motion = 2.0 + _beam * 6.0
	music_stage.light_sweep_angle = -0.4 + _time * 1.1
	music_stage.light_sweep_strength = stage_power * (0.25 + _beam * 0.45)
	music_stage.activation = stage_power * (0.45 + _beam * 0.35)
	music_stage.note_opacity = 0.0
	music_stage.modulate.a = stage_power
	for index in StageScript.BAR_COUNT:
		var horizontal: float = index / float(StageScript.BAR_COUNT - 1) * 2.0 - 1.0
		var arch := sqrt(maxf(0.0, 1.0 - horizontal * horizontal))
		var level := 0.35 + absf(sin(index * 1.4 - _time * 5.0)) * 0.55
		music_stage.spectrum_levels[index] = level * stage_power * 0.75
		music_stage.spectrum_heights[index] = (48.0 + level * 95.0) * arch * stage_power
	for index in 8:
		music_stage.bands[index] = (0.35 + absf(sin(index * 1.8 - _time * 4.0)) * 0.45) * stage_power
	_glow.modulate = Color(CYAN.lerp(GOLD, 0.35), _beam * 0.18 + _circle * 0.08)
	phase = "展开传送阵" if _time < 0.65 else ("化光传送中" if _time < 1.95 else "音符余韵")
	_front.queue_redraw()


func apply_body(sprite: Sprite2D) -> void:
	_body_material.set_shader_parameter("progress", _dissolve)
	_body_material.set_shader_parameter("effect_time", _time)
	_body_material.set_shader_parameter("sprite_y", sprite.position.y)
	var atlas := sprite.texture as AtlasTexture
	if atlas != null:
		var size := atlas.atlas.get_size()
		var region := atlas.region
		_body_material.set_shader_parameter("atlas_rect", Vector4(
			region.position.x / size.x,
			region.position.y / size.y,
			region.size.x / size.x,
			region.size.y / size.y))
	else:
		_body_material.set_shader_parameter("atlas_rect", Vector4(0.0, 0.0, 1.0, 1.0))
	sprite.material = _body_material
	sprite.visible = _dissolve < 0.995


func _draw_front() -> void:
	_draw_magic_circle()
	_draw_pillar()
	_draw_rising_particles()


func _draw_magic_circle() -> void:
	if _circle <= 0.004:
		return
	var expand := lerpf(0.25, 1.0, smoothstep(0.0, 0.45, _time))
	var close := lerpf(1.0, 0.15, smoothstep(1.90, 2.38, _time))
	var rx := 152.0 * expand * close
	var ry := 34.0 * expand * close
	var center := Vector2(0.0, 4.0)
	var fill := PackedVector2Array()
	var outer := PackedVector2Array()
	var inner := PackedVector2Array()
	var spin := _time * 1.1
	for i in 49:
		var a := i * TAU / 48.0
		var p_out := center + Vector2(cos(a + spin) * rx, sin(a + spin) * ry)
		outer.append(p_out)
		fill.append(p_out)
		inner.append(center + Vector2(cos(a - spin * 1.4) * rx * 0.72, sin(a - spin * 1.4) * ry * 0.72))
	_front.draw_colored_polygon(fill, Color(CYAN, _circle * 0.09))
	_front.stroke_polyline(outer, Color(CYAN, _circle * 0.25), 9.0, true)
	_front.stroke_polyline(outer, Color(WHITE, _circle * 0.85), 2.2, true)
	_front.stroke_polyline(inner, Color(GOLD, _circle * 0.78), 2.0, true)
	for tick in 8:
		var a := tick * TAU / 8.0 + spin * 0.7
		var p0 := center + Vector2(cos(a) * rx * 0.72, sin(a) * ry * 0.72)
		var p1 := center + Vector2(cos(a) * rx, sin(a) * ry)
		_front.stroke_line(p0, p1, Color(GOLD.lerp(WHITE, 0.4), _circle * 0.65), 1.8, true)


func _draw_pillar() -> void:
	if _beam <= 0.004:
		return
	var narrow := 1.0 - smoothstep(1.70, 2.30, _time) * 0.82
	var half_w := 88.0 * narrow * lerpf(0.55, 1.0, _beam)
	var height := 540.0
	for layer in 3:
		var scale := 1.0 - float(layer) * 0.34
		var w := half_w * scale
		var tint := CYAN if layer == 0 else (GOLD.lerp(WHITE, 0.45) if layer == 1 else WHITE)
		var alpha := _beam * (0.14 if layer == 0 else (0.18 if layer == 1 else 0.28))
		var poly := PackedVector2Array([
			Vector2(-w, 4.0),
			Vector2(w, 4.0),
			Vector2(w * 0.72, -height),
			Vector2(-w * 0.72, -height),
		])
		_front.draw_colored_polygon(poly, Color(tint, alpha))
	for strand in 2:
		var ribbon := PackedVector2Array()
		var dir := 1.0 if strand == 0 else -1.0
		var tint := CYAN if strand == 0 else PINK.lerp(GOLD, 0.5)
		for step in 33:
			var t := step / 32.0
			var y := 2.0 - t * 470.0
			var angle := t * TAU * 1.8 - _time * 4.5 + float(strand) * PI
			var x := sin(angle) * half_w * 0.9 * dir
			ribbon.append(Vector2(x, y))
		_front.stroke_polyline(ribbon, Color(tint, _beam * 0.72), 3.0, true)


func _draw_rising_particles() -> void:
	for p: Dictionary in _particles:
		var age := _time - float(p.delay)
		if age <= 0.0 or age > 1.35:
			continue
		var fade := smoothstep(0.0, 0.10, age) * (1.0 - smoothstep(0.75, 1.35, age))
		if fade <= 0.004:
			continue
		var point := Vector2(
			float(p.x) + sin(age * 4.5 + float(p.phase)) * float(p.sway),
			float(p.y) - age * float(p.speed) - age * age * 45.0)
		var tint := CYAN if int(p.kind) == 0 else (PINK if int(p.kind) == 1 else GOLD)
		if bool(p.is_star):
			var size := float(p.size) * 0.55
			var star := PackedVector2Array()
			for v in 8:
				var r := size if v % 2 == 0 else size * 0.18
				star.append(point + Vector2.RIGHT.rotated(v * PI / 4.0 + age * 1.8) * r)
			_front.draw_colored_polygon(star, Color(tint.lerp(WHITE, 0.5), fade * 0.92))
		else:
			GlyphScript.paint_note(
				_front,
				point,
				float(p.size),
				sin(age * 3.0 + float(p.phase)) * 0.25,
				tint.lerp(WHITE, 0.35),
				fade * 0.92,
				int(p.kind))
