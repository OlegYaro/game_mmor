extends Node3D
# Frame D: the same dusk scene built from free CC0 Quaternius models (village, nature, characters, animations),
# loaded at runtime from assets_src/. Throwaway prototype code.

const SRC := "assets_src/"
const VIL := "village/Medieval Village MegaKit[Standard]/glTF/"
const NAT := "nature/glTF/"
const OUT := "outfits/Modular Character Outfits - Fantasy[Standard]/Exports/glTF (Godot-Unreal)/Outfits/"
const BASE := "base_chars/Universal Base Characters[Standard]/Base Characters/Godot - UE/"
const HAIR := "base_chars/Universal Base Characters[Standard]/Hairstyles/Origin at 0/glTF (Godot)/"
const ANIM := "anims/Universal Animation Library[Standard]/Unreal-Godot/UAL1_Standard.glb"

var cache := {}
var rng := RandomNumberGenerator.new()
var noise := FastNoiseLite.new()
var anim_lib: AnimationLibrary
var root_dir := ""
var cam_xz := Vector2(-4.0, 11.0)
var env_res: Environment
var moon_light: DirectionalLight3D
var chimneys: Array = []
# collision for the playable test: [Vector2 centre, radius] circles and [Transform3D, half extent] boxes
var obstacles: Array = []
var boxes: Array = []

func _ready() -> void:
	rng.seed = 5
	noise.seed = 3
	noise.frequency = 0.05
	root_dir = ProjectSettings.globalize_path("res://") + SRC
	env()
	ground()
	village()
	nature()
	anim_lib = load_anims()
	var hero_pos := Vector3(-1.0, 0, 5.6)
	hero(hero_pos)
	villager("Male_Peasant", Vector3(6.2, 0, 2.6), -2.4, "Idle_Talking_Loop", 0.7)
	villager("Female_Peasant", Vector3(4.6, 0, 3.4), 2.2, "Idle_Loop", 1.3)
	mystery(Vector3(-6, 0, -5))
	var cam := Camera3D.new()
	cam.fov = 45
	cam.position = hero_pos + Vector3(-2.4, 2.6, 4.2)
	add_child(cam)
	cam.look_at(Vector3(3.0, 1.5, -0.5))
	var style := ""
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--style="):
			style = a.substr(8)
	if style != "":
		load("res://style.gd").apply(self, cam, env_res, moon_light, chimneys, style)

# ---------- loading ----------

func scene(path: String) -> PackedScene:
	if cache.has(path):
		return cache[path]
	var doc := GLTFDocument.new()
	var state := GLTFState.new()
	var err := doc.append_from_file(root_dir + path, state)
	if err != OK:
		push_error("cannot load " + path)
		return null
	var node := doc.generate_scene(state)
	var ps := PackedScene.new()
	ps.pack(node)
	cache[path] = ps
	return ps

func put(path: String, pos: Vector3, rot_deg := 0.0, s := 1.0) -> Node3D:
	var n: Node3D = scene(path).instantiate()
	n.position = pos
	n.rotation_degrees.y = rot_deg
	n.scale = Vector3(s, s, s)
	add_child(n)
	return n

func load_anims() -> AnimationLibrary:
	var n: Node = scene(ANIM).instantiate()
	var ap: AnimationPlayer = n.find_child("AnimationPlayer", true, false)
	var lib := AnimationLibrary.new()
	for a in ap.get_animation_list():
		lib.add_animation(a, ap.get_animation(a))
	return lib

func animate(n: Node3D, anim: String, t: float) -> void:
	# The animation tracks address "Armature/Skeleton3D:bone" from the scene root, like every Quaternius character.
	var ap := AnimationPlayer.new()
	n.add_child(ap)
	ap.root_node = NodePath("..")
	ap.add_animation_library("", anim_lib)
	ap.play(anim)
	ap.seek(t, true)
	ap.pause()

# ---------- world ----------

