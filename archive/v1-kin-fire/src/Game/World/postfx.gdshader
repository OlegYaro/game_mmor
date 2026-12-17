// Colour grade of the world (ADR 0016): one pass over what the world drew so far (ground, objects, fog), under the build
// overlays and the HUD. The preset (saturation, contrast, brightness, split toning, vignette) comes from data/art/atmosphere.json;
// the state tint (alarm, siege, victory, hunger) is blended in by Atmosphere. Nearest filtering keeps the pixels sharp.
shader_type canvas_item;
render_mode unshaded;

uniform sampler2D screen : hint_screen_texture, filter_nearest;
uniform float saturation = 1.0;
uniform float contrast = 1.0;
uniform float brightness = 1.0;
uniform vec3 shadow_tint = vec3(0.5);
uniform float shadow_strength = 0.0;
uniform vec3 highlight_tint = vec3(0.5);
uniform float highlight_strength = 0.0;
uniform vec3 state_tint = vec3(1.0);
uniform float vignette = 0.0;
uniform vec3 vignette_color = vec3(0.0);
uniform float state_vignette = 0.0;
uniform vec3 state_vignette_color = vec3(0.0);
uniform float aspect = 1.7777;

const vec3 LUMA = vec3(0.299, 0.587, 0.114);

// The hue of a tint without its brightness: added to a tone it shifts the colour, not the light.
vec3 chroma(vec3 tint) {
	return tint - vec3(dot(tint, LUMA));
}

void fragment() {
	vec3 c = texture(screen, SCREEN_UV).rgb * brightness;
	c = (c - 0.45) * contrast + 0.45;
	float l = clamp(dot(c, LUMA), 0.0, 1.0);
	c = mix(vec3(l), c, saturation);
	// Split toning: the dark tones lean to one hue (cool), the light ones to another (warm).
	c += chroma(shadow_tint) * shadow_strength * (1.0 - l) * (1.0 - l);
	c += chroma(highlight_tint) * highlight_strength * l * l;
	c *= state_tint;
	// Corners: 0 in the middle, 1 in a corner, whatever the window's shape.
	vec2 d = (SCREEN_UV - 0.5) * vec2(aspect, 1.0);
	float r = length(d) / length(vec2(aspect, 1.0) * 0.5);
	float v = smoothstep(0.4, 1.05, r);
	c = mix(c, vignette_color, vignette * v);
	c = mix(c, state_vignette_color, state_vignette * v);
	COLOR = vec4(clamp(c, 0.0, 1.0), 1.0);
}
