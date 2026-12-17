extends "res://frame_d.gd"
# Playable test: the dusk village from frame D, a hero with a sword, a third-person camera and a few bandits.
# Throwaway prototype code: everything lives here, no physics engine (circles and boxes pushed apart by hand).

const SWORD_ROT := Vector3(180, 0, 0)
const AUD := "../../src/Game/audio/"
const FONT := "../../src/Game/art/fonts/AlegreyaSans-Bold.ttf"

class Fighter:
	var root: Node3D
	var aps: Array = []
	var sword_mat: StandardMaterial3D
	var hp := 100.0
	var max_hp := 100.0
	var stamina := 100.0
	var state := "idle"
	var t := 0.0
	var dur := 0.0
	var anim := ""
	var facing := 0.0
	var push := Vector3.ZERO
	var combo := 0
	var queued := false
	var hit_done := false
	var strike_from := 0.0
	var strike_to := 0.0
	var seg_end := 0.0
	var dmg := 0.0
	var cooldown := 0.0
	var aggro := false
	var strafe := 1.0
	var radius := 0.4
	var bar_show := 0.0

# The sword clip holds two swings: a forward cut (0.0-0.62 s, blade fastest at 0.33-0.50) and a return cut (0.72-1.22 s).
const SWINGS := [
	{"from": 0.0, "to": 0.62, "hit_a": 0.30, "hit_b": 0.52, "speed": 1.45, "dmg": 26.0, "lunge": 2.0},
	{"from": 0.72, "to": 1.22, "hit_a": 0.80, "hit_b": 1.00, "speed": 1.45, "dmg": 26.0, "lunge": 2.0},
	{"from": 0.0, "to": 0.70, "hit_a": 0.32, "hit_b": 0.55, "speed": 1.05, "dmg": 48.0, "lunge": 4.0},
]

var player: Fighter
var enemies: Array = []
var cam: Camera3D
var cam_yaw := 0.6
var cam_pitch := -0.32
var cam_pivot := Vector3.ZERO
var shake := 0.0
var hurt_flash := 0.0
var ui: Control
var font: Font
var sfx := {}
var players_pool: Array = []
var step_t := 0.0
var auto := false
var auto_t := 0.0
var shot_n := 0
var fps_acc := 0.0
var fps_frames := 0
var fps_text := ""
var message := ""
var wave := 0

func _ready() -> void:
	rng.seed = 5
	noise.seed = 3
	noise.frequency = 0.05
	cam_xz = Vector2(-3, 10)
	root_dir = ProjectSettings.globalize_path("res://") + SRC
	auto = "--auto" in OS.get_cmdline_user_args()
	env()
	ground()
	village()
	nature()
	mystery(Vector3(-6, 0, -5))
	tune_performance()
	anim_lib = load_anims()
	for n in anim_lib.get_animation_list():
		if n.ends_with("_Loop") or n == "Sword_Idle":
			anim_lib.get_animation(n).loop_mode = Animation.LOOP_LINEAR
	load_audio()
	player = make_fighter("Male_Ranger", Vector3(-3, 0, 9), false)
	player.facing = deg_to_rad(150)
	player.max_hp = 120
	player.hp = 120
	var l := OmniLight3D.new()
	l.light_color = Color(1.0, 0.62, 0.3)
	l.light_energy = 1.6
	l.omni_range = 6.0
	l.position = Vector3(0.4, 1.4, 0.4)
	player.root.add_child(l)
	spawn_wave()
	cam = Camera3D.new()
	cam.fov = 60
	cam.far = 200
	add_child(cam)
	cam_pivot = player.root.position + Vector3(0, 1.5, 0)
	ui = Control.new()
	ui.set_anchors_preset(Control.PRESET_FULL_RECT)
	ui.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var layer := CanvasLayer.new()
	add_child(layer)
	layer.add_child(ui)
	ui.draw.connect(draw_ui)
	var ff := FontFile.new()
	ff.load_dynamic_font(ProjectSettings.globalize_path("res://") + FONT)
	font = ff
	if not auto:
		Input.mouse_mode = Input.MOUSE_MODE_CAPTURED
	loop_sound("amb_night", -12.0)

