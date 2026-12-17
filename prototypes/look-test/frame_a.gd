extends Node2D
# Frame A: our own procedural pixel art pushed to its limit — close camera, hero x2,
# dusk darkness, warm light from the pot and windows, one cold turquoise spark in the woods.

const ROOT := "../../"
var cells := {}
var tex := {}
var rng := RandomNumberGenerator.new()
var world: Node2D

func _ready() -> void:
	rng.seed = 7
	var base := ProjectSettings.globalize_path("res://") + ROOT
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(base + "data/art/atlas.json"))
	for c in data["cells"]:
		cells[c["id"]] = c
	for a in data["atlases"]:
		var img := Image.load_from_file(base + "src/Game/" + a["file"])
		tex[a["id"]] = ImageTexture.create_from_image(img)

	var mod := CanvasModulate.new()
	mod.color = Color(0.16, 0.19, 0.33)
	add_child(mod)

	world = Node2D.new()
	world.y_sort_enabled = true
	add_child(world)

	# ground
	var ground := Node2D.new()
	ground.z_index = -10
	add_child(ground)
	for i in range(-22, 23):
		for j in range(-22, 23):
			var id := "meadow_h0_v%d" % rng.randi_range(0, 2)
			var road := absi(j - 2) <= 0 and i > -18
			if road:
				id = "wasteland_h0_v%d" % rng.randi_range(0, 1)
			if i + j < -14 and not road:
				id = "forest_h0_v0"
			put(ground, id, iso(i, j))

	# village (right of the road)
	put(world, "house_l2_s3", iso(5, -2))
	put(world, "house_l1_s3", iso(8, 0))
	put(world, "house_l3_s3_town", iso(2, -5))
	put(world, "forge_l2_s3", iso(9, -4))
	put(world, "well_l1_s3", iso(6, 3))
	put(world, "campfire_l1_s3", iso(5, 1))
	for p in [Vector2(5, -2), Vector2(8, 0), Vector2(2, -5), Vector2(9, -4)]:
		lamp(iso(p.x, p.y) + Vector2(0, -16), Color(1.0, 0.7, 0.35), 1.1, 0.55)
	lamp(iso(5, 1) + Vector2(0, -6), Color(1.0, 0.55, 0.2), 1.6, 0.9)

	# villagers near the fire
	put(world, "resident_farmer_idle_sw", iso(6, 2))
	put(world, "resident_guard_idle_sw", iso(4, 2))

	# forest left and behind
	for n in 260:
		var i := rng.randi_range(-22, 22)
		var j := rng.randi_range(-22, 22)
		if i + j < -8 or (i < -6 and j > 2):
			if absi(j - 2) > 1:
				put(world, "tree_fir_sway" if rng.randf() < 0.6 else "tree", iso(i, j) + Vector2(rng.randi_range(-6, 6), rng.randi_range(-3, 3)))
	for n in 90:
		var i := rng.randi_range(-14, 16)
		var j := rng.randi_range(-14, 16)
		put(world, ["decor_tuft_v0", "decor_tuft_v1", "decor_flower_v1", "decor_flower_v3", "decor_fern", "decor_bush", "rock", "decor_mushroom"][rng.randi_range(0, 7)], iso(i, j) + Vector2(rng.randi_range(-8, 8), rng.randi_range(-4, 4)))

	# the cold mystery: ruins deep in the woods
	put(world, "poi_ruins", iso(-12, -2))
	lamp(iso(-12, -2) + Vector2(0, -10), Color(0.3, 1.0, 0.9), 1.8, 0.6)

	# hero, twice the old size, on the road
	var hero := put(world, "hero_idle_se", iso(0, 2))
	hero.scale = Vector2(2, 2)
	lamp(iso(0, 2) + Vector2(8, -14), Color(1.0, 0.66, 0.32), 1.4, 1.5)

	var cam := Camera2D.new()
	cam.position = iso(3, 0)
	cam.zoom = Vector2(3, 3)
	add_child(cam)

	# soft fog band in the distance (screen space)
	var layer := CanvasLayer.new()
	add_child(layer)
	var fog := TextureRect.new()
	var g := Gradient.new()
	g.set_color(0, Color(0.55, 0.62, 0.8, 0.45))
	g.set_color(1, Color(0.55, 0.62, 0.8, 0.0))
	var gt := GradientTexture2D.new()
	gt.gradient = g
	gt.fill_from = Vector2(0, 0)
	gt.fill_to = Vector2(0, 1)
	fog.texture = gt
	fog.size = Vector2(1600, 360)
	fog.stretch_mode = TextureRect.STRETCH_SCALE
	layer.add_child(fog)

func iso(i: float, j: float) -> Vector2:
	return Vector2((i - j) * 16.0, (i + j) * 8.0)

func put(parent: Node2D, id: String, pos: Vector2) -> Sprite2D:
	var c: Dictionary = cells[id]
	var at := AtlasTexture.new()
	at.atlas = tex[c["atlas"]]
	at.region = Rect2(c["x"], c["y"], c["w"], c["h"])
	var s := Sprite2D.new()
	s.texture = at
	s.centered = false
	s.offset = Vector2(-c["originX"], -c["originY"])
	s.position = pos
	parent.add_child(s)
	if c["atlas"] == "buildings" and tex.has("buildings_emit"):
		var e := Sprite2D.new()
		var et := AtlasTexture.new()
		et.atlas = tex["buildings_emit"]
		et.region = at.region
		e.texture = et
		e.centered = false
		e.offset = s.offset
		var m := CanvasItemMaterial.new()
		m.blend_mode = CanvasItemMaterial.BLEND_MODE_ADD
		m.light_mode = CanvasItemMaterial.LIGHT_MODE_UNSHADED
		e.material = m
		s.add_child(e)
	return s

func lamp(pos: Vector2, color: Color, energy: float, size: float) -> void:
	var l := PointLight2D.new()
	var g := Gradient.new()
	g.set_color(0, Color(1, 1, 1, 1))
	g.set_color(1, Color(1, 1, 1, 0))
	var gt := GradientTexture2D.new()
	gt.gradient = g
	gt.fill = GradientTexture2D.FILL_RADIAL
	gt.fill_from = Vector2(0.5, 0.5)
	gt.fill_to = Vector2(1.0, 0.5)
	gt.width = 128
	gt.height = 128
	l.texture = gt
	l.texture_scale = size
	l.color = color
	l.energy = energy
	l.position = pos
	add_child(l)