func env() -> void:
	var we := WorldEnvironment.new()
	var e := Environment.new()
	var sky := Sky.new()
	var sm := ProceduralSkyMaterial.new()
	sm.sky_top_color = Color(0.04, 0.06, 0.17)
	sm.sky_horizon_color = Color(0.32, 0.27, 0.42)
	sm.ground_horizon_color = Color(0.18, 0.18, 0.26)
	sm.ground_bottom_color = Color(0.03, 0.04, 0.06)
	sky.sky_material = sm
	e.background_mode = Environment.BG_SKY
	e.sky = sky
	e.ambient_light_source = Environment.AMBIENT_SOURCE_SKY
	e.ambient_light_energy = 0.45
	e.tonemap_mode = Environment.TONE_MAPPER_ACES
	e.tonemap_exposure = 1.15
	e.glow_enabled = true
	e.glow_intensity = 0.8
	e.glow_bloom = 0.1
	e.ssao_enabled = true
	e.ssil_enabled = true
	e.volumetric_fog_enabled = true
	e.volumetric_fog_density = 0.016
	e.volumetric_fog_albedo = Color(0.55, 0.6, 0.8)
	e.volumetric_fog_emission = Color(0.015, 0.02, 0.05)
	e.fog_enabled = true
	e.fog_light_color = Color(0.22, 0.25, 0.4)
	e.fog_density = 0.006
	we.environment = e
	env_res = e
	add_child(we)
	var moon := DirectionalLight3D.new()
	moon.light_color = Color(0.55, 0.65, 1.0)
	moon.light_energy = 0.4
	moon.shadow_enabled = true
	moon.rotation_degrees = Vector3(-35, 150, 0)
	add_child(moon)
	moon_light = moon

func road_dist(x: float, z: float) -> float:
	return absf(z - (x * 0.3 + 5.0))

func ground() -> void:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var n := 100
	var size := 100.0
	var step := size / n
	for i in n:
		for j in n:
			var x0 := -size / 2 + i * step
			var z0 := -size / 2 + j * step
			var quad := [Vector3(x0, 0, z0), Vector3(x0 + step, 0, z0), Vector3(x0 + step, 0, z0 + step), Vector3(x0, 0, z0 + step)]
			for k in [0, 1, 2, 0, 2, 3]:
				var v: Vector3 = quad[k]
				var far := clampf((Vector2(v.x - 3, v.z).length() - 16.0) / 12.0, 0.0, 1.0)
				v.y = noise.get_noise_2d(v.x, v.z) * 2.0 * far + far * 0.8
				var g := 0.5 + noise.get_noise_2d(v.x * 4.0, v.z * 4.0) * 0.3
				var col := Color(0.12 * g + 0.04, 0.3 * g + 0.08, 0.1 * g + 0.03)
				if road_dist(v.x, v.z) < 1.4:
					col = Color(0.36, 0.29, 0.2) * (0.8 + g * 0.4)
				st.set_color(col)
				st.add_vertex(v)
	st.generate_normals()
	var mi := MeshInstance3D.new()
	mi.mesh = st.commit()
	var m := StandardMaterial3D.new()
	m.vertex_color_use_as_albedo = true
	m.roughness = 0.95
	mi.material_override = m
	add_child(mi)

func wall(piece: String, p: Vector3, rot: float) -> void:
	put(VIL + piece + ".gltf", p, rot)

