extends Node3D
# Frame C: simple 3D built only from primitives (no downloaded models), to show what real light,
# shadows, volumetric fog and glow give. The hero here is a toy; ready-made models would replace it.

var rng := RandomNumberGenerator.new()
var noise := FastNoiseLite.new()

func _ready() -> void:
	rng.seed = 11
	noise.seed = 3
	noise.frequency = 0.04
	env()
	ground()
	village()
	forest()
	hero(Vector3(-1.5, 0, 4.0))
	mystery(Vector3(-16, 0, -14))
	var cam := Camera3D.new()
	cam.fov = 42
	cam.position = Vector3(-6.0, 7.5, 14.0)
	add_child(cam)
	cam.look_at(Vector3(1.5, 0.8, 0.0))

func h(x: float, z: float) -> float:
	var d := Vector2(x, z).length()
	var flat := clampf((d - 14.0) / 10.0, 0.0, 1.0)
	return noise.get_noise_2d(x, z) * 2.5 * flat + flat * 1.2

func mat(c: Color, rough := 0.9) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.albedo_color = c
	m.roughness = rough
	return m

func glow(c: Color, e: float) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.albedo_color = c
	m.emission_enabled = true
	m.emission = c
	m.emission_energy_multiplier = e
	return m

func box(p: Vector3, s: Vector3, m: Material, rot := 0.0) -> MeshInstance3D:
	var mi := MeshInstance3D.new()
	var b := BoxMesh.new()
	b.size = s
	mi.mesh = b
	mi.material_override = m
	mi.position = p
	mi.rotation.y = rot
	add_child(mi)
	return mi

func light(p: Vector3, c: Color, e: float, r: float, shadow := false) -> void:
	var l := OmniLight3D.new()
	l.position = p
	l.light_color = c
	l.light_energy = e
	l.omni_range = r
	l.shadow_enabled = shadow
	l.light_volumetric_fog_energy = 1.5
	add_child(l)

func env() -> void:
	var we := WorldEnvironment.new()
	var e := Environment.new()
	var sky := Sky.new()
	var sm := ProceduralSkyMaterial.new()
	sm.sky_top_color = Color(0.05, 0.08, 0.2)
	sm.sky_horizon_color = Color(0.35, 0.3, 0.45)
	sm.ground_horizon_color = Color(0.2, 0.2, 0.28)
	sm.ground_bottom_color = Color(0.03, 0.04, 0.06)
	sky.sky_material = sm
	e.background_mode = Environment.BG_SKY
	e.sky = sky
	e.ambient_light_source = Environment.AMBIENT_SOURCE_SKY
	e.ambient_light_energy = 0.35
	e.tonemap_mode = Environment.TONE_MAPPER_ACES
	e.tonemap_exposure = 1.1
	e.glow_enabled = true
	e.glow_intensity = 0.9
	e.glow_bloom = 0.15
	e.ssao_enabled = true
	e.volumetric_fog_enabled = true
	e.volumetric_fog_density = 0.018
	e.volumetric_fog_albedo = Color(0.55, 0.6, 0.8)
	e.volumetric_fog_emission = Color(0.02, 0.03, 0.06)
	e.fog_enabled = true
	e.fog_light_color = Color(0.25, 0.28, 0.42)
	e.fog_density = 0.006
	we.environment = e
	add_child(we)
	var moon := DirectionalLight3D.new()
	moon.light_color = Color(0.55, 0.65, 1.0)
	moon.light_energy = 0.35
	moon.shadow_enabled = true
	moon.rotation_degrees = Vector3(-35, 140, 0)
	add_child(moon)

func ground() -> void:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var n := 90
	var size := 90.0
	var step := size / n
	for i in n:
		for j in n:
			var x0 := -size / 2 + i * step
			var z0 := -size / 2 + j * step
			var quad := [Vector3(x0, 0, z0), Vector3(x0 + step, 0, z0), Vector3(x0 + step, 0, z0 + step), Vector3(x0, 0, z0 + step)]
			for k in [0, 1, 2, 0, 2, 3]:
				var v: Vector3 = quad[k]
				v.y = h(v.x, v.z)
				var road := absf(v.z - v.x * 0.35 - 3.0) < 1.3
				var g := 0.5 + noise.get_noise_2d(v.x * 3.0, v.z * 3.0) * 0.25
				var col := Color(0.10 * g + 0.03, 0.26 * g + 0.06, 0.09 * g + 0.03)
				if road:
					col = Color(0.42, 0.33, 0.22) * (0.85 + g * 0.3)
				st.set_color(col)
				st.add_vertex(v)
	st.generate_normals()
	var mi := MeshInstance3D.new()
	mi.mesh = st.commit()
	var m := mat(Color.WHITE)
	m.vertex_color_use_as_albedo = true
	mi.material_override = m
	add_child(mi)

