extends Node

static var _streams: Dictionary = {}

var player := AudioStreamPlayer.new()
var _gain := 0.0
var _start_gain := 0.0
var _target_gain := 0.0
var _fade_elapsed := 0.0
var _fade_duration := 0.01
var _fading := false
var _stopping := false
var _bgm_mix := 1.0
var _mute_bg := true


func _ready() -> void:
	_ensure_player()


func _ensure_player() -> AudioStreamPlayer:
	if not is_instance_valid(player):
		player = AudioStreamPlayer.new()
	if player.get_parent() != self:
		player.name = "EndingBgmPlayer"
		add_child(player)
	return player


static func _load_stream(path: String) -> AudioStreamOggVorbis:
	if _streams.has(path):
		return _streams[path]
	var stream := AudioStreamOggVorbis.load_from_file(path)
	if stream == null and FileAccess.file_exists(path):
		stream = AudioStreamOggVorbis.load_from_buffer(FileAccess.get_file_as_bytes(path))
	if stream == null:
		push_warning("[MikuSkin] Could not decode ending BGM: " + path)
		return null
	stream.loop = true
	_streams[path] = stream
	return stream


func start_track(path: String, target_gain: float, fade_in: float, bgm_mix: float, mute_bg: bool) -> bool:
	var target := _ensure_player()
	if not is_inside_tree() or not target.is_inside_tree():
		_fading = false
		_stopping = false
		_gain = 0.0
		return false
	var stream := _load_stream(path)
	if stream == null:
		_fading = false
		_stopping = false
		_gain = 0.0
		return false
	target.stop()
	target.stream = stream
	_bgm_mix = clampf(bgm_mix, 0.0, 1.0)
	_mute_bg = mute_bg
	_gain = 0.0
	_stopping = false
	_apply_volume()
	target.play(0.0)
	if not target.playing:
		target.stop()
		_fading = false
		_stopping = false
		_gain = 0.0
		push_warning("[MikuSkin] Ending BGM failed to enter playing state: " + path)
		return false
	ramp_to(target_gain, fade_in)
	print("[MikuSkin] Ending BGM started: ", path, " len=", snappedf(stream.get_length(), 0.1), "s mix=", snappedf(_bgm_mix, 0.01))
	return true


func ramp_to(target_gain: float, duration: float) -> void:
	_stopping = false
	_start_gain = _gain
	_target_gain = clampf(target_gain, 0.0, 1.0)
	_fade_elapsed = 0.0
	_fade_duration = maxf(0.01, duration)
	_fading = true


func fade_out(duration: float) -> void:
	if not is_instance_valid(player) or not player.playing:
		_fading = false
		_stopping = false
		_gain = 0.0
		return
	ramp_to(0.0, duration)
	_stopping = true


func set_mix(bgm_mix: float, mute_bg: bool) -> void:
	_bgm_mix = clampf(bgm_mix, 0.0, 1.0)
	_mute_bg = mute_bg
	_apply_volume()


func is_playing() -> bool:
	return is_instance_valid(player) and player.playing


func get_gain() -> float:
	return _gain


func _process(delta: float) -> void:
	if not is_instance_valid(player):
		return
	if _fading:
		_fade_elapsed += delta
		var t := clampf(_fade_elapsed / _fade_duration, 0.0, 1.0)
		_gain = lerpf(_start_gain, _target_gain, t)
		if t >= 1.0:
			_fading = false
			if _stopping:
				player.stop()
				_stopping = false
				return
	_apply_volume()


func _apply_volume() -> void:
	if not is_instance_valid(player):
		return
	var muted := _mute_bg and not DisplayServer.window_is_focused()
	var mix := 0.0 if muted else _bgm_mix * _gain
	player.volume_db = -80.0 if mix <= 0.0001 else linear_to_db(mix)
