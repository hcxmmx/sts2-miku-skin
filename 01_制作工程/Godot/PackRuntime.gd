extends SceneTree

const ASSETS = "res://Miku_Hcxmmx/Assets/"
const BAKED = ASSETS + "Effects/Baked"
var files: Array[String] = []


func _initialize() -> void:
	call_deferred("run")


func collect(path: String) -> void:
	if path == ASSETS + "Audio/User/battle_bgm" or path == BAKED:
		return
	for folder in DirAccess.get_directories_at(path):
		collect(path.path_join(folder))
	for file in DirAccess.get_files_at(path):
		if file.get_extension() in ["gd", "gdshader", "gdshaderinc", "tscn", "json", "png", "jpg", "wav", "ogg"]:
			files.append(path.path_join(file))


func collect_battle_frames() -> bool:
	var drafts: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(ASSETS + "action_drafts.json"))
	var catalog: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(ASSETS + "effects.json"))
	var runtime_frames: Dictionary = {}
	for performance: Dictionary in drafts.game_performances.values():
		for event: Dictionary in performance.get("effects", {}).get("events", []):
			var effect: Dictionary = catalog.effects.get(event.effect, {})
			var path: String = effect.get("frames_path", "")
			if not path.begins_with(BAKED + "/") or not FileAccess.file_exists(path):
				push_error("Missing battle effect frames for " + str(event.effect))
				return false
			runtime_frames[path] = true
	var ordered: Array = runtime_frames.keys()
	ordered.sort()
	for path: String in ordered:
		files.append(path)
	print("MIKU_PACK_BATTLE_FRAMES ", ordered.size())
	return true


func run() -> void:
	collect("res://Miku_Hcxmmx")
	collect("res://images")
	if not collect_battle_frames():
		quit(1)
		return
	var output := ProjectSettings.globalize_path("res://../../02_构建产物/游戏测试包/MikuSkin/MikuSkin.pck")
	DirAccess.make_dir_recursive_absolute(output.get_base_dir())
	var packer := PCKPacker.new()
	if packer.pck_start(output) != OK:
		quit(1)
		return
	for path in files.duplicate():
		if path.get_extension() == "png":
			var config := ConfigFile.new()
			if config.load(path + ".import") != OK:
				push_error("Missing texture import " + path)
				quit(1)
				return
			files.append(path + ".import")
			files.append(str(config.get_value("remap", "path")))
	for path in files:
		if packer.add_file(path, path) != OK:
			push_error("Could not pack " + path)
			quit(1)
			return
	if packer.flush() != OK:
		quit(1)
		return
	var inventory := FileAccess.open("res://../../02_构建产物/game_pack_contents.json", FileAccess.WRITE)
	inventory.store_string(JSON.stringify(files, "\t"))
	print("MIKU_PACK_OK files=", files.size(), " output=", output)
	quit()
