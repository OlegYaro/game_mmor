// Wind in tree crowns, bushes and grass (ADR 0016): the material of every chunk's object and decor layer (one material per
// layer keeps the tiles in one batch); wind_mask (one texel per 32 px slot of the objects atlas) says which cells bend, so rocks,
// stumps and chests keep still. The upper part of the art moves sideways by whole pixels (pixel art stays crisp) as gust waves
// run over the land; each tile takes its gust from its own place, so neighbours bend one after another instead of in step.
// A cell's place is found from the fragment: its world point minus its pixel inside the 32 px atlas cell (frames are cell wide).
shader_type canvas_item;

uniform float amplitude = 0.0;
uniform float gust_speed = 90.0;
uniform float gust_length = 520.0;
uniform float calm = 0.35;
uniform float cell = 32.0;
uniform float root = 24.0;
uniform sampler2D wind_mask : filter_nearest, repeat_disable;

varying vec2 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
}

void fragment() {
	vec2 px = UV / TEXTURE_PIXEL_SIZE;
	float shift = 0.0;
	if (amplitude > 0.0 && texelFetch(wind_mask, ivec2(floor(px / cell)), 0).r > 0.5) {
		vec2 local = mod(px, cell);
		vec2 origin = floor(world - local + 0.5);
		float k = 6.2831 / gust_length;
		float wave = sin((origin.x * 0.8 + origin.y * 0.6) * k - TIME * gust_speed * k);
		float drift = 0.5 + 0.5 * sin(origin.x * 0.013 + origin.y * 0.021 + TIME * 0.7);
		float gust = max(0.0, (wave - calm) / (1.0 - calm)) * (0.6 + 0.4 * drift);
		float bend = clamp((root - local.y) / root, 0.0, 1.0);
		shift = floor(amplitude * gust * bend * bend + 0.5);
	}
	vec2 src = px - vec2(shift, 0.0);
	// A pixel that would come from the next cell over is empty.
	if (floor(src.x / cell) != floor(px.x / cell)) {
		COLOR = vec4(0.0);
	} else {
		COLOR = texture(TEXTURE, src * TEXTURE_PIXEL_SIZE) * COLOR;
	}
}
