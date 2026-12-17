// Additive light (ADR 0016): lit windows and hearths (the emit atlas of ArtGen over each building sprite) and the halos and
// ground pools round fires. `level` is the strength the Atmosphere sets (by day, scaled by the state), the flicker is a
// pair of sine waves whose phase comes from the sprite's place, so neighbouring fires never flicker in step.
shader_type canvas_item;
render_mode blend_add, unshaded;

uniform float level = 0.35;
uniform float flicker = 0.0;
uniform float flicker_hz = 4.0;

varying float phase;

void vertex() {
	vec2 origin = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xy;
	phase = fract(sin(dot(floor(origin), vec2(12.9898, 78.233))) * 43758.5453) * 6.2831;
}

void fragment() {
	vec4 t = texture(TEXTURE, UV) * COLOR;
	float w = TIME * flicker_hz * 6.2831;
	float f = 1.0 + flicker * (0.6 * sin(w + phase) + 0.4 * sin(w * 2.37 + phase * 3.0));
	COLOR = vec4(t.rgb * level * f, t.a);
}