# ---------- setup ----------

func tune_performance() -> void:
	# SSIL is the costliest effect and adds little at night; shadows only near the camera; far small things culled
	env_res.ssil_enabled = false
	env_res.ssao_enabled = "--ssao" in OS.get_cmdline_user_args()
	env_res.volumetric_fog_length = 40.0
	moon_light.directional_shadow_max_distance = 35.0
	moon_light.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_2_SPLITS
	for gi in find_children("*", "GeometryInstance3D", true, false):
		var g := gi as GeometryInstance3D
		var r := g.get_aabb().size.length()
		if r < 3.0:
			g.visibility_range_end = 35.0
			g.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		elif r < 12.0:
			g.visibility_range_end = 80.0

func ground_h(x: float, z: float) -> float:
	var far := clampf((Vector2(x - 3, z).length() - 16.0) / 12.0, 0.0, 1.0)
	return noise.get_noise_2d(x, z) * 2.0 * far + far * 0.8

func make_fighter(outfit: String, pos: Vector3, enemy: bool) -> Fighter:
	var f := Fighter.new()
	f.root = character(outfit, pos, 0)
	for part in f.root.get_children():
		var ap := AnimationPlayer.new()
		part.add_child(ap)
		ap.root_node = NodePath("..")
		ap.add_animation_library("", anim_lib)
		f.aps.append(ap)
		if enemy:
			# a darker, colder cloth so bandits read apart from the hero
			var ov := StandardMaterial3D.new()
			ov.albedo_color = Color(0.55, 0.5, 0.62)
			ov.blend_mode = BaseMaterial3D.BLEND_MODE_MUL
			ov.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
			for mi in part.find_children("*", "MeshInstance3D", true, false):
				(mi as MeshInstance3D).material_overlay = ov
	f.sword_mat = attach_sword(f.root.get_child(0))
	play(f, "Sword_Idle")
	return f

func attach_sword(body: Node3D, rot := SWORD_ROT) -> StandardMaterial3D:
	var sk: Skeleton3D = body.find_child("Skeleton3D", true, false)
	var att := BoneAttachment3D.new()
	sk.add_child(att)
	att.bone_name = "hand_r"
	var holder := Node3D.new()
	att.add_child(holder)
	holder.position = Vector3(0.0, 0.09, 0.02)
	holder.rotation_degrees = rot
	var steel := StandardMaterial3D.new()
	steel.albedo_color = Color(0.75, 0.77, 0.8)
	steel.metallic = 0.9
	steel.roughness = 0.28
	steel.emission_enabled = true
	steel.emission = Color(0, 0, 0)
	var wood := StandardMaterial3D.new()
	wood.albedo_color = Color(0.25, 0.14, 0.08)
	var parts := [
		[Vector3(0.035, 0.2, 0.035), Vector3(0, 0, 0), wood],
		[Vector3(0.22, 0.035, 0.05), Vector3(0, 0.11, 0), steel],
		[Vector3(0.055, 0.85, 0.012), Vector3(0, 0.55, 0), steel],
		[Vector3(0.06, 0.06, 0.06), Vector3(0, -0.11, 0), steel],
	]
	for p in parts:
		var mi := MeshInstance3D.new()
		var b := BoxMesh.new()
		b.size = p[0]
		mi.mesh = b
		mi.position = p[1]
		mi.material_override = p[2]
		holder.add_child(mi)
	return steel

