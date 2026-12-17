// Morning mist lying in the lowlands (ADR 0016): drawn over the explored land, thickest on height 0 and thinning up to
// max_height + 1, in banks of
// world-space noise drifting slowly, quantised to `pixel`. A look only; the fog pass above it still hides the unknown.
shader_type canvas_item;
render_mode unshaded;

uniform sampler2D fog_mask : filter_nearest, repeat_disable;
uniform int map_size = 512;
uniform vec3 geometry = vec3(32.0, 16.0, 8.0);
uniform float strength = 0.0;
uniform vec3 mist_color = vec3(0.83, 0.86, 0.89);
uniform float max_height = 0.0;
uniform float scale = 220.0;
uniform vec2 offset = vec2(0.0);
uniform float pixel = 2.0;

#include "res://World/iso.gdshaderinc"

varying vec2 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
}

void fragment() {
	vec2 m;
	if (!front_mask(world, m) || m.r < 0.25) {
		discard;
	}
	// Thickest on the lowest ground, thinning step by step up to max_height + 1, where it is gone.
	float lift = 1.0 - (m.g * 255.0) / (max_height + 1.0);
	if (lift <= 0.0) {
		discard;
	}
	vec2 p = floor(world / pixel) * pixel;
	float n = clamp((fbm3((vec2(p.x, p.y * 2.0) + offset) / scale) - 0.5) * 2.6 + 0.5, 0.0, 1.0);
	// Three flat levels instead of a smooth ramp: soft banks that still read as pixel art.
	float a = floor(smoothstep(0.3, 0.8, n) * 3.0 + 0.5) / 3.0;
	COLOR = vec4(mist_color, a * strength * lift);
}
