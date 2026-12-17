extends Node
# Picks the scene from the command line (--frame=a|c|d|probe|play). Still frames wait, save a PNG and quit;
# "play" is the playable test and stays open.

func _ready() -> void:
	var frame := "play"
	var tag := ""
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--frame="):
			frame = a.substr(8)
		if a.begins_with("--style="):
			tag = "_" + a.substr(8)
	var paths := {"d": "res://frame_d.gd", "c": "res://frame_c.gd", "a": "res://frame_a.gd", "probe": "res://probe.gd", "play": "res://play.gd"}
	var scene: Node = load(paths[frame]).new()
	add_child(scene)
	if frame == "play" or frame == "probe":
		return
	for i in 90:
		await get_tree().process_frame
	var img := get_viewport().get_texture().get_image()
	img.save_png("res://shots/frame_%s%s.png" % [frame, tag])
	get_tree().quit()