func spawn_wave() -> void:
	for e in enemies:
		e.root.queue_free()
	enemies.clear()
	wave += 1
	var spots := [
		["Male_Peasant", Vector3(4.6, 0, 5.0), "Hair_Beard"], ["Female_Ranger", Vector3(7.0, 0, 2.2), ""],
		["Male_Peasant", Vector3(-7.5, 0, -3.0), "Hair_Long"], ["Female_Peasant", Vector3(-4.5, 0, -6.5), "Hair_Buns"], ["Male_Ranger", Vector3(-8.5, 0, -6.5), ""],
	]
	for s in spots:
		var e := make_fighter(s[0], s[1], true)
		if s[2] != "":
			hair(e.root, s[2], Color(0.25, 0.09, 0.04) if s[2] == "Hair_Beard" else Color(0.1, 0.07, 0.05))
			if s[2] == "Hair_Beard":
				hair(e.root, "Hair_Buzzed", Color(0.25, 0.09, 0.04))
		e.facing = rng.randf_range(0, TAU)
		e.max_hp = 70.0 + wave * 10.0
		e.hp = e.max_hp
		e.strafe = 1.0 if rng.randf() < 0.5 else -1.0
		play(e, "Idle_Loop" if s[1].x > 0 else "Sword_Idle", 1.0, rng.randf_range(0, 2))
		enemies.append(e)
	message = ""

func load_audio() -> void:
	var base := ProjectSettings.globalize_path("res://") + AUD
	for n in ["blow_thud_1", "blow_thud_2", "blow_thud_3", "sword_clash_1", "sword_clash_2", "sword_clash_3",
			"step_grass_1", "step_grass_2", "step_grass_3", "step_grass_4", "battle_cry_1", "battle_cry_2",
			"amb_night", "fire_loop", "wolf_howl", "stinger_victory", "party_defeat"]:
		var s := AudioStreamOggVorbis.load_from_file(base + n + ".ogg")
		if s != null:
			sfx[n] = s
	for i in 8:
		var p := AudioStreamPlayer.new()
		add_child(p)
		players_pool.append(p)
	var fire := AudioStreamPlayer3D.new()
	var fs: AudioStreamOggVorbis = sfx.get("fire_loop")
	if fs != null:
		fs.loop = true
		fire.stream = fs
		fire.position = Vector3(5.6, 0.5, 3.4)
		fire.unit_size = 4.0
		fire.volume_db = -4.0
		add_child(fire)
		fire.play()

func sound(n: String, vol := 0.0, pitch_var := 0.1) -> void:
	if not sfx.has(n):
		return
	for p in players_pool:
		if not p.playing:
			p.stream = sfx[n]
			p.volume_db = vol
			p.pitch_scale = 1.0 + rng.randf_range(-pitch_var, pitch_var)
			p.play()
			return

func loop_sound(n: String, vol: float) -> void:
	if not sfx.has(n):
		return
	var s: AudioStreamOggVorbis = sfx[n]
	s.loop = true
	var p := AudioStreamPlayer.new()
	p.stream = s
	p.volume_db = vol
	add_child(p)
	p.play()

# ---------- animation ----------

func play(f: Fighter, n: String, speed := 1.0, from := 0.0, blend := 0.12) -> void:
	for ap in f.aps:
		ap.play(n, blend, speed)
		if from > 0.0:
			ap.seek(from, true)
	f.anim = n

func loop_anim(f: Fighter, n: String, speed := 1.0) -> void:
	if f.anim != n:
		play(f, n, speed, 0.0, 0.18)
	for ap in f.aps:
		ap.speed_scale = speed

func anim_pos(f: Fighter) -> float:
	return f.aps[0].current_animation_position

# ---------- input ----------

func _input(ev: InputEvent) -> void:
	if ev is InputEventMouseMotion and Input.mouse_mode == Input.MOUSE_MODE_CAPTURED:
		cam_yaw -= ev.relative.x * 0.0035
		cam_pitch = clampf(cam_pitch - ev.relative.y * 0.0035, -1.1, 0.35)
	elif ev is InputEventMouseButton and ev.pressed:
		if Input.mouse_mode != Input.MOUSE_MODE_CAPTURED:
			Input.mouse_mode = Input.MOUSE_MODE_CAPTURED
		elif ev.button_index == MOUSE_BUTTON_LEFT:
			press_attack()
	elif ev is InputEventKey and ev.pressed and not ev.echo:
		match ev.keycode:
			KEY_SPACE:
				press_roll()
			KEY_ESCAPE:
				Input.mouse_mode = Input.MOUSE_MODE_VISIBLE
			KEY_R:
				restart()
			KEY_F11:
				var w := get_window()
				w.mode = Window.MODE_WINDOWED if w.mode == Window.MODE_FULLSCREEN else Window.MODE_FULLSCREEN