func house(c: Vector3, rot: float, floors: int, style: String, front_door := true) -> void:
	var root := Node3D.new()
	root.position = c
	root.rotation_degrees.y = rot
	add_child(root)
	var sides := [[Vector3(0, 0, 2), 0.0], [Vector3(0, 0, -2), 180.0], [Vector3(2, 0, 0), 90.0], [Vector3(-2, 0, 0), -90.0]]
	for f in floors:
		var y := f * 3.0
		for si in 4:
			var off: Vector3 = sides[si][0]
			var r: float = sides[si][1]
			var along := Vector3(1, 0, 0).rotated(Vector3.UP, deg_to_rad(r))
			for k in [-1, 1]:
				var piece := "Wall_%s_Window_Wide_Round" % style
				if f == 0 and si == 0 and k == -1 and front_door:
					piece = "Wall_%s_Door_Round" % style
				if f == 1:
					piece = "Wall_Plaster_WoodGrid" if k == 1 else "Wall_Plaster_Window_Wide_Flat"
				var n: Node3D = scene(VIL + piece + ".gltf").instantiate()
				n.position = off + along * k + Vector3(0, y, 0)
				n.rotation_degrees.y = r
				root.add_child(n)
				var wf := ""
				if piece.ends_with("Window_Wide_Round"):
					wf = "Window_Wide_Round1"
				elif piece.ends_with("Window_Wide_Flat"):
					wf = "Window_Wide_Flat1"
				if piece.ends_with("Door_Round"):
					var dr: Node3D = scene(VIL + "Door_1_Round.gltf").instantiate()
					dr.position = n.position + along * -0.53
					dr.rotation_degrees.y = r
					root.add_child(dr)
				if wf != "":
					var w: Node3D = scene(VIL + wf + ".gltf").instantiate()
					w.position = n.position
					w.rotation_degrees.y = r
					root.add_child(w)
		for cx in [-2, 2]:
			for cz in [-2, 2]:
				var cn: Node3D = scene(VIL + "Corner_Exterior_Wood.gltf").instantiate()
				cn.position = Vector3(cx, y, cz)
				root.add_child(cn)
	var roof: Node3D = scene(VIL + "Roof_RoundTiles_4x4.gltf").instantiate()
	roof.position = Vector3(0, floors * 3.0, 0)
	root.add_child(roof)
	var ch: Node3D = scene(VIL + "Prop_Chimney.gltf").instantiate()
	ch.position = Vector3(1.0, floors * 3.0, 0.8)
	root.add_child(ch)
	chimneys.append(root.transform * ch.position)
	boxes.append([root.transform, 2.15])
	# warm light inside, shining out of the windows
	for f in floors:
		var l := OmniLight3D.new()
		l.light_color = Color(1.0, 0.6, 0.28)
		l.light_energy = 3.0
		l.omni_range = 7.0
		l.light_volumetric_fog_energy = 1.5
		l.position = Vector3(0, f * 3.0 + 1.6, 0)
		root.add_child(l)
		var glowm := StandardMaterial3D.new()
		glowm.albedo_color = Color(0.35, 0.2, 0.1)
		glowm.emission_enabled = true
		glowm.emission = Color(1.0, 0.55, 0.22)
		glowm.emission_energy_multiplier = 0.9
		var q := MeshInstance3D.new()
		var b := BoxMesh.new()
		b.size = Vector3(3.1, 2.2, 3.1)
		q.mesh = b
		q.material_override = glowm
		q.position = Vector3(0, f * 3.0 + 1.5, 0)
		root.add_child(q)

