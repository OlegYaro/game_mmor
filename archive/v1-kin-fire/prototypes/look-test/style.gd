extends RefCounted
# Look development on top of frame D: life (fireflies, smoke, low mist, light shafts) and three full-screen styles.

const POST_HEAD := """
shader_type spatial;
render_mode unshaded, depth_test_disabled, depth_draw_never, cull_disabled, skip_vertex_transform;
uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
void vertex() { POSITION = vec4(VERTEX.xy, 1.0, 1.0); }
float hash(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
float lin_depth(vec2 uv, mat4 inv_proj) {
	float d = texture(depth_tex, uv).r;
	vec4 v = inv_proj * vec4(uv * 2.0 - 1.0, d, 1.0);
	return -v.z / v.w;
}
vec3 sat(vec3 c, float s) { float l = dot(c, vec3(0.299, 0.587, 0.114)); return mix(vec3(l), c, s); }
"""

const PAINT := """
void fragment() {
	vec2 px = 1.0 / VIEWPORT_SIZE;
	int r = 4;
	vec3 m[4]; vec3 s2[4];
	for (int k = 0; k < 4; k++) { m[k] = vec3(0.0); s2[k] = vec3(0.0); }
	for (int j = -r; j <= 0; j++) for (int i = -r; i <= 0; i++) {
		vec3 a = texture(screen_tex, SCREEN_UV + vec2(float(i), float(j)) * px).rgb; m[0] += a; s2[0] += a * a;
		vec3 b = texture(screen_tex, SCREEN_UV + vec2(float(-i), float(j)) * px).rgb; m[1] += b; s2[1] += b * b;
		vec3 c = texture(screen_tex, SCREEN_UV + vec2(float(i), float(-j)) * px).rgb; m[2] += c; s2[2] += c * c;
		vec3 d = texture(screen_tex, SCREEN_UV + vec2(float(-i), float(-j)) * px).rgb; m[3] += d; s2[3] += d * d;
	}
	float n = float((r + 1) * (r + 1));
	float best = 1e9; vec3 col = vec3(0.0);
	for (int k = 0; k < 4; k++) {
		vec3 mean = m[k] / n; vec3 v = abs(s2[k] / n - mean * mean);
		float sv = v.r + v.g + v.b;
		if (sv < best) { best = sv; col = mean; }
	}
	// warm lights, teal shadows
	float l = dot(col, vec3(0.299, 0.587, 0.114));
	col = mix(col * vec3(0.9, 0.98, 1.04), col * vec3(1.1, 0.98, 0.85), smoothstep(0.15, 0.6, l));
	col = sat(col, 1.15);
	// canvas grain
	float g = hash(floor(FRAGCOORD.xy / 2.0)) * 0.025 - 0.0125;
	float canvas = sin(FRAGCOORD.x * 1.3) * sin(FRAGCOORD.y * 1.3) * 0.015;
	col += g + canvas;
	vec2 c = SCREEN_UV - 0.5;
	col *= 1.0 - dot(c, c) * 0.9;
	ALBEDO = col;
}
"""

const INK := """
void fragment() {
	vec2 px = 1.0 / VIEWPORT_SIZE;
	vec3 col = texture(screen_tex, SCREEN_UV).rgb;
	float d0 = lin_depth(SCREEN_UV, INV_PROJECTION_MATRIX);
	float e = 0.0;
	for (int k = 0; k < 4; k++) {
		vec2 o = vec2(k == 0 ? 1.5 : (k == 1 ? -1.5 : 0.0), k == 2 ? 1.5 : (k == 3 ? -1.5 : 0.0)) * px;
		float dk = lin_depth(SCREEN_UV + o, INV_PROJECTION_MATRIX);
		e = max(e, abs(dk - d0) / d0);
		vec3 ck = texture(screen_tex, SCREEN_UV + o).rgb;
		e = max(e, length(ck - col) * 0.6);
	}
	float line = smoothstep(0.08, 0.22, e);
	float l = dot(col, vec3(0.299, 0.587, 0.114));
	// parchment tones, but bright saturated light keeps its colour (fire, windows, the turquoise mystery)
	float chroma = max(col.r, max(col.g, col.b)) - min(col.r, min(col.g, col.b));
	float keep = smoothstep(0.25, 0.6, chroma) * smoothstep(0.25, 0.7, l);
	float steps = floor(pow(l, 0.6) * 6.0) / 6.0;
	vec3 paper = mix(vec3(0.42, 0.33, 0.24), vec3(0.95, 0.89, 0.74), steps);
	vec3 outc = mix(paper, sat(col, 1.4) * 1.2, keep);
	// hatching in the dark areas
	float hatch = step(0.5, fract((FRAGCOORD.x + FRAGCOORD.y) / 5.0)) * (1.0 - smoothstep(0.03, 0.12, l)) * 0.18;
	outc -= hatch;
	outc = mix(outc, vec3(0.16, 0.10, 0.07), line * 0.9);
	outc += hash(floor(FRAGCOORD.xy)) * 0.05 - 0.025;
	vec2 c = SCREEN_UV - 0.5;
	outc *= 1.0 - dot(c, c) * 1.1;
	ALBEDO = outc;
}
"""