func move_input() -> Vector2:
	if auto:
		return auto_move
	var v := Vector2.ZERO
	if Input.is_key_pressed(KEY_W): v.y -= 1
	if Input.is_key_pressed(KEY_S): v.y += 1
	if Input.is_key_pressed(KEY_A): v.x -= 1
	if Input.is_key_pressed(KEY_D): v.x += 1
	return v.normalized()

func world_dir(v: Vector2) -> Vector3:
	var fwd := Vector3(-sin(cam_yaw), 0, -cos(cam_yaw))
	var right := Vector3(cos(cam_yaw), 0, -sin(cam_yaw))
	return (right * v.x - fwd * v.y)

func press_attack() -> void:
	var p := player
	if p.state == "dead":
		return
	if p.state == "attack":
		if anim_pos(p) > SWINGS[p.combo]["hit_a"]:
			p.queued = true
		return
	if p.state in ["idle", "move"] and p.stamina > 5:
		start_swing(p, 0)

func press_roll() -> void:
	var p := player
	if p.state in ["idle", "move", "attack"] and p.stamina >= 20 and not (p.state == "attack" and anim_pos(p) < SWINGS[p.combo]["hit_b"] and anim_pos(p) > SWINGS[p.combo]["hit_a"]):
		p.stamina -= 22
		var d := world_dir(move_input())
		if d.length() < 0.1:
			d = Vector3(sin(p.facing), 0, cos(p.facing))
		p.facing = atan2(d.x, d.z)
		p.state = "roll"
		p.t = 0.0
		p.dur = 0.62
		play(p, "Roll", 1.6, 0.0, 0.06)

func restart() -> void:
	player.hp = player.max_hp
	player.stamina = 100
	player.state = "idle"
	player.root.position = Vector3(-3, 0, 9)
	play(player, "Sword_Idle")
	wave = 0
	spawn_wave()

# ---------- combat ----------

func start_swing(f: Fighter, idx: int) -> void:
	var s: Dictionary = SWINGS[idx]
	f.state = "attack"
	f.combo = idx
	f.queued = false
	f.hit_done = false
	f.t = 0.0
	f.strike_from = s["hit_a"]
	f.strike_to = s["hit_b"]
	f.seg_end = s["to"]
	f.dmg = s["dmg"]
	f.stamina -= 12.0 if idx < 2 else 20.0
	var spd: float = s["speed"]
	if f != player:
		spd = 0.78
		f.dmg = 14.0
	# turn toward the closest foe in front (soft lock)
	var target := closest_foe(f, 4.0)
	if target != null:
		var d := target.root.position - f.root.position
		f.facing = atan2(d.x, d.z)
	elif f == player:
		var mv := world_dir(move_input())
		if mv.length() > 0.1:
			f.facing = atan2(mv.x, mv.z)
	f.push = Vector3(sin(f.facing), 0, cos(f.facing)) * float(s["lunge"])
	play(f, "Sword_Attack", spd, s["from"], 0.08)
	sound("blow_thud_%d" % rng.randi_range(1, 3), -14.0, 0.3)

func closest_foe(f: Fighter, rng_m: float) -> Fighter:
	var best: Fighter = null
	var bd := rng_m
	var foes: Array = enemies if f == player else [player]
	for e in foes:
		if e.state == "dead":
			continue
		var d: float = (e.root.position - f.root.position).length()
		if d < bd:
			bd = d
			best = e
	return best

func try_hit(f: Fighter) -> void:
	var fwd := Vector3(sin(f.facing), 0, cos(f.facing))
	var foes: Array = enemies if f == player else [player]
	for e in foes:
		if e.state == "dead":
			continue
		var d: Vector3 = e.root.position - f.root.position
		var reach := 2.1 if f == player else 1.9
		if d.length() > reach or fwd.dot(d.normalized()) < 0.35:
			continue
		if e.state == "roll" and e.t < 0.42:
			continue
		f.hit_done = true
		damage(e, f.dmg, d.normalized())