func village() -> void:
	house(Vector3(7, 0, -1.5), -15, 2, "Plaster")
	house(Vector3(13, 0, 3), -75, 1, "UnevenBrick")
	house(Vector3(4, 0, -9), 8, 2, "UnevenBrick")
	house(Vector3(13.5, 0, -7), -40, 2, "Plaster")
	put(VIL + "Prop_Wagon.gltf", Vector3(2.5, 0, 1.5), 60)
	obstacles.append([Vector2(2.5, 1.5), 1.3])
	obstacles.append([Vector2(4.5, 0.3), 0.6])
	obstacles.append([Vector2(5.6, 3.4), 0.7])
	put(VIL + "Prop_Crate.gltf", Vector3(4.2, 0, 0.6), 20)
	put(VIL + "Prop_Crate.gltf", Vector3(4.8, 0, -0.2), 50, 0.8)
	for k in 7:
		put(VIL + "Prop_WoodenFence_Single.gltf", Vector3(0.5 + k * 2.0, 0, 9.2 + k * 0.6), -16)
	# campfire
	var fp := Vector3(5.6, 0, 3.4)
	for k in 6:
		put(NAT + "Pebble_Round_%d.gltf" % (k % 5 + 1), fp + Vector3(cos(k * 1.05), 0, sin(k * 1.05)) * 0.6, k * 40.0, 1.0)
	for k in 4:
		var lg := MeshInstance3D.new()
		var lm := CylinderMesh.new()
		lm.top_radius = 0.06
		lm.bottom_radius = 0.07
		lm.height = 0.8
		lg.mesh = lm
		var lmat := StandardMaterial3D.new()
		lmat.albedo_color = Color(0.22, 0.13, 0.07)
		lg.material_override = lmat
		lg.position = fp + Vector3(0, 0.12, 0)
		lg.rotation_degrees = Vector3(70, k * 90.0 + 20.0, 0)
		add_child(lg)
	var pr := CPUParticles3D.new()
	pr.amount = 45
	pr.lifetime = 0.9
	pr.preprocess = 2.0
	pr.emission_shape = CPUParticles3D.EMISSION_SHAPE_SPHERE
	pr.emission_sphere_radius = 0.18
	pr.direction = Vector3.UP
	pr.spread = 12.0
	pr.gravity = Vector3(0, 1.2, 0)
	pr.initial_velocity_min = 0.3
	pr.initial_velocity_max = 0.8
	pr.scale_amount_min = 0.6
	pr.scale_amount_max = 1.1
	var curve := Curve.new()
	curve.add_point(Vector2(0, 1))
	curve.add_point(Vector2(1, 0))
	pr.scale_amount_curve = curve
	var grad := Gradient.new()
	grad.set_color(0, Color(1.0, 0.75, 0.3, 0.8))
	grad.set_color(1, Color(0.8, 0.15, 0.02, 0.0))
	pr.color_ramp = grad
	var qm := QuadMesh.new()
	qm.size = Vector2(0.11, 0.16)
	var pmat := StandardMaterial3D.new()
	pmat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	pmat.billboard_mode = BaseMaterial3D.BILLBOARD_ENABLED
	pmat.vertex_color_use_as_albedo = true
	pmat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	pmat.blend_mode = BaseMaterial3D.BLEND_MODE_ADD
	qm.material = pmat
	pr.mesh = qm
	pr.position = fp + Vector3(0, 0.2, 0)
	add_child(pr)
	var fl := OmniLight3D.new()
	fl.light_color = Color(1, 0.55, 0.22)
	fl.light_energy = 4.0
	fl.omni_range = 10.0
	fl.shadow_enabled = true
	fl.light_volumetric_fog_energy = 2.0
	fl.position = fp + Vector3(0, 1.0, 0)
	add_child(fl)

func nature() -> void:
	var trees := ["Pine_1", "Pine_2", "Pine_3", "Pine_4", "Pine_5", "CommonTree_1", "CommonTree_2", "CommonTree_3", "TwistedTree_1", "DeadTree_2"]
	for n in 260:
		var x := rng.randf_range(-48, 48)
		var z := rng.randf_range(-48, 30)
		if Vector2(x - 8, z + 2).length() < 15 or road_dist(x, z) < 3.5:
			continue
		var far := clampf((Vector2(x - 3, z).length() - 16.0) / 12.0, 0.0, 1.0)
		var y := noise.get_noise_2d(x, z) * 2.0 * far + far * 0.8
		if Vector2(x - cam_xz.x, z - cam_xz.y).length() < 9.0:
			continue
		var t: String = trees[rng.randi_range(0, 4)] if rng.randf() < 0.7 else trees[rng.randi_range(5, 9)]
		var ts := 0.45 if t.begins_with("Twisted") else (0.7 if t.begins_with("Dead") else 1.0)
		put(NAT + t + ".gltf", Vector3(x, y, z), rng.randf_range(0, 360), ts * rng.randf_range(0.85, 1.3))
		obstacles.append([Vector2(x, z), 0.45])
	var small := ["Grass_Common_Short", "Grass_Common_Tall", "Grass_Wispy_Tall", "Bush_Common", "Bush_Common_Flowers", "Fern_1", "Flower_3_Group", "Flower_4_Group", "Rock_Medium_1", "Mushroom_Common", "Plant_1", "Clover_1"]
	for n in 420:
		var x := rng.randf_range(-14, 20)
		var z := rng.randf_range(-12, 16)
		if road_dist(x, z) < 1.6:
			continue
		if Vector2(x - cam_xz.x, z - cam_xz.y).length() < 4.0:
			continue
		var it: String = small[rng.randi_range(0, small.size() - 1)]
		var sc := 0.45
		if it.begins_with("Fern"):
			sc = 0.12
		elif it.begins_with("Rock"):
			sc = 0.35
		elif it.begins_with("Bush"):
			sc = 0.6
		put(NAT + it + ".gltf", Vector3(x, 0, z), rng.randf_range(0, 360), sc * rng.randf_range(0.8, 1.3))
	for k in 18:
		var x := -12.0 + k * 1.6
		put(NAT + "RockPath_Round_Small_%d.gltf" % (k % 3 + 1), Vector3(x, 0.01, x * 0.3 + 5.0 + rng.randf_range(-0.6, 0.6)), rng.randf_range(0, 360), 0.7)

