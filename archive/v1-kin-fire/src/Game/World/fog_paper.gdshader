// The unknown land as a drawn map (ADR 0019): over the multiplicative fog pass (which leaves it black) the unknown is laid
// with parchment, and where known land is near, a burnt, ink-dark rim runs along it, its width wobbling with noise, so the
// border looks like the scorched edge of a map the player keeps drawing. Explored land gets a faint sepia wash of "memory";
// visible land is left alone. Pixel-quantised like the cloud shade. Mixes over the picture; the fog pass and its clouds are
// not touched.
shader_type canvas_item;
render_mode blend_mix, unshaded;

uniform sampler2D fog_mask : filter_nearest, repeat_disable;
uniform int map_size = 512;
uniform vec3 geometry = vec3(32.0, 16.0, 8.0);
uniform vec3 paper = vec3(0.72, 0.64, 0.48);
uniform vec3 ink = vec3(0.22, 0.13, 0.06);
uniform vec3 memory = vec3(0.55, 0.47, 0.34);
uniform float memory_alpha = 0.14;
uniform float edge_pixels = 12.0;
uniform float pixel = 2.0;

#include "res://World/iso.gdshaderinc"

varying vec2 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
}

// 1 when the ground tile under `p` is explored or visible, 0 when unknown or off the map.
float known(vec2 p) {
	ivec2 t = tile_at(p);
	if (t.x < 0 || t.y < 0 || t.x >= map_size || t.y >= map_size) {
		return 0.0;
	}
	return texelFetch(fog_mask, t, 0).r > 0.25 ? 1.0 : 0.0;
}

void fragment() {
	vec2 p = floor(world / pixel) * pixel;
	vec2 m;
	float state = front_mask(p, m) ? m.r : 0.0;
	if (state > 0.75) {
		COLOR = vec4(0.0);
	} else if (state > 0.25) {
		COLOR = vec4(memory, memory_alpha);
	} else {
		float n = fbm3(p / 40.0);
		float r = edge_pixels * (0.55 + n);
		// The rim: known land within r (wide, light scorch) and within half of it (the dark burnt line).
		float wide = max(max(known(p + vec2(r, 0.0)), known(p - vec2(r, 0.0))), max(known(p + vec2(0.0, r * 0.5)), known(p - vec2(0.0, r * 0.5))));
		float h = r * 0.45;
		float close = max(max(known(p + vec2(h, 0.0)), known(p - vec2(h, 0.0))), max(known(p + vec2(0.0, h * 0.5)), known(p - vec2(0.0, h * 0.5))));
		vec3 fibre = paper * (0.9 + 0.18 * fbm3(p / 5.0));
		vec3 c = mix(fibre, mix(paper, ink, 0.55), wide * 0.55);
		c = mix(c, ink, close * 0.85);
		COLOR = vec4(c, 1.0);
	}
}