func damage(e: Fighter, amount: float, dir: Vector3) -> void:
	e.hp -= amount
	e.push = dir * (5.0 if e != player else 4.0)
	e.bar_show = 4.0
	e.aggro = true
	sparks(e.root.position + Vector3(0, 1.25, 0) - dir * 0.3)
	sound("sword_clash_%d" % rng.randi_range(1, 3), -2.0)
	sound("blow_thud_%d" % rng.randi_range(1, 3), -4.0)
	shake = 0.22 if e != player else 0.35
	hitstop(0.07 if e != player else 0.05)
	if e == player:
		hurt_flash = 1.0
	if e.hp <= 0:
		e.state = "dead"
		play(e, "Death01", 1.1, 0.0, 0.08)
		if e != player:
			hitstop(0.16)
			if enemies.all(func(x): return x.state == "dead"):
				message = "Все разбойники повержены.  R — новая волна посильнее"
				sound("stinger_victory", -6.0, 0.0)
		else:
			message = "Ты пал.  R — заново"
			sound("party_defeat", -6.0, 0.0)
		return
	e.state = "hit"
	e.t = 0.0
	e.dur = 0.38
	play(e, "Hit_Chest", 1.0, 0.0, 0.04)

func hitstop(sec: float) -> void:
	Engine.time_scale = 0.06
	get_tree().create_timer(sec, true, false, true).timeout.connect(func(): Engine.time_scale = 1.0)

func sparks(p: Vector3) -> void:
	var s := CPUParticles3D.new()
	s.one_shot = true
	s.amount = 22
	s.lifetime = 0.45
	s.explosiveness = 1.0
	s.direction = Vector3.UP
	s.spread = 180
	s.initial_velocity_min = 2.0
	s.initial_velocity_max = 6.0
	s.gravity = Vector3(0, -9, 0)
	s.scale_amount_min = 0.5
	s.scale_amount_max = 1.0
	if _spark_mesh == null:
		_spark_mesh = spark_mesh()
	s.mesh = _spark_mesh
	s.position = p
	add_child(s)
	s.emitting = true
	get_tree().create_timer(1.0).timeout.connect(s.queue_free)
	var fl := OmniLight3D.new()
	fl.light_color = Color(1, 0.7, 0.35)
	fl.light_energy = 4.0
	fl.omni_range = 3.0
	fl.position = p
	add_child(fl)
	get_tree().create_timer(0.08, true, false, true).timeout.connect(fl.queue_free)

var _spark_mesh: QuadMesh

func spark_mesh() -> QuadMesh:
	var q := QuadMesh.new()
	q.size = Vector2(0.05, 0.05)
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.billboard_mode = BaseMaterial3D.BILLBOARD_ENABLED
	m.albedo_color = Color(2.0, 1.2, 0.4)
	m.blend_mode = BaseMaterial3D.BLEND_MODE_ADD
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.albedo_texture = round_tex()
	q.material = m
	return q

var _round: GradientTexture2D

func round_tex() -> GradientTexture2D:
	if _round == null:
		var g := Gradient.new()
		g.set_color(0, Color(1, 1, 1, 1))
		g.set_color(1, Color(1, 1, 1, 0))
		_round = GradientTexture2D.new()
		_round.gradient = g
		_round.fill = GradientTexture2D.FILL_RADIAL
		_round.fill_from = Vector2(0.5, 0.5)
		_round.fill_to = Vector2(1.0, 0.5)
	return _round

# ---------- per frame ----------

func _process(delta: float) -> void:
	if auto:
		auto_step(delta)
	update_player(delta)
	for e in enemies:
		update_enemy(e, delta)
	for f in [player] + enemies:
		resolve(f)
		f.root.rotation.y = lerp_angle(f.root.rotation.y, f.facing, clampf(delta * 14.0, 0, 1))
		f.root.position.y = ground_h(f.root.position.x, f.root.position.z)
		f.bar_show = maxf(f.bar_show - delta, 0)
		if f.state != "dead":
			f.stamina = minf(f.stamina + delta * (34.0 if f.state in ["idle", "move"] else 8.0), 100.0)
		var glow := 0.0
		if f != player and f.state == "attack" and anim_pos(f) < f.strike_from:
			glow = 2.5
		f.sword_mat.emission = Color(1.0, 0.25, 0.1) * glow
	update_camera(delta)
	hurt_flash = maxf(hurt_flash - delta * 2.0, 0)
	fps_text = "%d FPS" % roundi(Engine.get_frames_per_second())
	ui.queue_redraw()