func house(p: Vector3, rot: float, w: float, d: float) -> void:
	var wall := mat(Color(0.36, 0.24, 0.15))
	var root := Node3D.new()
	root.position = p
	root.rotation.y = rot
	add_child(root)
	var walls := MeshInstance3D.new()
	var b := BoxMesh.new()
	b.size = Vector3(w, 2.2, d)
	walls.mesh = b
	walls.material_override = wall
	walls.position.y = 1.1
	root.add_child(walls)
	var roof := MeshInstance3D.new()
	var pr := PrismMesh.new()
	pr.size = Vector3(w + 0.8, 1.8, d + 0.6)
	roof.mesh = pr
	roof.material_override = mat(Color(0.62, 0.5, 0.22))
	roof.position.y = 3.1
	root.add_child(roof)
	var ch := MeshInstance3D.new()
	var cb := BoxMesh.new()
	cb.size = Vector3(0.5, 1.4, 0.5)
	ch.mesh = cb
	ch.material_override = mat(Color(0.4, 0.38, 0.36))
	ch.position = Vector3(w * 0.25, 3.6, 0)
	root.add_child(ch)
	for sx in [-0.25, 0.25]:
		var win := MeshInstance3D.new()
		var wb := BoxMesh.new()
		wb.size = Vector3(0.55, 0.55, 0.05)
		win.mesh = wb
		win.material_override = glow(Color(1.0, 0.62, 0.25), 4.0)
		win.position = Vector3(w * sx, 1.3, d / 2 + 0.01)
		root.add_child(win)
	var door := MeshInstance3D.new()
	var db := BoxMesh.new()
	db.size = Vector3(0.8, 1.5, 0.05)
	door.mesh = db
	door.material_override = mat(Color(0.25, 0.16, 0.1))
	door.position = Vector3(0, 0.75, d / 2 + 0.02)
	root.add_child(door)
	var l := OmniLight3D.new()
	l.light_color = Color(1.0, 0.6, 0.3)
	l.light_energy = 2.0
	l.omni_range = 5.0
	l.light_volumetric_fog_energy = 2.0
	l.position = Vector3(0, 1.3, d / 2 + 0.8)
	root.add_child(l)

func village() -> void:
	house(Vector3(6, 0, -2), deg_to_rad(-20), 4.0, 3.2)
	house(Vector3(11, 0, 2), deg_to_rad(-70), 3.6, 3.0)
	house(Vector3(3, 0, -8), deg_to_rad(10), 4.4, 3.4)
	house(Vector3(12, 0, -6), deg_to_rad(-40), 3.4, 3.0)
	# palisade posts
	for a in range(0, 360, 7):
		var r := 11.0
		var c := Vector3(8, 0, -3)
		var p := c + Vector3(cos(deg_to_rad(a)) * r, 0, sin(deg_to_rad(a)) * r * 0.8)
		if (a > 150 and a < 200) or (a > 20 and a < 150):
			continue
		var post := MeshInstance3D.new()
		var cy := CylinderMesh.new()
		cy.top_radius = 0.12
		cy.bottom_radius = 0.16
		cy.height = 2.2 + rng.randf() * 0.4
		post.mesh = cy
		post.material_override = mat(Color(0.33, 0.24, 0.16))
		post.position = p + Vector3(0, cy.height / 2, 0)
		add_child(post)
	# campfire in the middle
	var fp := Vector3(7, 0, 1.5)
	for i in 5:
		box(fp + Vector3(0, 0.12, 0), Vector3(1.0, 0.15, 0.15), mat(Color(0.25, 0.15, 0.08)), i * 0.6)
	var fire := MeshInstance3D.new()
	var fc := CylinderMesh.new()
	fc.top_radius = 0.0
	fc.bottom_radius = 0.35
	fc.height = 0.9
	fire.mesh = fc
	fire.material_override = glow(Color(1.0, 0.5, 0.15), 8.0)
	fire.position = fp + Vector3(0, 0.55, 0)
	add_child(fire)
	light(fp + Vector3(0, 1.0, 0), Color(1.0, 0.55, 0.2), 4.0, 9.0, true)
	# villagers by the fire
	for p in [fp + Vector3(1.3, 0, 0.6), fp + Vector3(-1.2, 0, 0.8)]:
		person(p, Color(0.45, 0.4, 0.32), Color(0.3, 0.3, 0.32))