# ---------- people ----------

func character(outfit: String, pos: Vector3, rot: float) -> Node3D:
	var root := Node3D.new()
	root.position = pos
	root.rotation_degrees.y = rot
	add_child(root)
	var body: Node3D = scene(BASE + ("Superhero_Female_FullBody.gltf" if outfit.begins_with("Female") else "Superhero_Male_FullBody.gltf")).instantiate()
	root.add_child(body)
	var clothes: Node3D = scene(OUT + outfit + ".gltf").instantiate()
	root.add_child(clothes)
	# keep only the head of the base body: the rest pokes through the clothes
	for mi in body.find_children("*", "MeshInstance3D", true, false):
		if String(mi.name).begins_with("Superhero") or String(mi.name).begins_with("SuperHero"):
			head_only(mi, outfit.contains("Ranger"))
	return root

var head_cache := {}

func head_only(mi: MeshInstance3D, hooded := false) -> void:
	var src := mi.mesh
	var key := [src, hooded]
	if head_cache.has(key):
		mi.mesh = head_cache[key]
		return
	var sk: Skeleton3D = mi.get_node(mi.skeleton)
	var skin := mi.skin
	var keep_bone := {}
	for b in skin.get_bind_count():
		var bn := skin.get_bind_name(b)
		var bi := skin.get_bind_bone(b) if bn == "" else sk.find_bone(bn)
		var name := sk.get_bone_name(bi).to_lower() if bi >= 0 else ""
		var bodyish := false
		for part in ["spine", "pelvis", "clavicle", "arm", "hand", "thigh", "calf", "foot", "ball", "root", "index", "middle", "ring", "pinky", "thumb", "leg", "toe"]:
			if name.contains(part):
				bodyish = true
		keep_bone[b] = not bodyish
	var out := ArrayMesh.new()
	for si in src.get_surface_count():
		var arr: Array = src.surface_get_arrays(si)
		var bones: PackedInt32Array = arr[Mesh.ARRAY_BONES]
		var weights: PackedFloat32Array = arr[Mesh.ARRAY_WEIGHTS]
		var idx: PackedInt32Array = arr[Mesh.ARRAY_INDEX]
		var per := bones.size() / (arr[Mesh.ARRAY_VERTEX] as PackedVector3Array).size()
		var head_v := PackedByteArray()
		head_v.resize(bones.size() / per)
		for v in head_v.size():
			var w := 0.0
			for k in per:
				if keep_bone.get(bones[v * per + k], false):
					w += weights[v * per + k]
			head_v[v] = 1 if (w > 0.5) else 0
		# under a hood the crown of the skull would poke through the cloth: cut it off in bind pose
		var verts: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
		if hooded:
			var top := -1e9
			for v in verts.size():
				if head_v[v] == 1:
					top = maxf(top, verts[v].y)
			for v in verts.size():
				if verts[v].y > top - 0.1:
					head_v[v] = 0
		var nidx := PackedInt32Array()
		for t in range(0, idx.size(), 3):
			if head_v[idx[t]] == 1 and head_v[idx[t + 1]] == 1 and head_v[idx[t + 2]] == 1:
				nidx.append(idx[t])
				nidx.append(idx[t + 1])
				nidx.append(idx[t + 2])
		arr[Mesh.ARRAY_INDEX] = nidx
		# the female body carries extra custom channels the rebuilt surface does not declare: drop them
		for ci in [Mesh.ARRAY_CUSTOM0, Mesh.ARRAY_CUSTOM1, Mesh.ARRAY_CUSTOM2, Mesh.ARRAY_CUSTOM3]:
			arr[ci] = null
		var fmt: int = src.surface_get_format(si)
		out.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arr, [], {}, fmt & Mesh.ARRAY_FLAG_USE_8_BONE_WEIGHTS)
		out.surface_set_material(si, src.surface_get_material(si) if src.surface_get_material(si) != null else mi.get_active_material(si))
	head_cache[key] = out
	mi.mesh = out