func update_player(delta: float) -> void:
	var p := player
	p.t += delta
	var mv := move_input()
	var dir := world_dir(mv)
	var sprint := Input.is_key_pressed(KEY_SHIFT) or (auto and auto_sprint)
	var in_fight := closest_foe(p, 12.0) != null
	match p.state:
		"idle", "move":
			if dir.length() > 0.1:
				var spd := 6.8 if sprint and p.stamina > 1 else 4.2
				if sprint:
					p.stamina -= delta * 14.0
				p.root.position += dir * spd * delta
				p.facing = atan2(dir.x, dir.z)
				loop_anim(p, "Sprint_Loop" if spd > 5 else "Jog_Fwd_Loop", 1.0 if spd > 5 else 1.05)
				p.state = "move"
				step_t -= delta * spd
				if step_t <= 0:
					step_t = 2.0
					sound("step_grass_%d" % rng.randi_range(1, 4), -16.0, 0.15)
			else:
				p.state = "idle"
				loop_anim(p, "Sword_Idle" if in_fight else "Idle_Loop")
		"attack":
			p.root.position += p.push * delta
			p.push = p.push.move_toward(Vector3.ZERO, delta * 14.0)
			var ap := anim_pos(p)
			if not p.hit_done and ap >= p.strike_from and ap <= p.strike_to:
				try_hit(p)
			if ap >= p.seg_end or p.t > 1.2:
				if p.queued and p.combo < 2 and p.stamina > 5:
					start_swing(p, p.combo + 1)
				else:
					p.state = "idle"
					p.combo = 0
		"roll":
			var k := 1.0 - clampf(p.t / p.dur, 0, 1)
			p.root.position += Vector3(sin(p.facing), 0, cos(p.facing)) * (3.0 + 7.0 * k) * delta
			if p.t >= p.dur:
				p.state = "idle"
		"hit":
			p.root.position += p.push * delta
			p.push = p.push.move_toward(Vector3.ZERO, delta * 16.0)
			if p.t >= p.dur:
				p.state = "idle"
		"dead":
			pass

func update_enemy(e: Fighter, delta: float) -> void:
	e.t += delta
	e.cooldown -= delta
	var to_p := player.root.position - e.root.position
	to_p.y = 0
	var dist := to_p.length()
	if not e.aggro and dist < 11.0 and player.state != "dead":
		e.aggro = true
		e.cooldown = rng.randf_range(0.6, 1.4)
		sound("battle_cry_%d" % rng.randi_range(1, 2), -10.0, 0.2)
		# the whole band wakes up together
		for o in enemies:
			if o != e and (o.root.position - e.root.position).length() < 7.0 and not o.aggro:
				o.aggro = true
				o.cooldown = rng.randf_range(1.0, 2.2)
	match e.state:
		"idle", "move":
			if not e.aggro or player.state == "dead":
				return
			e.facing = atan2(to_p.x, to_p.z)
			var dir := to_p.normalized()
			var someone_attacking := enemies.any(func(o): return o != e and o.state == "attack")
			if dist > 2.6:
				var spd := 3.6 if dist > 5 else 2.2
				e.root.position += dir * spd * delta
				loop_anim(e, "Jog_Fwd_Loop" if spd > 3 else "Walk_Loop", 1.0)
				e.state = "move"
			elif dist < 1.4:
				e.root.position -= dir * 1.5 * delta
				loop_anim(e, "Sword_Idle")
			else:
				# keep distance and circle while waiting for a turn to strike
				var side := Vector3(dir.z, 0, -dir.x) * e.strafe
				e.root.position += side * 0.9 * delta
				loop_anim(e, "Sword_Idle")
				e.state = "idle"
				if e.cooldown <= 0 and not someone_attacking and player.state != "dead":
					start_swing(e, 0)
					e.push = dir * 2.5
					e.cooldown = rng.randf_range(1.4, 2.8)
					if rng.randf() < 0.3:
						e.strafe = -e.strafe
		"attack":
			e.root.position += e.push * delta
			e.push = e.push.move_toward(Vector3.ZERO, delta * 8.0)
			var ap := anim_pos(e)
			if not e.hit_done and ap >= e.strike_from and ap <= e.strike_to:
				try_hit(e)
			if ap >= e.seg_end or e.t > 1.4:
				e.state = "idle"
		"hit":
			e.root.position += e.push * delta
			e.push = e.push.move_toward(Vector3.ZERO, delta * 16.0)
			if e.t >= e.dur:
				e.state = "idle"
				e.cooldown = maxf(e.cooldown, 0.5)
		"dead":
			pass

