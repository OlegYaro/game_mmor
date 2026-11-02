// Fog of war over the whole world (ADR 0010), one multiplicative pass, plus the cloud shadows drifting over the ground
// (ADR 0016): world-space noise moved by FogOverlay, quantised to cloud_pixel so the shade stays pixel art. With
// cloud_strength 0 the pass is the plain fog.
shader_type canvas_item;
render_mode blend_mul, unshaded;

uniform sampler2D fog_mask : filter_nearest, repeat_disable;
uniform int map_size = 512;
uniform float explored_factor = 0.6;
uniform float unknown_factor = 0.0;
// (tile width, tile height, height step) in pixels; FogOverlay sets them from IsoProjection.
uniform vec3 geometry = vec3(32.0, 16.0, 8.0);
uniform float cloud_strength = 0.0;
uniform float cloud_scale = 640.0;
uniform float cloud_coverage = 0.4;
uniform float cloud_softness = 0.2;
uniform vec2 cloud_offset = vec2(0.0);
uniform vec3 cloud_tint = vec3(0.35, 0.42, 0.6);
uniform float cloud_pixel = 2.0;

#include "res://World/iso.gdshaderinc"

varying vec2 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
}

void fragment() {
	float factor = unknown_factor;
	vec2 m;
	if (front_mask(world, m)) {
		factor = m.r > 0.75 ? 1.0 : (m.r > 0.25 ? explored_factor : unknown_factor);
	}
	vec3 shade = vec3(1.0);
	if (cloud_strength > 0.0 && factor > 0.0) {
		// The ground is seen at 2:1, so the noise is squashed the same way; the clouds are flat ovals on the land.
		vec2 p = floor(world / cloud_pixel) * cloud_pixel;
		// The noise sum bunches round 0.5; stretched out so the coverage means a share of the sky.
		float n = clamp((fbm3((vec2(p.x, p.y * 2.0) + cloud_offset) / cloud_scale) - 0.5) * 2.6 + 0.5, 0.0, 1.0);
		float edge = 1.0 - cloud_coverage;
		float c = smoothstep(edge - cloud_softness, edge + cloud_softness, n);
		shade = mix(vec3(1.0), cloud_tint, c * cloud_strength);
	}
	COLOR = vec4(vec3(factor) * shade, 1.0);
}