func forest() -> void:
	var trunk := mat(Color(0.25, 0.17, 0.1))
	var needles := [mat(Color(0.08, 0.2, 0.12)), mat(Color(0.1, 0.24, 0.14)), mat(Color(0.06, 0.17, 0.11))]
	for n in 420:
		var x := rng.randf_range(-44, 44)
		var z := rng.randf_range(-44, 30)
		if Vector2(x - 6, z + 2).length() < 16 or absf(z - x * 0.35 - 3.0) < 3.0:
			continue
		var y := h(x, z)
		var s := rng.randf_range(0.8, 1.6)
		var t := MeshInstance3D.new()
		var tc := CylinderMesh.new()
		tc.top_radius = 0.15 * s
		tc.bottom_radius = 0.22 * s
		tc.height = 1.2 * s
		t.mesh = tc
		t.material_override = trunk
		t.position = Vector3(x, y + 0.6 * s, z)
		add_child(t)
		for k in 3:
			var c := MeshInstance3D.new()
			var cm := CylinderMesh.new()
			cm.top_radius = 0.0
			cm.bottom_radius = (1.6 - k * 0.4) * s
			cm.height = 2.0 * s
			cm.radial_segments = 7
			c.mesh = cm
			c.material_override = needles[rng.randi_range(0, 2)]
			c.position = Vector3(x, y + (1.6 + k * 1.1) * s, z)
			add_child(c)

func person(p: Vector3, cloth: Color, legs: Color) -> Node3D:
	var root := Node3D.new()
	root.position = p
	add_child(root)
	var body := MeshInstance3D.new()
	var cap := CapsuleMesh.new()
	cap.radius = 0.28
	cap.height = 1.2
	body.mesh = cap
	body.material_override = mat(cloth)
	body.position.y = 1.0
	root.add_child(body)
	var head := MeshInstance3D.new()
	var sp := SphereMesh.new()
	sp.radius = 0.2
	sp.height = 0.4
	head.mesh = sp
	head.material_override = mat(Color(0.85, 0.66, 0.52))
	head.position.y = 1.8
	root.add_child(head)
	for sx in [-0.12, 0.12]:
		var leg := MeshInstance3D.new()
		var lc := CapsuleMesh.new()
		lc.radius = 0.1
		lc.height = 0.7
		leg.mesh = lc
		leg.material_override = mat(legs)
		leg.position = Vector3(sx, 0.35, 0)
		root.add_child(leg)
	return root

func hero(p: Vector3) -> void:
	var root := person(p, Color(0.35, 0.3, 0.26), Color(0.2, 0.18, 0.16))
	root.rotation.y = deg_to_rad(-60)
	root.scale = Vector3(1.1, 1.1, 1.1)
	var cloak := MeshInstance3D.new()
	var pm := PrismMesh.new()
	pm.size = Vector3(0.9, 1.5, 0.25)
	cloak.mesh = pm
	cloak.material_override = mat(Color(0.45, 0.12, 0.1))
	cloak.position = Vector3(0, 1.05, -0.22)
	root.add_child(cloak)
	var hood := MeshInstance3D.new()
	var hs := SphereMesh.new()
	hs.radius = 0.24
	hs.height = 0.4
	hood.mesh = hs
	hood.material_override = mat(Color(0.42, 0.11, 0.09))
	hood.position = Vector3(0, 1.88, -0.06)
	root.add_child(hood)
	var sword := MeshInstance3D.new()
	var sb := BoxMesh.new()
	sb.size = Vector3(0.06, 1.1, 0.03)
	sword.mesh = sb
	sword.material_override = mat(Color(0.7, 0.72, 0.75), 0.3)
	sword.position = Vector3(0.15, 1.3, -0.32)
	sword.rotation.z = deg_to_rad(25)
	root.add_child(sword)
	var pot := MeshInstance3D.new()
	var ps := SphereMesh.new()
	ps.radius = 0.17
	ps.height = 0.3
	pot.mesh = ps
	pot.material_override = mat(Color(0.45, 0.28, 0.18))
	pot.position = Vector3(0.38, 0.95, 0.05)
	root.add_child(pot)
	var coal := MeshInstance3D.new()
	var cs := SphereMesh.new()
	cs.radius = 0.11
	cs.height = 0.12
	coal.mesh = cs
	coal.material_override = glow(Color(1.0, 0.45, 0.12), 10.0)
	coal.position = Vector3(0.38, 1.08, 0.05)
	root.add_child(coal)
	var l := OmniLight3D.new()
	l.light_color = Color(1.0, 0.58, 0.28)
	l.light_energy = 3.0
	l.omni_range = 7.0
	l.shadow_enabled = false
	l.light_volumetric_fog_energy = 2.0
	l.position = Vector3(0.5, 1.6, 0.5)
	root.add_child(l)

func mystery(p: Vector3) -> void:
	p.y = h(p.x, p.z)
	var stone := box(p + Vector3(0, 1.4, 0), Vector3(1.0, 2.8, 0.5), mat(Color(0.45, 0.47, 0.5)), 0.4)
	var rune := MeshInstance3D.new()
	var rb := BoxMesh.new()
	rb.size = Vector3(0.4, 0.4, 0.02)
	rune.mesh = rb
	rune.material_override = glow(Color(0.3, 1.0, 0.9), 6.0)
	rune.position = Vector3(0, 0.3, 0.26)
	stone.add_child(rune)
	light(p + Vector3(0, 1.8, 1.0), Color(0.3, 1.0, 0.9), 3.0, 8.0)
