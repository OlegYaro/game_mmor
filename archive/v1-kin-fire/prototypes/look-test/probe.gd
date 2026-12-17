extends "res://play.gd"
# Close-up of five sword orientations in the right hand, to pick the right one.
func _ready() -> void:
	root_dir = ProjectSettings.globalize_path("res://") + SRC
	anim_lib = load_anims()
	var we := WorldEnvironment.new()
	var e := Environment.new()
	e.background_mode = Environment.BG_COLOR
	e.background_color = Color(0.3, 0.3, 0.35)
	e.ambient_light_color = Color(1, 1, 1)
	e.ambient_light_energy = 0.6
	e.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	we.environment = e
	add_child(we)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-40, 30, 0)
	add_child(sun)
	var outs := ["Male_Ranger", "Male_Peasant", "Female_Ranger", "Female_Peasant"]
	for i in outs.size():
		var f := make_fighter(outs[i], Vector3(i * 1.6 - 2.4, 0, 0), i > 0)
		if i == 1:
			hair(f.root, "Hair_Beard", Color(0.25, 0.09, 0.04))
			hair(f.root, "Hair_Buzzed", Color(0.25, 0.09, 0.04))
		if i == 3:
			hair(f.root, "Hair_Buns")
		for ap in f.aps:
			ap.seek(0.3, true)
			ap.pause()
	var cam := Camera3D.new()
	cam.position = Vector3(1.0, 1.6, 2.2)
	add_child(cam)
	cam.look_at(Vector3(1.6, 1.5, 0))
	for i in 30:
		await get_tree().process_frame
	get_viewport().get_texture().get_image().save_png("res://shots/probe_sword.png")
	get_tree().quit()

func _process(_d: float) -> void:
	pass

func _input(_e: InputEvent) -> void:
	pass
