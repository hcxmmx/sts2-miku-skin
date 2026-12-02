extends Panel

signal closed
signal clips_changed(enabled: bool)
signal clip_mix_changed(volume: float, impact_boost: bool)
signal voice_options_changed(melody: bool, shooting: bool, character: bool)
signal native_audio_changed(enabled: bool)

var _title := Label.new()
var _close := Button.new()
var _language := "zhs"
var _native_audio := CheckButton.new()
var _clips := CheckButton.new()
var _volume := HSlider.new()
var _volume_label := Label.new()
var _impact_boost := CheckButton.new()
var _voice_options: Array[CheckButton] = []


func _ready() -> void:
	size = Vector2(438, 412)
	mouse_filter = Control.MOUSE_FILTER_STOP
	var style := StyleBoxFlat.new()
	style.bg_color = Color(.025, .09, .16, .94)
	style.border_color = Color("#61e3ef")
	style.set_border_width_all(1)
	style.set_corner_radius_all(10)
	add_theme_stylebox_override("panel", style)
	_title.text = "初音设置"
	_title.position = Vector2(28, 25)
	_title.add_theme_color_override("font_color", Color("#dbf8ff"))
	_title.add_theme_font_size_override("font_size", 30)
	add_child(_title)
	_close.text = "关闭"
	_close.position = Vector2(340, 31)
	_close.size = Vector2(70, 36)
	_close.pressed.connect(func(): closed.emit())
	add_child(_close)
	_native_audio.text = "使用原版音频"
	_native_audio.position = Vector2(25, 75)
	_native_audio.size = Vector2(386, 39)
	_native_audio.add_theme_font_size_override("font_size", 21)
	_native_audio.toggled.connect(func(enabled: bool):
		set_native_audio(enabled)
		native_audio_changed.emit(enabled))
	add_child(_native_audio)
	_clips.text = "轻攻击音乐片段"
	_clips.position = Vector2(25, 115)
	_clips.size = Vector2(386, 39)
	_clips.add_theme_font_size_override("font_size", 21)
	_clips.toggled.connect(func(enabled: bool): clips_changed.emit(enabled))
	add_child(_clips)
	for label: String in ["三旋律配音", "射击唱段", "角色配音"]:
		var option := CheckButton.new()
		option.text = label
		option.position = Vector2(25, 155 + _voice_options.size() * 40)
		option.size = Vector2(386, 39)
		option.add_theme_font_size_override("font_size", 21)
		option.set_pressed_no_signal(true)
		option.toggled.connect(func(_enabled: bool): _notify_voice_options())
		add_child(option)
		_voice_options.append(option)
	_volume_label.position = Vector2(28, 284)
	_volume_label.add_theme_font_size_override("font_size", 19)
	add_child(_volume_label)
	_volume.min_value = 0
	_volume.max_value = 100
	_volume.step = 1
	_volume.value = 100
	_volume.position = Vector2(28, 317)
	_volume.size = Vector2(380, 22)
	add_child(_volume)
	_impact_boost.text = "射击命中增益"
	_impact_boost.position = Vector2(25, 350)
	_impact_boost.size = Vector2(386, 42)
	_impact_boost.add_theme_font_size_override("font_size", 21)
	add_child(_impact_boost)
	_volume.value_changed.connect(func(_value: float): _notify_mix())
	_impact_boost.toggled.connect(func(_enabled: bool): _notify_mix())
	set_clip_mix(1.0, false)


func set_clips_enabled(enabled: bool) -> void:
	_clips.set_pressed_no_signal(enabled)


func set_native_audio(enabled: bool) -> void:
	_native_audio.set_pressed_no_signal(enabled)
	_clips.disabled = enabled
	_impact_boost.disabled = enabled
	for option: CheckButton in _voice_options:
		option.disabled = enabled
	_volume.editable = not enabled
	_volume.self_modulate.a = .5 if enabled else 1.0
	_volume_label.self_modulate.a = _volume.self_modulate.a


func set_voice_options(melody: bool, shooting: bool, character: bool) -> void:
	_voice_options[0].set_pressed_no_signal(melody)
	_voice_options[1].set_pressed_no_signal(shooting)
	_voice_options[2].set_pressed_no_signal(character)


func _notify_voice_options() -> void:
	voice_options_changed.emit(_voice_options[0].button_pressed, _voice_options[1].button_pressed,
		_voice_options[2].button_pressed)


func set_clip_mix(volume: float, impact_boost: bool) -> void:
	_volume.set_value_no_signal(roundf(clampf(volume, 0.0, 1.0) * 100.0))
	_impact_boost.set_pressed_no_signal(impact_boost)
	_update_volume_label()


func _notify_mix() -> void:
	_update_volume_label()
	clip_mix_changed.emit(_volume.value / 100.0, _impact_boost.button_pressed)


func set_language(language: String) -> void:
	_language = language.to_lower()
	var zh := _language.begins_with("zh")
	_title.text = "初音设置" if zh else "Miku Settings"
	_close.text = "关闭" if zh else "Close"
	_native_audio.text = "使用原版音频" if zh else "Use Original Audio"
	_clips.text = "轻攻击音乐片段" if zh else "Light Attack Music Clips"
	var voice_labels := ["三旋律配音", "射击唱段", "角色配音"] if zh else ["Melody Voice", "Shooting Vocals", "Character Voice"]
	for index in _voice_options.size():
		_voice_options[index].text = voice_labels[index]
	_impact_boost.text = "射击命中增益" if zh else "Shooting Impact Boost"
	_update_volume_label()


func _update_volume_label() -> void:
	var pattern := "音乐片段音量  %d%%" if _language.begins_with("zh") else "Music Clip Volume  %d%%"
	_volume_label.text = pattern % int(_volume.value)


func focus_first() -> void:
	_native_audio.grab_focus()