func resolve(f: Fighter) -> void:
	var p := Vector2(f.root.position.x, f.root.position.z)
	for o in obstacles:
		var c: Vector2 = o[0]
		var r: float = o[1] + f.radius
		var d := p - c
		if d.length() < r and d.length() > 0.001:
			p = c + d.normalized() * r
	for b in boxes:
		var tr: Transform3D = b[0]
		var h: float = b[1] + f.radius
		var lp := tr.affine_inverse() * Vector3(p.x, 0, p.y)
		if absf(lp.x) < h and absf(lp.z) < h:
			if h - absf(lp.x) < h - absf(lp.z):
				lp.x = signf(lp.x) * h
			else:
				lp.z = signf(lp.z) * h
			var wp := tr * lp
			p = Vector2(wp.x, wp.z)
	if f.state != "dead":
		for o in [player] + enemies:
			if o == f or o.state == "dead":
				continue
			var d := p - Vector2(o.root.position.x, o.root.position.z)
			var r: float = f.radius + o.radius
			if d.length() < r and d.length() > 0.001:
				p += d.normalized() * (r - d.length()) * 0.5
	var lim := 38.0
	p = p.limit_length(lim)
	f.root.position.x = p.x
	f.root.position.z = p.y

var cam_dist := 1.0

func blocked(q: Vector3) -> bool:
	var p2 := Vector2(q.x, q.z)
	for o in obstacles:
		if o[1] < 0.5 and p2.distance_to(o[0]) < 1.7 and q.y > ground_h(q.x, q.z) + 1.2:
			return true
	for b in boxes:
		var lp: Vector3 = (b[0] as Transform3D).affine_inverse() * q
		if absf(lp.x) < b[1] + 0.3 and absf(lp.z) < b[1] + 0.3 and lp.y < 7.0:
			return true
	return false

func update_camera(delta: float) -> void:
	var target := player.root.position + Vector3(0, 1.45, 0)
	cam_pivot = cam_pivot.lerp(target, clampf(delta * 9.0, 0, 1))
	var off := Vector3(0.55, 0.25, 4.3)
	off = off.rotated(Vector3.RIGHT, cam_pitch).rotated(Vector3.UP, cam_yaw)
	# pull the camera in when a tree crown or a house stands between it and the hero
	var k := 1.0
	for i in range(1, 21):
		var q := cam_pivot + off * (i / 20.0)
		if blocked(q):
			k = maxf((i - 1) / 20.0, 0.25)
			break
	cam_dist = lerpf(cam_dist, k, clampf(delta * (12.0 if k < cam_dist else 3.0), 0, 1))
	cam.position = cam_pivot + off * cam_dist
	var gh := ground_h(cam.position.x, cam.position.z) + 0.4
	cam.position.y = maxf(cam.position.y, gh)
	var right := Vector3(cos(cam_yaw), 0, -sin(cam_yaw))
	cam.look_at(cam_pivot + right * 0.55)
	shake = maxf(shake - delta * 1.6, 0)
	cam.h_offset = rng.randf_range(-1, 1) * shake * 0.3
	cam.v_offset = rng.randf_range(-1, 1) * shake * 0.3

# ---------- interface ----------