const GLOW := """
void fragment() {
	vec3 col = textureLod(screen_tex, SCREEN_UV, 0.0).rgb;
	vec3 blur = textureLod(screen_tex, SCREEN_UV, 3.5).rgb;
	vec3 wide = textureLod(screen_tex, SCREEN_UV, 5.5).rgb;
	// dreamy halo around every light
	col += max(blur - 0.4, 0.0) * 0.6 + max(wide - 0.3, 0.0) * 0.4;
	float l = dot(col, vec3(0.299, 0.587, 0.114));
	// deep teal night, golden light
	col = mix(col * vec3(0.7, 0.9, 1.1), col * vec3(1.15, 0.97, 0.78), smoothstep(0.1, 0.55, l));
	col = sat(col, 1.2);
	float dep = lin_depth(SCREEN_UV, INV_PROJECTION_MATRIX);
	col = mix(col, blur * vec3(0.6, 0.8, 1.1), smoothstep(18.0, 45.0, dep) * 0.6);
	vec2 c = SCREEN_UV - 0.5;
	col *= 1.0 - dot(c, c) * 1.3;
	col += hash(FRAGCOORD.xy) * 0.03;
	ALBEDO = col;
}
"""

static func apply(world: Node3D, cam: Camera3D, env: Environment, moon: DirectionalLight3D, chimneys: Array, style: String) -> void:
	life(world, env, moon, chimneys, style)
	var code := POST_HEAD + (PAINT if style == "paint" else (INK if style == "ink" else GLOW))
	var sh := Shader.new()
	sh.code = code
	var m := ShaderMaterial.new()
	m.shader = sh
	var q := MeshInstance3D.new()
	var qm := QuadMesh.new()
	qm.size = Vector2(2, 2)
	q.mesh = qm
	q.material_override = m
	q.extra_cull_margin = 16384
	q.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	cam.add_child(q)
	q.position = Vector3(0, 0, -1)
	if style == "glow":
		var ca := CameraAttributesPractical.new()
		ca.dof_blur_far_enabled = true
		ca.dof_blur_far_distance = 22.0
		ca.dof_blur_far_transition = 12.0
		ca.dof_blur_amount = 0.08
		cam.attributes = ca

static func life(world: Node3D, env: Environment, moon: DirectionalLight3D, chimneys: Array, style: String) -> void:
	# light shafts through the fog, a low mist lying in the grass
	moon.light_volumetric_fog_energy = 3.0
	env.volumetric_fog_density = 0.014
	env.volumetric_fog_anisotropy = 0.6
	var mist := FogVolume.new()
	mist.size = Vector3(80, 1.2, 80)
	mist.position = Vector3(0, 0.3, 0)
	var fm := FogMaterial.new()
	fm.density = 0.12
	fm.albedo = Color(0.7, 0.75, 0.9)
	fm.height_falloff = 1.5
	mist.material = fm
	world.add_child(mist)
	# fireflies
	world.add_child(particles(Vector3(1, 1.2, 2), Vector3(14, 1.5, 12), 160, Color(0.85, 1.0, 0.45), 0.05, Vector3(0, 0.05, 0), 6.0))
	# cold motes around the mystery stone
	world.add_child(particles(Vector3(-6, 1.5, -4), Vector3(2.5, 2, 2.5), 60, Color(0.4, 1.0, 0.95), 0.05, Vector3(0, 0.2, 0), 4.0))
	# chimney smoke
	for p in chimneys:
		var sm := particles(p + Vector3(0, 3.3, 0), Vector3(0.2, 0.1, 0.2), 40, Color(0.55, 0.55, 0.62, 0.35), 0.9, Vector3(0.3, 0.6, 0), 7.0)
		sm.scale_amount_max = 2.5
		world.add_child(sm)
	# falling leaves
	world.add_child(particles(Vector3(2, 6, 2), Vector3(16, 3, 14), 60, Color(0.85, 0.45, 0.15), 0.07, Vector3(0.2, -0.4, 0), 10.0))

static func particles(pos: Vector3, box: Vector3, amount: int, color: Color, size: float, grav: Vector3, life_s: float) -> CPUParticles3D:
	var p := CPUParticles3D.new()
	p.position = pos
	p.amount = amount
	p.lifetime = life_s
	p.preprocess = life_s
	p.emission_shape = CPUParticles3D.EMISSION_SHAPE_BOX
	p.emission_box_extents = box
	p.gravity = grav
	p.direction = Vector3.UP
	p.spread = 180
	p.initial_velocity_min = 0.0
	p.initial_velocity_max = 0.15
	p.scale_amount_min = 0.6
	p.scale_amount_max = 1.2
	var qm := QuadMesh.new()
	qm.size = Vector2(size, size)
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.billboard_mode = BaseMaterial3D.BILLBOARD_ENABLED
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.albedo_color = color
	var g := Gradient.new()
	g.set_color(0, Color(1, 1, 1, 1))
	g.set_color(1, Color(1, 1, 1, 0))
	var gt := GradientTexture2D.new()
	gt.gradient = g
	gt.fill = GradientTexture2D.FILL_RADIAL
	gt.fill_from = Vector2(0.5, 0.5)
	gt.fill_to = Vector2(1.0, 0.5)
	m.albedo_texture = gt
	if color.a >= 1.0:
		m.blend_mode = BaseMaterial3D.BLEND_MODE_ADD
		m.albedo_color = color * 2.0
	qm.material = m
	p.mesh = qm
	return p