func hair(c: Node3D, style: String, col := Color(0.16, 0.1, 0.06)) -> void:
	# hairstyles exported with their origin at the world origin in bind pose: hang them on the head bone
	var body: Node3D = c.get_child(0)
	var sk: Skeleton3D = body.find_child("Skeleton3D", true, false)
	var hb := sk.find_bone("Head")
	if hb < 0:
		hb = sk.find_bone("head")
	var att := BoneAttachment3D.new()
	sk.add_child(att)
	att.bone_idx = hb
	var h: Node3D = scene(HAIR + style + ".gltf").instantiate()
	att.add_child(h)
	h.transform = sk.get_bone_global_rest(hb).affine_inverse()
	var m := StandardMaterial3D.new()
	m.albedo_color = col
	m.roughness = 0.7
	for mi in h.find_children("*", "MeshInstance3D", true, false):
		(mi as MeshInstance3D).material_override = m

func villager(outfit: String, pos: Vector3, rot: float, anim: String, t: float) -> void:
	var c := character(outfit, pos, rad_to_deg(rot))
	for part in c.get_children():
		animate(part, anim, t)

func hero(pos: Vector3) -> void:
	var c := character("Male_Ranger", pos, 35)
	for part in c.get_children():
		animate(part, "Idle_Torch_Loop", 0.8)
	# the clay pot with embers, carried in the hand
	var sk: Skeleton3D = c.get_child(1).find_child("Skeleton3D", true, false)
	var att := BoneAttachment3D.new()
	sk.add_child(att)
	att.bone_name = "hand_l"
	var pot := MeshInstance3D.new()
	var ps := CylinderMesh.new()
	ps.top_radius = 0.09
	ps.bottom_radius = 0.07
	ps.height = 0.16
	pot.mesh = ps
	var pm := StandardMaterial3D.new()
	pm.albedo_color = Color(0.42, 0.25, 0.15)
	pot.material_override = pm
	att.add_child(pot)
	var coal := MeshInstance3D.new()
	var cs := SphereMesh.new()
	cs.radius = 0.075
	cs.height = 0.05
	coal.mesh = cs
	var cm := StandardMaterial3D.new()
	cm.albedo_color = Color(1, 0.45, 0.1)
	cm.emission_enabled = true
	cm.emission = Color(1, 0.42, 0.1)
	cm.emission_energy_multiplier = 6.0
	coal.material_override = cm
	coal.position = Vector3(0, 0.07, 0)
	att.add_child(coal)
	var l := OmniLight3D.new()
	l.light_color = Color(1.0, 0.58, 0.28)
	l.light_energy = 3.0
	l.omni_range = 7.5
	l.light_volumetric_fog_energy = 2.0
	l.position = Vector3(0, 0.35, 0)
	att.add_child(l)

func mystery(p: Vector3) -> void:
	var s := put(NAT + "Rock_Medium_2.gltf", p, 30, 0.8)
	var l := OmniLight3D.new()
	l.light_color = Color(0.3, 1.0, 0.9)
	l.light_energy = 3.0
	l.omni_range = 9.0
	l.light_volumetric_fog_energy = 3.0
	l.position = p + Vector3(0, 2.0, 1.5)
	add_child(l)
	var rune := MeshInstance3D.new()
	var rb := SphereMesh.new()
	rb.radius = 0.18
	rb.height = 0.36
	rune.mesh = rb
	var m := StandardMaterial3D.new()
	m.albedo_color = Color(0.3, 1, 0.9)
	m.emission_enabled = true
	m.emission = Color(0.3, 1, 0.9)
	m.emission_energy_multiplier = 8.0
	rune.material_override = m
	rune.position = p + Vector3(0, 1.6, 1.0)
	add_child(rune)