func draw_ui() -> void:
	var vs := ui.get_viewport_rect().size
	if hurt_flash > 0:
		ui.draw_rect(Rect2(Vector2.ZERO, vs), Color(0.6, 0.0, 0.0, hurt_flash * 0.28))
	var x := 40.0
	var y := vs.y - 70.0
	bar(Vector2(x, y), 320, 14, player.hp / player.max_hp, Color(0.75, 0.12, 0.08))
	bar(Vector2(x, y + 22), 240, 8, player.stamina / 100.0, Color(0.9, 0.75, 0.3))
	for e in enemies:
		if e.state == "dead" or not (e.aggro or e.bar_show > 0):
			continue
		var wp: Vector3 = e.root.position + Vector3(0, 2.15, 0)
		if cam.is_position_behind(wp):
			continue
		var sp := cam.unproject_position(wp)
		bar(sp - Vector2(40, 0), 80, 6, e.hp / e.max_hp, Color(0.8, 0.15, 0.1))
	var help := "WASD — идти   Shift — бег   мышь — камера   ЛКМ — удар (до трёх подряд)   Пробел — перекат   R — заново   F11 — весь экран   Esc — отпустить мышь"
	ui.draw_string(font, Vector2(24, 30), help, HORIZONTAL_ALIGNMENT_LEFT, -1, 16, Color(1, 1, 1, 0.75))
	ui.draw_string(font, Vector2(vs.x - 110, 30), fps_text, HORIZONTAL_ALIGNMENT_LEFT, -1, 18, Color(0.8, 1, 0.8, 0.9))
	if message != "":
		ui.draw_string(font, Vector2(0, vs.y * 0.4), message, HORIZONTAL_ALIGNMENT_CENTER, vs.x, 34, Color(1, 0.9, 0.7))
	if Input.mouse_mode != Input.MOUSE_MODE_CAPTURED and not auto:
		ui.draw_string(font, Vector2(0, vs.y * 0.5), "Щёлкни мышью, чтобы играть", HORIZONTAL_ALIGNMENT_CENTER, vs.x, 26, Color(1, 1, 1, 0.9))

func bar(pos: Vector2, w: float, h: float, k: float, col: Color) -> void:
	ui.draw_rect(Rect2(pos - Vector2(2, 2), Vector2(w + 4, h + 4)), Color(0, 0, 0, 0.6))
	ui.draw_rect(Rect2(pos, Vector2(w * clampf(k, 0, 1), h)), col)

# ---------- scripted check (--auto): walk to the fire, fight, take pictures, print FPS ----------

var auto_move := Vector2.ZERO
var auto_sprint := false
var auto_atk_t := 0.0

func auto_step(delta: float) -> void:
	auto_t += delta / maxf(Engine.time_scale, 0.01)
	var target := closest_foe(player, 40.0)
	auto_move = Vector2.ZERO
	auto_sprint = false
	if target != null and auto_t > 1.0:
		var d := target.root.position - player.root.position
		# aim the camera behind the hero, toward the target
		cam_yaw = lerp_angle(cam_yaw, atan2(-d.x, -d.z), delta * 3.0)
		if d.length() > 1.9:
			auto_move = Vector2(0, -1)
			auto_sprint = d.length() > 6
		else:
			auto_atk_t -= delta
			if auto_atk_t <= 0:
				auto_atk_t = 0.25
				press_attack()
			if player.hp < 60 and rng.randf() < 0.02:
				press_roll()
	for k in [3.0, 6.0, 8.0, 10.5, 13.0, 18.0]:
		if auto_t >= k and shot_n == [3.0, 6.0, 8.0, 10.5, 13.0, 18.0].find(k):
			shot_n += 1
			get_viewport().get_texture().get_image().save_png("res://shots/play_%d.png" % shot_n)
			print("AUTO t=%.1f %s hp=%d enemies_alive=%d state=%s" % [auto_t, fps_text, player.hp, enemies.filter(func(x): return x.state != "dead").size(), player.state])
	if int(auto_t * 2.0) != int((auto_t - delta / maxf(Engine.time_scale, 0.01)) * 2.0):
		print("FPS t=%.1f %s" % [auto_t, fps_text])
	if auto_t > 19.0:
		get_tree().quit()
